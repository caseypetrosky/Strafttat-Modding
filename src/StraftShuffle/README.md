# Straft Shuffle

Re-deals spawn points every round, so you stop starting next to the same players
all match.

## The problem

Vanilla picks a spawn like this (`PlayerManager.cs:352`):

```csharp
spawnPoint = CurrentSpawnPoints[(ScoreManager.Instance.TakeIndex + ClientScript.PlayerId) % CurrentSpawnPoints.Length];
```

`TakeIndex` is the round counter, so every player advances one spawn point per
round — **together**. The whole arrangement rotates, but the *gap* between any
two players never changes. Player 2 and player 3 are adjacent in round 1 and
still adjacent in round 50.

Above 4 players it gets worse: maps only ship two spawn sets, tagged
`Spawnpoints` (1v1) and `Spawnpoints4Player`, so ids collide under `% 4` — and
because the formula is fixed, the *same pairs* collide every single round.

Measured over 300 rounds, how often a given pair of players changes from
sharing/not-sharing a spawn point:

| Players | Vanilla | Straft Shuffle |
|---|---|---|
| 5  | 0.0% | 17.8% |
| 8  | 0.0% | 24.2% |
| 10 | 0.0% | 28.9% |

Vanilla is not "rarely" — it is *never*.

**At 4 players or fewer** nobody shares a point, so the question is instead
whether the *arrangement* changes — measured as how many distinct relative
positions a given pair ever occupies over 400 rounds (3 is the most possible
when nobody shares):

| Players (4 spawn points) | Vanilla | Straft Shuffle |
|---|---|---|
| 2  | 1.0 | 3.0 |
| 3  | 1.0 | 3.0 |
| 4  | 1.0 | 3.0 |

Vanilla sees exactly **one** arrangement, forever: if someone starts one spawn
point away from you in round 1, they are one spawn point away for the rest of
the match. This reaches every arrangement available.

## What this does

Each round, players are dealt into seats through a permutation seeded by the
round number, and the map's spawn points are shuffled independently. Seats then
map round-robin onto that shuffled order, so who shares a point, the order
around it, and which part of the map is used all change from round to round.

Shuffling the points as well as the players is what keeps small lobbies honest:
mapping seats straight onto points would confine a 3-player match to the first
three spawns (never using the fourth) and would always leave two players on
adjacent points rather than sometimes opposite ones.

Where more players than points exist, everyone sharing a point is spread evenly
around a small circle (`ClusterRadius`, default 0.6 m), rotated a little each
round so the cluster isn't always oriented the same way.

## What it looks like

7 players (A-G) on a 4-point map. Vanilla — the whole board shifts one column
per round, so D is alone every round and A is beside E every round, forever:

```
        point 0      point 1      point 2      point 3
round 0:  A,E          B,F          C,G          D
round 1:  D            A,E          B,F          C,G
round 2:  C,G          D            A,E          B,F
round 3:  B,F          C,G          D            A,E
```

Straft Shuffle — the pairings and the loner change every round:

```
        point 0      point 1      point 2      point 3
round 0:  F,G          C            B,E          A,D
round 1:  A,C          F            E,G          B,D
round 2:  D,G          E,F          A,B          C
round 3:  A,D          F,G          C            B,E
```

Note every point stays occupied and the load stays even — three points with two
players and one with a single player, never four crowded onto one spawn while
another sits empty. With 4 players or fewer everyone gets their own point, as
vanilla does; only the arrangement changes.

## Checking it is actually running

Press **F10** in a lobby. Unlike the shuffle itself, the report works with one
player:

```
---- spawn shuffle report ----
enabled                 : True
detected mods           : moreStrafts=0.1.0, UISpawnAddon=2.1.0
we offset shared points : False (left to UISpawnAddon)
spawns re-dealt so far  : 12
last spawn outcome      : round 3: player 0 -> point 2 (alone)
round index             : 3
players present         : 1 [0]
minimum to act          : 3
spawn points on this map: 4
dry run for 3 players (round 3):
   player 0 -> point 1 (alone)
   player 1 -> point 3 (alone)
   player 2 -> point 0 (alone)
------------------------------
```

Two lines carry the weight. **`spawns re-dealt so far`** is the honest one — if
it stays at 0 after several rounds, the plugin is not doing anything, whatever
else the log says. **`last spawn outcome`** then says why, naming the reason
rather than leaving you to guess:

