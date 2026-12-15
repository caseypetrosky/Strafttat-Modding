using BepInEx;
using UnityEngine;
using System.Collections.Generic;
using System;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace StraftShuffle
{
    /// <summary>
    /// Re-deals spawn points every round so a match stops replaying the same
    /// opening fight.
    /// </summary>
    /// <remarks>
    /// Vanilla places players at <c>spawnPoints[(TakeIndex + PlayerId) % count]</c>.
    /// Everyone advances one point per round in lockstep, so the arrangement only
    /// rotates and the gap between any two players never changes — you spawn next
    /// to the same people every round for the whole match. Above four players it
    /// also collides, always between the same ids, because maps only ship 1v1 and
    /// 4-player spawn sets.
    ///
    /// Works with or without moreStrafts. moreStrafts itself contains no spawn
    /// code at all; see the README for how this sits alongside the UISpawnAddon,
    /// which does.
    /// </remarks>
    // Soft dependencies: we work perfectly well alone, but when these are
    // installed BepInEx loads us after them, so the presence checks below see
    // them rather than racing the chainloader.
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(StraftatModding.ModPresence.MoreStraftsGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(StraftatModding.ModPresence.UiSpawnAddonGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "straftshuffle";
        public const string Name = "Straft Shuffle";
        public const string Version = "0.1.0";

        /// <summary>
        /// Our settings. Not named "Config" — BaseUnityPlugin already has a
        /// Config property, and shadowing it reads badly at call sites.
        /// </summary>
        internal static StraftShuffleConfig Settings { get; private set; }

        /// <summary>
        /// Whether we separate players who share a spawn point, or leave it to
        /// another mod that already does.
        /// </summary>
        /// <remarks>
        /// MoreStrafts_UISpawnAddon prefixes the four-argument SpawnPlayer and
        /// offsets every spawn on its own circle. We patch a different overload,
        /// so both apply and the offsets stack - players end up further apart
        /// than either mod intends. Deciding this once, at load, keeps the two
        /// composing cleanly: we choose who shares a point, it separates them.
        /// </remarks>
        internal static bool ShouldOffsetSharedPoints { get; private set; } = true;

        private int _lastTickFrame = -1;

        /// <summary>
        /// Varies the shuffle from one map to the next.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The deal is a pure function of the round number and the salt, because
        /// it has to be: spawning runs once per player in separate server RPCs,
        /// and anything stateful could hand two players the same seat. But the
        /// round number <b>resets to zero every match</b>, so with a fixed salt
        /// the opening round of every match dealt an identical arrangement - you
        /// started beside the same person on every new map, forever.
        /// </para>
        /// <para>
        /// A value that changes per map and holds still within it fixes that
        /// without giving up the purity the RPCs depend on. Map load is the
        /// boundary: it never happens midway through a round, so every player's
        /// spawn call in a given round still sees the same value.
        /// </para>
        /// <para>
        /// It needs no network sync. Spawn placement happens inside a
        /// <c>[ServerRpc]</c>, so only the host ever computes a deal, and the
        /// resulting position replicates like any other.
        /// </para>
        /// </remarks>
        internal static int MatchSeed { get; private set; } = NewMatchSeed();

        /// <summary>The salt actually handed to the deal: config plus per-map variation.</summary>
        internal static int EffectiveSalt =>
            (Settings?.Salt?.Value ?? 0) ^ (Settings?.RandomizeEachMatch?.Value == false ? 0 : MatchSeed);

        private static int NewMatchSeed()
        {
            // Deliberately not UnityEngine.Random: this runs once per map, and
            // mixing the clock keeps consecutive matches unrelated even if the
            // game's own RNG has been seeded to something fixed.
            unchecked
            {
                long ticks = DateTime.UtcNow.Ticks;
                return (int)(ticks ^ (ticks >> 32) ^ (Environment.TickCount * 2654435761L));
            }
        }

        private void Awake()
        {
            Log.Init(Logger);
            Settings = new StraftShuffleConfig(Config);

            ShouldOffsetSharedPoints = ResolveOffsetBehaviour();

            // Patch unconditionally; the prefix decides what to do. That keeps
            // toggling the config independent of whether patching succeeded.
            new Harmony(Guid).PatchAll(typeof(RoundSpawnPatch));

            // Update alone is not dependable here - the game destroys plugin
            // components, so Unity stops calling it. onBeforeRender is a static
            // player-loop event and keeps running regardless.
            Application.onBeforeRender += OnBeforeRender;

            // New map, new arrangement. See MatchSeed for why this is keyed to
            // map load rather than to the round counter.
            SceneManager.sceneLoaded += OnSceneLoaded;

            Log.Info($"detected mods: {StraftatModding.ModPresence.Summary()}");
            Log.Info(ShouldOffsetSharedPoints
                ? "separating players who share a spawn point ourselves."
                : "leaving shared-point separation to MoreStrafts_UISpawnAddon.");

            Log.Info(Settings.Enabled.Value
                ? $"{Name} v{Version} loaded — spawns re-dealt each round "
                  + $"(min {Settings.MinimumPlayers.Value} players, "
                  + $"{(Settings.RandomizeEachMatch.Value ? "randomised per map" : $"fixed salt {Settings.Salt.Value}")})."
                : $"{Name} v{Version} loaded — disabled in config, spawns stay vanilla.");
        }
        /// <summary>Applies the configured policy against what is actually loaded.</summary>
        private static bool ResolveOffsetBehaviour()
        {
            switch (Settings.OffsetMode.Value)
            {
                case OffsetBehaviour.Always: return true;
                case OffsetBehaviour.Never: return false;
                default: return !StraftatModding.ModPresence.UiSpawnAddon;
            }
        }


        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            try
            {
                if (Settings == null || !Settings.RandomizeEachMatch.Value) return;

                // The menu is not a match, and re-rolling there would waste the
                // seed before anyone spawns.
                if (scene.name == "MainMenu") return;

                MatchSeed = NewMatchSeed();
                Log.Info($"map '{scene.name}' loaded; new spawn arrangement (match seed {MatchSeed}).");
            }
            catch (Exception e)
            {
                Log.Error($"scene-load hook failed: {e}");
            }
        }

        private void Update() => Tick();
        private void OnBeforeRender() => Tick();

        private void Tick()
        {
            try
            {
                if (_lastTickFrame == Time.frameCount) return;
                _lastTickFrame = Time.frameCount;

                if (Settings == null) return;
                if (Settings.ReportKey.Value.IsDown() || Input.GetKeyDown(KeyCode.F10)) Report();
            }
            catch (Exception e)
            {
                Log.Error($"tick failed: {e}");
            }
        }

        /// <summary>
        /// Logs what this plugin is doing and what it would do right now.
        /// </summary>
        /// <remarks>
        /// Deliberately useful in a one-player lobby, where the shuffle itself
        /// does not run: the dry run below deals a hypothetical roster against
        /// the real spawn points and the real round number, so the wiring can be
        /// checked without gathering a group.
        /// </remarks>
        private static void Report()
        {
            try
            {
                Log.Info("---- spawn shuffle report ----");
                Log.Info($"enabled                 : {Settings.Enabled.Value}");
                Log.Info($"detected mods           : {StraftatModding.ModPresence.Summary()}");
                Log.Info($"we offset shared points : {ShouldOffsetSharedPoints}"
                         + (ShouldOffsetSharedPoints ? "" : " (left to UISpawnAddon)"));
                Log.Info($"spawns re-dealt so far  : {RoundSpawnPatch.AppliedCount}");
                Log.Info($"last spawn outcome      : {RoundSpawnPatch.LastOutcome}");
                Log.Info($"collision avoidance     : "
                         + (!Settings.AvoidOccupiedSpawns.Value ? "off in config"
                            : !GameAccess.CanSeeSpawnedPlayers ? "UNAVAILABLE (cannot read spawned players)"
                            : $"on, {Settings.MinimumSeparation.Value}m apart"));
                Log.Info($"spawns moved clear      : {RoundSpawnPatch.NudgedCount}");
                Log.Info($"ground snapping         : "
                         + (Settings.SnapToGround.Value
                            ? $"on (floor within {Settings.MaxGroundStep.Value}m"
                              + (Settings.RequireRoomToStand.Value ? ", room to stand required)" : ")")
                            : "OFF - moved players keep the spawn point's height"));
                if (RoundSpawnPatch.UngroundedCount > 0)
                    Log.Info($"pulled back to spawn point: {RoundSpawnPatch.UngroundedCount} "
                             + "(no usable floor where they would have gone)");
                if (RoundSpawnPatch.CrowdedCount > 0)
                    Log.Warn($"spawns with nowhere clear: {RoundSpawnPatch.CrowdedCount} "
                             + "- lower MinimumSeparation or raise SearchRadiusFraction.");

                if (!GameAccess.Usable)
                {
                    Log.Warn($"NOT running. Could not find: {GameAccess.MissingMembers()}");
                    Log.Info("------------------------------");
                    return;
                }

                var players = GameAccess.ConnectedPlayerIds();
                int round = GameAccess.RoundIndex();
                Log.Info($"round index             : {round}");
                Log.Info($"match seed              : {MatchSeed}"
                         + (Settings.RandomizeEachMatch.Value ? " (new each map)" : " (randomisation off)"));
                Log.Info($"players present         : {players.Count} [{string.Join(",", players)}]");
                Log.Info($"minimum to act          : {Settings.MinimumPlayers.Value}");

                // Spawn points come from a live PlayerManager; without one there
                // is nothing to deal against and a dry run would be fiction.
                var manager = GameAccess.AnyPlayerManager();
                if (manager == null)
                {
                    Log.Info("spawn points            : no PlayerManager yet (start a match)");
                    Log.Info("------------------------------");
                    return;
                }

                GameAccess.RefreshSpawnPoints(manager);
                var points = GameAccess.SpawnPoints(manager);
                Log.Info($"spawn points on this map: {points.Count}");

                if (points.Count == 0)
                {
                    Log.Info("------------------------------");
                    return;
                }

                // Dry run. Uses the real round and real point count, so the deal
                // shown is the one that would happen with this many players.
                int sample = Math.Max(players.Count, Settings.MinimumPlayers.Value);
                var roster = new List<int>();
                for (int i = 0; i < sample; i++) roster.Add(i);

                Log.Info($"dry run for {sample} players (round {round}):");
                for (int i = 0; i < sample; i++)
                {
                    var slot = SpawnAssignment.Assign(i, roster, points.Count, round, EffectiveSalt);
                    Log.Info($"   player {i} -> point {slot.SpawnPointIndex}"
                             + (slot.Occupants > 1
                                 ? $" (shared by {slot.Occupants}, ring {slot.Ring})"
                                 : " (alone)"));
                }

                Log.Info("------------------------------");
            }
            catch (Exception e)
            {
                Log.Error($"report failed: {e}");
            }
        }

    }
}
