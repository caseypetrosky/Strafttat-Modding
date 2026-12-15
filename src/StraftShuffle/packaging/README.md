# Straft Shuffle

Stops you spawning next to the same player every round.

## Why

STRAFTAT picks your spawn with `(round + playerId) % spawnPoints`. Everyone
moves up one spawn point per round **together**, so the arrangement only
rotates — the gap between you and anyone else never changes. Whoever starts one
spawn over from you in round 1 is still one spawn over in round 50.

This re-deals everyone into spawn points each round, and shuffles the spawn
points too, so both who you start near and which part of the map gets used
change every round.

Four players or fewer still get a spawn point each, same as vanilla. Above that
people share — maps only have four — but the load stays even and no point is
left empty.

## Install

Install through a mod manager, or drop `StraftShuffle.dll` into
`BepInEx/plugins/`.

**Only the host needs it.** Spawns are decided host-side, so mixed lobbies are
fine — anyone without it is unaffected.

## Requirements

- BepInEx 5

## Works with

- **moreStrafts** — no conflict.
- **MoreStrafts_UISpawnAddon** — detected automatically. It already spreads
  spawns apart, so this mod stops doing its own spreading and just decides who
  goes where. Nothing to configure.

## No more spawning inside each other

Above four players everyone has to share a spawn point, because maps only have
four. Sharing a point is fine; sharing the same square metre is not. Each player
is now placed clear of everyone already spawned, stepping outward in rings until
it finds room — while staying inside the spawn point's own area, so nobody gets
pushed into a wall.

The game does try this itself and doesn't succeed: its respawn check asks how
many colliders are near a spawn point but passes an empty buffer, so the answer
is always zero and it takes the spot regardless of who is standing there.

## And not in the floor

Moving a player sideways changes the ground under them, so a moved spawn is put
on the actual floor rather than kept at the spawn point's height — otherwise
they would hover on a downslope and sink into an upslope. Positions with no
floor under them, with floor far below (a pit or a ledge), or with no room to
stand (inside a crate or a wall) are skipped. If nowhere nearby works, the
player is placed on the authored spawn point itself, which is known good.

## Settings

`BepInEx/config/straftshuffle.cfg`

| Setting | Default | |
|---|---|---|
| `Enabled` | `true` | Off restores vanilla spawns |
| `MinimumPlayers` | `3` | Smaller matches are left alone |
| `OverrideTeamModes` | `false` | Team modes keep the game's own placement |
| `ClusterRadius` | `0.6` | Metres apart when players share a point |
| `SharedPointOffsets` | `Auto` | Defers to UISpawnAddon when installed |
| `RandomizeEachMatch` | `true` | Fresh arrangement every map |
| `Salt` | `0` | Shifts the sequence |
| `AvoidOccupiedSpawns` | `true` | Don't spawn on top of another player |
| `MinimumSeparation` | `1.0` | Metres players must spawn apart |
| `SearchRadiusFraction` | `0.8` | How far a player may be moved, as a fraction of the spawn point's radius |
| `SnapToGround` | `true` | Put moved players on the real floor |
| `MaxGroundStep` | `1.5` | How far the floor may sit from the spawn point, in metres |
| `RequireRoomToStand` | `true` | Skip spots inside crates, pillars or walls |

## Check it's working

Press **F10** on the host during a match:

```
spawns re-dealt so far  : 12
spawns moved clear      : 3
```

If that stays at `0`, the next line says why — usually too few players or a
team mode.

Anything that goes wrong falls back to normal spawning rather than breaking
your match.
