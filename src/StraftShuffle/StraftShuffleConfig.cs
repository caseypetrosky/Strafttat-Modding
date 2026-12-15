using BepInEx.Configuration;
using UnityEngine;

namespace StraftShuffle
{
    /// <summary>How to separate players who share a spawn point.</summary>
    internal enum OffsetBehaviour
    {
        /// <summary>Defer to UISpawnAddon when it is present; otherwise do it ourselves.</summary>
        Auto,
        /// <summary>Always apply our own offset, whatever else is installed.</summary>
        Always,
        /// <summary>Never apply our own offset.</summary>
        Never
    }

    /// <summary>All tunables, bound once at startup.</summary>
    internal sealed class StraftShuffleConfig
    {
        public readonly ConfigEntry<bool> Enabled;
        public readonly ConfigEntry<int> MinimumPlayers;
        public readonly ConfigEntry<bool> OverrideTeamModes;
        public readonly ConfigEntry<float> ClusterRadius;
        public readonly ConfigEntry<OffsetBehaviour> OffsetMode;
        public readonly ConfigEntry<int> Salt;
        public readonly ConfigEntry<bool> RandomizeEachMatch;
        public readonly ConfigEntry<bool> AvoidOccupiedSpawns;
        public readonly ConfigEntry<float> MinimumSeparation;
        public readonly ConfigEntry<float> SearchRadiusFraction;
        public readonly ConfigEntry<bool> SnapToGround;
        public readonly ConfigEntry<float> MaxGroundStep;
        public readonly ConfigEntry<bool> RequireRoomToStand;
        public readonly ConfigEntry<KeyboardShortcut> ReportKey;

        public StraftShuffleConfig(ConfigFile config)
        {
            Enabled = config.Bind(
                "Shuffle", "Enabled", true,
                "Re-deal spawn points every round so you don't start next to the same "
                + "players all match. Turn off to restore vanilla spawn order.");

            MinimumPlayers = config.Bind(
                "Shuffle", "MinimumPlayers", 3,
                new ConfigDescription(
                    "Leave matches smaller than this alone. Vanilla 1v1 spawn handling is "
                    + "already correct (the two players are simply placed apart), so the "
                    + "default skips it.",
                    new AcceptableValueRange<int>(2, 10)));

            OverrideTeamModes = config.Bind(
                "Shuffle", "OverrideTeamModes", false,
                "Also re-deal in team modes. Off by default: the game has hand-tuned 2v2 "
                + "spawn placement that keeps teammates together, and shuffling would "
                + "break that on purpose-built maps.");

            OffsetMode = config.Bind(
                "Shuffle", "SharedPointOffsets", OffsetBehaviour.Auto,
                "How players sharing one spawn point get separated.\n"
                + "Auto: leave it to MoreStrafts_UISpawnAddon when that is installed, since it "
                + "already offsets every spawn, and do it ourselves otherwise. This is the one "
                + "you want.\n"
                + "Always: always apply our own offset. Stacks with the addon's, so players end "
                + "up further apart than ClusterRadius suggests.\n"
                + "Never: never offset. Players sharing a point spawn on top of each other "
                + "unless something else separates them.");

            ClusterRadius = config.Bind(
                "Shuffle", "ClusterRadius", 0.6f,
                new ConfigDescription(
                    "Metres apart when several players share one spawn point, which happens "
                    + "above 4 players because maps only ship 1v1 and 4-player spawn sets. "
                    + "Too small and players spawn inside each other; too large and they "
                    + "land in walls.",
                    new AcceptableValueRange<float>(0f, 3f)));

            ReportKey = config.Bind(
                "Hotkeys", "Report", new KeyboardShortcut(KeyCode.F10),
                "Log what this plugin is doing, including the deal it would make right now. "
                + "Works in a one-player lobby, where the shuffle itself does not run.");

            AvoidOccupiedSpawns = config.Bind(
                "Collision", "AvoidOccupiedSpawns", true,
                "Keep players from spawning on top of each other. Above four players everyone "
                + "has to share a spawn point, and sharing the same square metre gets people "
                + "stuck in one another. Each player is placed clear of those already spawned.");

            MinimumSeparation = config.Bind(
                "Collision", "MinimumSeparation", 1.0f,
                new ConfigDescription(
                    "How far apart players must spawn, in metres. Roughly two player widths. "
                    + "Too small and they still clip; too large and there is nowhere to put "
                    + "everyone and the search gives up.",
                    new AcceptableValueRange<float>(0f, 3f)));

            SearchRadiusFraction = config.Bind(
                "Collision", "SearchRadiusFraction", 0.8f,
                new ConfigDescription(
                    "How far from the dealt spot a player may be moved, as a fraction of the "
                    + "spawn point's own radius. Staying inside that radius keeps them on ground "
                    + "the map author laid out, rather than pushing them into a wall.",
                    new AcceptableValueRange<float>(0.1f, 1f)));

            SnapToGround = config.Bind(
                "Collision", "SnapToGround", true,
                "Put moved players on the actual ground. Moving someone sideways changes the "
                + "floor beneath them, so keeping the spawn point's height would leave them "
                + "hovering on a downslope or sunk into an upslope. The game snaps its own "
                + "spawn points this way at map load; this does the same for moved ones.");

            MaxGroundStep = config.Bind(
                "Collision", "MaxGroundStep", 1.5f,
                new ConfigDescription(
                    "How far the floor may sit above or below the spawn point, in metres, for a "
                    + "position to count as usable. This is what stops anyone being dropped into "
                    + "a pit or off a ledge next to a spawn point; such positions are skipped.",
                    new AcceptableValueRange<float>(0.1f, 10f)));

            RequireRoomToStand = config.Bind(
                "Collision", "RequireRoomToStand", true,
                "Also check there is space above the floor, so nobody is placed inside a crate, "
                + "a pillar or a wall. Turn off only if spawns are being rejected on a map where "
                + "they look fine.");

            RandomizeEachMatch = config.Bind(
                "Shuffle", "RandomizeEachMatch", true,
                "Pick a fresh arrangement for every map. Without this the shuffle is keyed "
                + "only to the round number, and since that resets at the start of each match, "
                + "round 1 deals exactly the same spawns every time. Turn it off only if you "
                + "want reproducible results for testing.");

            Salt = config.Bind(
                "Shuffle", "Salt", 0,
                "Shifts the whole sequence of deals. With RandomizeEachMatch off, the same "
                + "salt and round always produce the same arrangement, which makes bugs "
                + "reproducible.");
        }
    }
}
