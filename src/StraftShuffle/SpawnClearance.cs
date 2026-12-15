// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace StraftShuffle
{
    /// <summary>A point on the horizontal plane. Vertical position is never changed.</summary>
    public readonly struct GroundPoint
    {
        public readonly float X;
        public readonly float Z;

        public GroundPoint(float x, float z)
        {
            X = x;
            Z = z;
        }

        public float DistanceTo(GroundPoint other)
        {
            float dx = X - other.X;
            float dz = Z - other.Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }

    /// <summary>Where a player ended up, and whether they had to be moved.</summary>
    public readonly struct Clearance
    {
        /// <summary>The position to spawn at.</summary>
        public readonly GroundPoint Position;

        /// <summary>True if the dealt position was occupied and this is an alternative.</summary>
        public readonly bool Moved;

        /// <summary>
        /// True if every candidate was occupied and the dealt position was used
        /// regardless. Spawning somewhere imperfect beats not spawning.
        /// </summary>
        public readonly bool GaveUp;

        /// <summary>How many positions were considered, for reporting.</summary>
        public readonly int Considered;

        public Clearance(GroundPoint position, bool moved, bool gaveUp, int considered)
        {
            Position = position;
            Moved = moved;
            GaveUp = gaveUp;
            Considered = considered;
        }
    }

    /// <summary>
    /// Keeps players from spawning on top of each other.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Above four players everyone has to share a spawn point, because maps only
    /// author four. Sharing a point is fine; sharing the same square metre is
    /// not, and a fixed offset per player does not help once two of them are
    /// dealt to the same place.
    /// </para>
    /// <para>
    /// The game does attempt this itself and does not succeed. Vanilla's
    /// mid-round respawn asks
    /// <c>Physics.OverlapSphereNonAlloc(point, radius, null, 5)</c> — with a
    /// null results buffer, so the count it compares against zero is always
    /// zero, and it takes the first point it looks at whether or not somebody is
    /// standing there.
    /// </para>
    /// <para>
    /// This searches outward from the dealt position in rings and takes the
    /// first spot far enough from everyone already spawned. It is pure and has
    /// no Unity types in it, so the search order can be tested off the game; the
    /// caller supplies the positions and applies the result. The order is fixed
    /// rather than random, so the same occupancy always resolves the same way.
    /// </para>
    /// </remarks>
    public static class SpawnClearance
    {
        /// <summary>Positions tried per ring. Eight gives 45° steps.</summary>
        private const int PointsPerRing = 8;

        /// <summary>
        /// Rings searched before giving up. With a separation of 1m inside a 3m
        /// spawn radius this is already more candidates than a ten-player lobby
        /// can occupy.
        /// </summary>
        private const int MaxRings = 4;

        /// <summary>
        /// Finds a spot near <paramref name="dealt"/> that is clear of everyone
        /// in <paramref name="occupied"/>.
        /// </summary>
        /// <param name="dealt">Where the shuffle put this player.</param>
        /// <param name="occupied">Players already spawned. Never includes this one.</param>
        /// <param name="minSeparation">How far apart players must be, in metres.</param>
        /// <param name="maxDistance">
        /// How far from the dealt position the search may stray. Keeping this
        /// inside the spawn point's own radius matters: that area is authored
        /// ground, so a player moved within it does not end up in a wall.
        /// </param>
        /// <param name="isStandable">
        /// Optional test for whether a position is somewhere a player can
        /// actually stand: on ground, not inside geometry, not off a ledge.
        /// Passed in rather than done here because answering it needs the
        /// physics scene, while the search order below does not — so the order
        /// stays testable off the game. The dealt position is never rejected by
        /// it: that one is an authored spawn point, which the game has already
        /// snapped to the ground.
        /// </param>
        public static Clearance Find(
            GroundPoint dealt,
            IReadOnlyList<GroundPoint> occupied,
            float minSeparation,
            float maxDistance,
            Func<GroundPoint, bool> isStandable = null)
        {
            // Nothing to avoid, or avoidance switched off by its own parameters.
            if (occupied == null || occupied.Count == 0 || minSeparation <= 0f)
                return new Clearance(dealt, moved: false, gaveUp: false, considered: 1);

            int considered = 1;
            if (IsClear(dealt, occupied, minSeparation))
                return new Clearance(dealt, moved: false, gaveUp: false, considered);

            // Step outward a separation at a time, so the first ring is the
            // closest place a player could legally stand.
            for (int ring = 1; ring <= MaxRings; ring++)
            {
                float radius = minSeparation * ring;
                if (radius > maxDistance) break;

                // Offset each ring's starting angle so candidates do not all sit
                // on the same spokes as the ring inside it.
                double phase = Math.PI / PointsPerRing * (ring - 1);

                for (int step = 0; step < PointsPerRing; step++)
                {
                    double angle = phase + 2.0 * Math.PI * step / PointsPerRing;
                    var candidate = new GroundPoint(
                        dealt.X + (float)Math.Cos(angle) * radius,
                        dealt.Z + (float)Math.Sin(angle) * radius);

                    considered++;
                    if (!IsClear(candidate, occupied, minSeparation)) continue;

                    // Clear of other players, but is there floor under it? A
                    // position off a ledge or inside a rock is worse than a
                    // crowded one.
                    if (isStandable != null && !isStandable(candidate)) continue;

                    return new Clearance(candidate, moved: true, gaveUp: false, considered);
                }
            }

            // Everywhere nearby is taken or unusable. Fall back to the dealt
            // position: it is an authored spawn point, so it is at worst
            // crowded, never in mid-air. An overlapping spawn is recoverable;
            // one inside the scenery is not.
            return new Clearance(dealt, moved: false, gaveUp: true, considered);
        }

        /// <summary>True if nothing in <paramref name="occupied"/> is too close.</summary>
        public static bool IsClear(GroundPoint point, IReadOnlyList<GroundPoint> occupied, float minSeparation)
        {
            if (occupied == null) return true;

            for (int i = 0; i < occupied.Count; i++)
                if (point.DistanceTo(occupied[i]) < minSeparation)
                    return false;

            return true;
        }
    }
}
