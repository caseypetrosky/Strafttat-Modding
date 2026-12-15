using System;
using System.Collections.Generic;
using System.Linq;
using StraftShuffle;

class Program
{
    static int failures;
    static void Check(bool ok, string what)
    {
        if (!ok) { Console.WriteLine($"  FAIL: {what}"); failures++; }
    }

    static GroundPoint P(float x, float z) => new GroundPoint(x, z);

    static void Main()
    {
        const float SEP = 1.0f;
        const float MAX = 2.4f;   // inside a 3m spawn radius

        // 1. An empty spawn point must not move anyone. Moving a player who had
        //    no reason to move would fight the shuffle's own placement.
        Console.WriteLine("1. clear spot is left alone");
        var none = SpawnClearance.Find(P(0, 0), new List<GroundPoint>(), SEP, MAX);
        Check(!none.Moved && !none.GaveUp, "nobody present: not moved");
        Check(none.Position.X == 0 && none.Position.Z == 0, "position unchanged");

        var far = SpawnClearance.Find(P(0, 0), new List<GroundPoint> { P(10, 10) }, SEP, MAX);
        Check(!far.Moved, "distant player does not displace anyone");

        // 2. Somebody standing on the spot must displace us, far enough.
        Console.WriteLine("2. occupied spot is vacated");
        var taken = SpawnClearance.Find(P(0, 0), new List<GroundPoint> { P(0, 0) }, SEP, MAX);
        Check(taken.Moved, "moved off an occupied spot");
        Check(taken.Position.DistanceTo(P(0, 0)) >= SEP - 1e-4f, "moved at least the separation away");

        // Near-misses count as occupied too, not just exact overlaps.
        var nearMiss = SpawnClearance.Find(P(0, 0), new List<GroundPoint> { P(0.3f, 0.1f) }, SEP, MAX);
        Check(nearMiss.Moved, "a player just too close still displaces us");
        Check(nearMiss.Position.DistanceTo(P(0.3f, 0.1f)) >= SEP - 1e-4f, "result clears the near player");

        // 3. The result must be clear of EVERY occupant, not just the first.
        Console.WriteLine("3. result clears everyone, with crowds");
        var rng = new Random(1234);
        for (int trial = 0; trial < 500; trial++)
        {
            int n = rng.Next(1, 7);
            var crowd = new List<GroundPoint>();
            for (int i = 0; i < n; i++)
                crowd.Add(P((float)(rng.NextDouble() * 3 - 1.5), (float)(rng.NextDouble() * 3 - 1.5)));

            var r = SpawnClearance.Find(P(0, 0), crowd, SEP, MAX);
            if (!r.GaveUp)
                Check(SpawnClearance.IsClear(r.Position, crowd, SEP),
                      $"trial {trial}: returned a position that is not actually clear");
        }

        // 4. Never wander outside the spawn point's own area. That area is
        //    authored ground; beyond it we could be placing someone in a wall.
        Console.WriteLine("4. search stays within bounds");
        for (int trial = 0; trial < 500; trial++)
        {
            var crowd = Enumerable.Range(0, 8)
                .Select(_ => P((float)(rng.NextDouble() * 4 - 2), (float)(rng.NextDouble() * 4 - 2)))
                .ToList();
            var r = SpawnClearance.Find(P(0, 0), crowd, SEP, MAX);
            Check(r.Position.DistanceTo(P(0, 0)) <= MAX + 1e-4f,
                  $"trial {trial}: strayed {r.Position.DistanceTo(P(0, 0)):F2}m, limit {MAX}m");
        }

        // 5. A hopeless case must still yield a spawn. Not spawning is worse
        //    than spawning badly.
        Console.WriteLine("5. gives up rather than failing");
        var wall = new List<GroundPoint>();
        for (float x = -3; x <= 3; x += 0.4f)
            for (float z = -3; z <= 3; z += 0.4f)
                wall.Add(P(x, z));
        var hopeless = SpawnClearance.Find(P(0, 0), wall, SEP, MAX);
        Check(hopeless.GaveUp, "reports that it gave up");
        Check(hopeless.Position.X == 0 && hopeless.Position.Z == 0, "falls back to the dealt position");
        Check(hopeless.Considered > 1, "actually searched before giving up");

        // 6. Same inputs, same answer. Spawns are computed per player in
        //    separate server RPCs, so the search must not wander.
        Console.WriteLine("6. deterministic");
        var fixedCrowd = new List<GroundPoint> { P(0, 0), P(1, 0), P(0, 1) };
        var a = SpawnClearance.Find(P(0, 0), fixedCrowd, SEP, MAX);
        for (int i = 0; i < 20; i++)
        {
            var b = SpawnClearance.Find(P(0, 0), fixedCrowd, SEP, MAX);
            Check(a.Position.X == b.Position.X && a.Position.Z == b.Position.Z, "repeat call agrees");
        }

        // 7. Sequential spawning: players arrive one at a time, each avoiding
        //    those already down. This is how a real round plays out.
        Console.WriteLine("7. ten players dealt to one point all end up apart");
        var placed = new List<GroundPoint>();
        int gaveUp = 0;
        for (int player = 0; player < 10; player++)
        {
            var r = SpawnClearance.Find(P(0, 0), placed, SEP, MAX);
            if (r.GaveUp) gaveUp++;
            else placed.Add(r.Position);
        }
        Console.WriteLine($"   placed {placed.Count}/10 with no overlap, {gaveUp} had nowhere to go");
        for (int i = 0; i < placed.Count; i++)
            for (int j = i + 1; j < placed.Count; j++)
                Check(placed[i].DistanceTo(placed[j]) >= SEP - 1e-4f,
                      $"placed players {i} and {j} are {placed[i].DistanceTo(placed[j]):F2}m apart");
        Check(placed.Count >= 8, $"only fitted {placed.Count} players around one point");

        // 9. The ground test must actually gate candidates. This is what keeps
        //    a moved player out of mid-air: the search skips anywhere without
        //    floor, rather than taking the first spot that is merely free of
        //    other players.
        Console.WriteLine("9. unstandable candidates are skipped");

        // A cliff edge: everything with x > 0 is a drop.
        Func<GroundPoint, bool> onLedge = p => p.X <= 0.001f;
        var occupiedCentre = new List<GroundPoint> { P(0, 0) };

        for (int trial = 0; trial < 200; trial++)
        {
            var r = SpawnClearance.Find(P(0, 0), occupiedCentre, SEP, MAX, onLedge);
            if (!r.GaveUp && r.Moved)
                Check(onLedge(r.Position), $"trial {trial}: moved onto ground the test rejected");
        }
        var ledge = SpawnClearance.Find(P(0, 0), occupiedCentre, SEP, MAX, onLedge);
        Check(ledge.Moved && onLedge(ledge.Position), "still finds the standable side of a ledge");

        // When nothing nearby has floor, fall back to the dealt position rather
        // than placing someone in the air. The dealt position is an authored
        // spawn point, so it is known good.
        var noFloor = SpawnClearance.Find(P(0, 0), occupiedCentre, SEP, MAX, _ => false);
        Check(noFloor.GaveUp, "no standable candidate: reports giving up");
        Check(!noFloor.Moved, "no standable candidate: does not move the player");
        Check(noFloor.Position.X == 0 && noFloor.Position.Z == 0, "falls back to the spawn point");

        // The ground test must never override player separation.
        var bothRules = SpawnClearance.Find(P(0, 0), occupiedCentre, SEP, MAX, _ => true);
        Check(bothRules.Moved && SpawnClearance.IsClear(bothRules.Position, occupiedCentre, SEP),
              "all-standable ground does not let it ignore other players");

        // Sequential placement on a half-blocked spawn: everyone placed must be
        // both clear of the others and on valid ground.
        var standingPlaced = new List<GroundPoint>();
        for (int player = 0; player < 8; player++)
        {
            var r = SpawnClearance.Find(P(0, 0), standingPlaced, SEP, MAX, onLedge);
            if (r.GaveUp) continue;
            Check(onLedge(r.Position), $"player {player} placed off the ledge");
            Check(SpawnClearance.IsClear(r.Position, standingPlaced, SEP), $"player {player} overlaps someone");
            standingPlaced.Add(r.Position);
        }
        Console.WriteLine($"   placed {standingPlaced.Count} players on the standable half");

        // 8. Degenerate input must not throw.
        Console.WriteLine("8. edge cases");
        Check(!SpawnClearance.Find(P(0, 0), null, SEP, MAX).Moved, "null occupancy handled");
        Check(!SpawnClearance.Find(P(0, 0), new List<GroundPoint> { P(0, 0) }, 0f, MAX).Moved,
              "zero separation disables avoidance");
        Check(SpawnClearance.Find(P(0, 0), new List<GroundPoint> { P(0, 0) }, SEP, 0f).GaveUp,
              "zero search radius gives up rather than straying");

        Console.WriteLine(failures == 0 ? "\nALL PASS" : $"\n{failures} FAILURES");
        Environment.Exit(failures == 0 ? 0 : 1);
    }
}