```
last spawn outcome      : 1 player(s), minimum is 3
last spawn outcome      : game members unresolved (ScoreManager.Instance)
last spawn outcome      : team mode, and OverrideTeamModes is off
```

The dry run deals a hypothetical roster against the real spawn points and the
real round number, so you can see the shuffle working without gathering a group.
Press F10 across a few rounds and the assignments should move.

## Config

`BepInEx/config/straftshuffle.cfg`

| Setting | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | Off restores vanilla spawn order |
| `MinimumPlayers` | `3` | Smaller matches are left alone |
| `OverrideTeamModes` | `false` | Team modes keep the game's hand-tuned 2v2 placement |
| `ClusterRadius` | `0.6` | Metres apart when players share a point |
| `Salt` | `0` | Change for a different sequence; same salt + round = same deal |

## Why the seed includes the map, not just the round

The deal is a pure function of `(round, salt)` because it has to be — spawning
runs once per player in separate server RPCs, and anything stateful could hand
two players the same seat.

But the round counter **resets to zero every match**. With a fixed salt that
made the opening round of every match identical: you started beside the same
person on every new map, forever. Exactly the problem this mod exists to solve,
reintroduced one level up.

`MatchSeed` fixes it without giving up that purity. It is re-rolled on map load
— a boundary that never falls midway through a round, so every player's spawn
call in a given round still sees the same value. No network sync is needed,
since only the host ever computes a deal.

Measured over 200 matches looking only at round 0, on a four-point map:

| Players | Distinct opening arrangements |
|---|---|
| 3  | 24 (every one possible) |
| 5  | 140 |
| 8  | 192 |
| 10 | 200 (all different) |

Setting `RandomizeEachMatch = false` restores the old fixed behaviour, which is
useful when reproducing a bug.

## Collision avoidance

Above four players spawn points must be shared, and a fixed per-player offset
does not help once two players are dealt to the same place. Each spawn is
therefore checked against everyone already down and stepped outward in rings
until it clears them.

**Vanilla attempts this and fails.** `PlayerManager.ReturnSpawnPoint` asks:

```csharp
int size = Physics.OverlapSphereNonAlloc(spawnPoint.transform.position, spawnPoint.Radius, null, 5);
if (size == 0) { return spawnPoint.transform; }
```

The results buffer is `null`, so nothing can be written to it and the count is
always zero — the check always passes and the first shuffled point is taken
whether or not somebody is standing in it.

Occupancy here is read from each `PlayerManager`'s own private `SpawnedObject`
rather than from a physics query. That answers exactly "where are the other
players", with no layer mask to guess at, and avoids repeating the above.

Spawning is sequential — one server RPC per player — so each arrival sees those
placed before it and steps around them. That is what makes the approach work
without any coordination.

The search stays within `SearchRadiusFraction` of the spawn point's own
`Radius` (a serialised field, 3 m by default). Inside that radius the ground is
authored and walkable; beyond it nothing is promised, so a player is never
moved out of it. If every candidate is taken the player is spawned at the dealt
position anyway and the report counts it — an overlapping spawn is recoverable,
a missing one is not.

## Ground

Moving a player sideways changes the floor beneath them. Keeping the spawn
point's own height would leave them hovering on a downslope, sunk into an
upslope, or dropped into nothing at a ledge. The game does not hit this for its
authored points because `SpawnPoint.Awake` snaps each one down at map load:

```csharp
Ray ray = new Ray(transform.position, Vector3.down);
if (Physics.Raycast(ray, out RaycastHit hit, 10f))
    transform.position = hit.point + Vector3.up * 0.2f;
```

`GroundCheck` does the same for any position this mod moves a player to, with
the same 0.2 m lift, plus two tests the authored points do not need: the floor
must be within `MaxGroundStep` of the spawn point's height, which is what
rejects pits and the far side of ledges, and there must be room to stand, which
rejects the inside of a crate or a wall whose face the downward ray passed
through. Layers are left to Unity's defaults exactly as the game's own snap
does, and triggers are ignored.

The test is passed *into* the clearance search as a delegate rather than done
inside it, so candidates off a ledge are skipped during the search instead of
being discovered afterwards — while `SpawnClearance` itself stays free of Unity
types and testable. If no candidate has usable floor, the player is placed on
the authored spawn point, which the game has already grounded.

