// SPDX-License-Identifier: GPL-3.0-or-later
using UnityEngine;

namespace StraftShuffle
{
    /// <summary>
    /// Works out whether a position has floor under it, and at what height.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Moving a player sideways from their spawn point changes the ground
    /// beneath them. Keeping the spawn point's own height would leave them
    /// hanging in the air on a downslope, or buried to the knees on an upslope,
    /// and dropped into nothing at a ledge. The game itself does not have this
    /// problem for its authored points because <c>SpawnPoint.Awake</c> snaps
    /// each one down onto the ground at scene load:
    /// </para>
    /// <code>
    /// Ray ray = new Ray(transform.position, Vector3.down);
    /// if (Physics.Raycast(ray, out RaycastHit hit, 10f))
    ///     transform.position = hit.point + Vector3.up * 0.2f;
    /// </code>
    /// <para>
    /// So any position this mod moves a player to gets the same treatment, with
    /// the same 0.2m lift off the surface, plus two checks the authored points
    /// do not need: that the floor found is near the spawn point's own height
    /// rather than at the bottom of a pit, and that there is room to stand
    /// rather than solid rock.
    /// </para>
    /// <para>
    /// Layers are left to Unity's defaults, exactly as the game's own snap does
    /// — no mask is guessed at — and triggers are ignored, since a trigger
    /// volume is not floor.
    /// </para>
    /// </remarks>
    internal static class GroundCheck
    {
        /// <summary>How far above a surface a player is placed, matching the game's own snap.</summary>
        private const float StandOffset = 0.2f;

        /// <summary>How far above the reference height the downward ray starts, to clear small steps.</summary>
        private const float ProbeLift = 0.6f;

        /// <summary>How far down to look for floor, matching the game's 10m.</summary>
        private const float ProbeDepth = 10f;

        /// <summary>Radius of the room-to-stand check.</summary>
        private const float BodyRadius = 0.35f;

        /// <summary>Height above the floor at which room is checked — roughly chest height.</summary>
        private const float BodyCheckHeight = 1.0f;

        /// <summary>
        /// Finds the standing position at <paramref name="x"/>, <paramref name="z"/>.
        /// </summary>
        /// <param name="referenceY">
        /// The spawn point's own height. Floor far above or below this is a
        /// different storey, a pit, or the far side of a ledge, not this spot's
        /// ground.
        /// </param>
        /// <param name="maxStep">How far the floor may sit from <paramref name="referenceY"/>.</param>
        /// <param name="requireRoom">Whether to also check there is space to stand.</param>
        /// <param name="standing">Where to place the player, on success.</param>
        /// <returns>False if there is no usable floor here.</returns>
        public static bool TryFindStanding(
            float x, float z, float referenceY,
            float maxStep, bool requireRoom,
            out Vector3 standing)
        {
            standing = new Vector3(x, referenceY, z);

            var origin = new Vector3(x, referenceY + ProbeLift, z);
            if (!Physics.Raycast(origin, Vector3.down, out var hit, ProbeLift + ProbeDepth,
                                 Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return false;   // nothing underneath: a hole, or off the map

            // A floor much lower or higher than the spawn point is not this
            // spot's ground. Dropping someone down a pit counts as a worse
            // outcome than letting them spawn crowded.
            if (Mathf.Abs(hit.point.y - referenceY) > maxStep) return false;

            var candidate = hit.point + Vector3.up * StandOffset;

            // Floor found, but the space above it may be solid - inside a crate,
            // a pillar, or a wall whose face the downward ray passed through.
            if (requireRoom &&
                Physics.CheckSphere(candidate + Vector3.up * BodyCheckHeight, BodyRadius,
                                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return false;

            standing = candidate;
            return true;
        }
    }
}