`SpawnClearance` is pure, with no Unity types, and tested off the game in
`tests/SpawnClearanceTests`: ten players dealt to a single point are all placed
without overlap, and with a simulated cliff edge every placed player ends up on
the standable side.

## Design notes

**Where it patches.** `PlayerManager` has two `SpawnPlayer` overloads. The
four-argument one (`suit, cig, position, rotation`) just places a body, and
`CmdRespawn` uses it for mid-round respawns via `ReturnSpawnPoint`. Patching
that would hijack respawns as well. The round-start *decision* is made in the
two-argument overload, so that is the one taken over — respawns are untouched.

**Why the logic is a pure function.** Spawning happens inside a `[ServerRpc]`,
which means it runs on the server once per player, in separate invocations. A
running RNG would deal two players the same seat. So `SpawnAssignment` takes
`(playerId, playerIds, spawnPointCount, roundIndex, salt)` and nothing else,
rebuilding the whole permutation each call — at ten players that costs nothing
next to spawning a character. It uses its own xorshift PRNG rather than
`UnityEngine.Random`, whose global state would break reproducibility.

**Failure is always vanilla.** Every bail-out path returns `true` so the
original method runs. A missing field, an unknown player, a map with no spawn
points, or an outright exception all degrade to stock behaviour rather than
leaving someone unspawned. Errors log once, not every spawn.

**No `Assembly-CSharp` reference.** All game access goes through `GameAccess`
using `AccessTools`, resolved once and cached. A renamed field produces a
warning naming exactly what is missing, and the plugin stands down.

## Playing nicely with the other mods

This is an addon, not a replacement. It patches vanilla, needs nothing else
installed, and cooperates with what is:

| Installed | What happens |
|---|---|
| Nothing else | We deal the spawn points and separate players who share one. |
| MoreStrafts_UISpawnAddon | We deal the spawn points; **it** separates players, since it already offsets every spawn. |

`SharedPointOffsets` controls this — `Auto` (the default) does the above,
`Always` offsets regardless and stacks with the addon's, `Never` never offsets.
Both moreStrafts and the addon are declared as *soft* dependencies, so BepInEx
loads this after them when present and it still loads alone when not.

## Interaction with MoreStrafts_UISpawnAddon

Worth knowing: **moreStrafts contains no spawn code whatsoever** — the circular
spawn offsets people attribute to it come from the separate UISpawnAddon, which
prefixes the *four-argument* `SpawnPlayer` and adds `playerId * 36°` at a fixed
0.5 m.

Since that patch sits on a different method, both would apply and the offsets
would stack. Rather than asking you to hand-tune `ClusterRadius` around that,
the default now detects the addon and leaves separation entirely to it — we
decide *who shares a spawn point*, it decides *how they stand apart*. The two
compose cleanly with no tuning.

None of the addon's code was reused here; it has no public source and no
license. It was read only to understand the existing behaviour.

## Known issue fixed in 0.1.1

Versions before this resolved `ScoreManager.Instance` with
`AccessTools.Property`. STRAFTAT declares it as a static **field**, so the
lookup returned null, `GameAccess` concluded the game had changed, and the
plugin stood down on every spawn — compiling cleanly and logging a plausible
warning while never actually re-dealing anything. Singletons are now read
through `StaticAccess`, which accepts either form, and a regression test covers
it.

## Identity in the shipped package

The published package deliberately carries no personal identifiers. The plugin
GUID is `straftshuffle` (not a name-derived one), `website_url` in
`packaging/manifest.json` is empty, and the player-facing readme links nowhere.

That matters because Thunderstore turns `website_url` into a prominent link on
the package page, and a GitHub profile link exposes whatever real name that
account carries. If you ever want the package to point somewhere, use a URL you
are happy to have read by strangers.

## Status

The assignment logic is **unit-tested off the game** (see
`docs/STRAFT-SHUFFLE-TESTS.md`): the deal is verified to be a bijection, stable
across repeated calls, independent of player-list order, correct in its occupant
counts, and safe on degenerate input. The measured table above comes from those
tests.

The Harmony patch itself is compile-verified but **has not been run in-game**.
First-run checks: that the prefix is reached at round start, that positions land
inside the map rather than in geometry, and that `ClusterRadius` looks sane with
6+ players.
