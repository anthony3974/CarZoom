using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarGame.Core;
using CarGame.Traffic;
using CarGame.Vehicle;
using UnityEditor;
using UnityEngine;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Stress test of the driving logic with no scene: many seeded drives with scripted drivers.
    /// Unity -batchmode -quit -executeMethod CarGame.EditorTools.SimCheck.Run [-checkOut DIR]
    /// </summary>
    public static class SimCheck
    {
        const int Cars = DriveWorld.TrafficCount, Seeds = 60;
        const float Seconds = 120;
        const float Dt = DriveWorld.StepTime;

        class Tally
        {
            public int drives, hits, bad, lowTraffic;
            public double distance, time, wallTime;
            public float worstOverlap, longestOverlap, longestWall, longestStuck, ahead;
            public long samples;
        }

        static readonly List<string> lines = new List<string>();
        static bool failed;

        static void Check(string name, bool ok, string detail)
        {
            lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}");
            failed |= !ok;
        }

        public static void Run()
        {
            lines.Clear();
            failed = false;

            Handling();
            Tunneling();

            var parked = Drive("parked", Cars, _ => new DriveControls { brake = 1 });
            var cruise = Drive("cruise", Cars, w => new DriveControls { throttle = w.player.v < 28 ? 1 : 0 });
            var ram = Drive("flat out, no steering", Cars, _ => new DriveControls { throttle = 1 });
            var weave = Drive("flat out, weaving", Cars, Weaver);
            var random = new System.Random(7);
            var held = new DriveControls();
            var wild = Drive("random inputs", Cars, w =>
            {
                if (random.NextDouble() < Dt * 2)
                    held = new DriveControls
                    {
                        steer = random.Next(-1, 2), throttle = random.NextDouble() < 0.7 ? 1 : 0,
                        brake = random.NextDouble() < 0.15 ? 1 : 0,
                    };
                return held;
            });

            foreach (var (name, t) in new[] { ("parked", parked), ("cruise", cruise), ("ram", ram), ("weave", weave), ("random", wild) })
            {
                Check($"{name}: numbers stay finite and cars stay between the barriers", t.bad == 0, $"{t.bad} bad steps");
                Check($"{name}: no car stays inside another", t.longestOverlap < 0.25f,
                    $"deepest {t.worstOverlap:F2} m, longest over 0.2 m {t.longestOverlap:F2} s");
                lines.Add($"INFO  {name}: {t.hits / (t.time / 60):F1} bumps a minute, average {t.distance / t.time * 3.6:F0} km/h, " +
                          $"{t.ahead / t.samples:F1} cars within 200 m ahead, longest closed road ahead {t.longestWall:F1} s, " +
                          $"closed {t.wallTime / t.time:P1} of the time");
            }
            Check("a standing player is rarely run into", parked.hits / (parked.time / 60) < 1,
                $"{parked.hits} bumps in {parked.time / 60:F0} minutes");
            Check("ramming through traffic keeps going", ram.distance / ram.time > 25, $"average {ram.distance / ram.time * 3.6:F0} km/h");
            // The fastest lane runs at 108 km/h: weaving has to clearly beat it.
            Check("a weaving driver gets through", weave.distance / weave.time * 3.6f > 130, $"average {weave.distance / weave.time * 3.6:F0} km/h");
            Check("the player is never held for long", ram.longestStuck < 5 && weave.longestStuck < 5,
                $"longest under 30 km/h at full throttle: ramming {ram.longestStuck:F1} s, weaving {weave.longestStuck:F1} s");
            Check("a closed road opens again", weave.longestWall < 8 && cruise.longestWall < 12,
                $"longest: weaving {weave.longestWall:F1} s, cruising {cruise.longestWall:F1} s");
            Check("there is traffic to weave through", weave.ahead / weave.samples > 4,
                $"{weave.ahead / weave.samples:F1} cars within 200 m ahead");

            var report = string.Join("\n", lines);
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, "-checkOut");
            if (i >= 0)
            {
                Directory.CreateDirectory(args[i + 1]);
                File.WriteAllText(Path.Combine(args[i + 1], "sim.txt"), report + "\n");
            }
            Debug.Log("SIMCHECK\n" + report);
            if (failed) throw new InvalidOperationException("Simulation checks failed:\n" + report);
        }

        static void Handling()
        {
            var car = new PlayerCar();
            float t = 0, to100 = 0;
            for (; t < 60; t += Dt)
            {
                car.Step(new DriveControls { throttle = 1 }, Dt);
                if (to100 == 0 && car.v >= 100 / 3.6f) to100 = t;
            }
            var top = car.v * 3.6f;
            Check("acceleration", to100 > 3 && to100 < 7 && top > 230 && car.gear == 6,
                $"0-100 km/h in {to100:F1} s, {top:F0} km/h after a minute, gear {car.gear}");

            car.v = 30;
            var x = car.x;
            var change = 0f;
            for (t = 0; t < 3 && change == 0; t += Dt)
            {
                car.Step(new DriveControls { steer = 1, throttle = 0.3f }, Dt);
                if (car.x - x >= RoadModel.LaneWidth) change = t;
            }
            Check("lane change at 108 km/h", change > 0.35f && change < 0.9f, $"{change:F2} s");

            car.v = 100 / 3.6f;
            var from = car.s;
            for (t = 0; t < 10 && car.v > 0; t += Dt) car.Step(new DriveControls { brake = 1 }, Dt);
            Check("braking from 100 km/h", car.v == 0 && car.s - from < 45, $"{car.s - from:F0} m");

            var still = car.x;
            for (t = 0; t < 1; t += Dt) car.Step(new DriveControls { steer = 1 }, Dt);
            Check("no sideways slide at rest", Mathf.Abs(car.x - still) < 0.05f, $"{car.x - still:F3} m");
        }

        /// <summary>Top speed straight at a standing car, at several offsets: always a bump, never through.</summary>
        static void Tunneling()
        {
            var problems = new List<string>();
            foreach (var offset in new[] { 0f, 0.4f, 1.1f, 1.7f })
            {
                var world = new DriveWorld(1, 1);
                var other = world.traffic[0];
                var player = world.player;
                player.v = 300 / 3.6f; // beyond top speed, so the first step brings it to the limit
                other.s = other.previousS = 40;
                other.x = other.previousX = offset;
                other.v = 0;
                other.patience = 100;
                var passedThrough = false;
                for (var t = 0f; t < 2; t += Dt)
                {
                    other.patience = 100;
                    world.Step(new DriveControls { throttle = 1 });
                    var dx = Mathf.Abs(other.x - player.x);
                    var ds = Mathf.Abs((float)(other.s - player.s));
                    passedThrough |= dx < RoadModel.CarHalfWidth && ds < RoadModel.CarHalfLength;
                }
                if (passedThrough || world.hits == 0 || player.v < 10)
                    problems.Add($"offset {offset}: hits {world.hits}, through {passedThrough}, speed {player.v:F0}");
            }
            Check("no passing through at top speed", problems.Count == 0, problems.Count == 0 ? "4 offsets" : string.Join("; ", problems));
        }

        /// <summary>A simple good driver: heads for the lane with the most room.</summary>
        internal static DriveControls Weaver(DriveWorld world)
        {
            var player = world.player;
            var current = RoadModel.NearestLane(player.x);
            var best = current;
            var room = Room(world, current) + 15;
            foreach (var lane in new[] { current - 1, current + 1 })
            {
                if (lane < 0 || lane >= RoadModel.Lanes || Beside(world, lane)) continue;
                var r = Room(world, lane);
                if (r > room) { room = r; best = lane; }
            }
            var controls = new DriveControls
            {
                steer = Mathf.Clamp((RoadModel.LaneX(best) - player.x) * 1.2f, -1, 1),
                throttle = 1,
            };
            var ahead = Room(world, current);
            if (best == current && ahead < player.v * 0.5f) { controls.throttle = 0; controls.brake = 0.6f; }
            return controls;
        }

        static float Room(DriveWorld world, int lane) => world.traffic
            .Where(c => Mathf.Abs(c.x - RoadModel.LaneX(lane)) < 2 && c.s > world.player.s)
            .Select(c => (float)(c.s - world.player.s) - 4.6f).DefaultIfEmpty(400).Min();

        static bool Beside(DriveWorld world, int lane) => world.traffic
            .Any(c => Mathf.Abs(c.x - RoadModel.LaneX(lane)) < 2 && c.s - world.player.s > -7 && c.s - world.player.s < 9);

        static Tally Drive(string name, int cars, Func<DriveWorld, DriveControls> driver)
        {
            var tally = new Tally();
            for (var seed = 1; seed <= Seeds; seed++)
            {
                var world = new DriveWorld(cars, seed);
                var overlap = new Dictionary<(int, int), float>();
                float stuck = 0;
                var walls = new Dictionary<TrafficCar, float>();
                var steps = (int)(Seconds / Dt);
                var all = new CarState[cars + 1];
                all[0] = world.player;
                world.traffic.CopyTo(all, 1);
                for (var step = 0; step < steps; step++)
                {
                    var controls = driver(world);
                    world.Step(controls);
                    foreach (var c in all)
                        if (double.IsNaN(c.s) || float.IsNaN(c.x) || float.IsNaN(c.v) || Mathf.Abs(c.x) > RoadModel.Limit + 0.01f ||
                            c.v < 0 || c.v > 100) tally.bad++;
                    if (step % 6 != 0) continue;
                    const float sample = 6 * Dt;
                    for (var i = 0; i < all.Length; i++)
                    for (var j = i + 1; j < all.Length; j++)
                    {
                        var depth = Mathf.Min(2 * RoadModel.CarHalfWidth - Mathf.Abs(all[i].x - all[j].x),
                            2 * RoadModel.CarHalfLength - Mathf.Abs((float)(all[i].s - all[j].s)));
                        if (depth > 0.2f)
                        {
                            overlap.TryGetValue((i, j), out var held);
                            overlap[(i, j)] = held + sample;
                            tally.worstOverlap = Mathf.Max(tally.worstOverlap, depth);
                            tally.longestOverlap = Mathf.Max(tally.longestOverlap, held + sample);
                        }
                        else overlap.Remove((i, j));
                    }
                    var near = world.traffic.Where(c => c.s - world.player.s > 5 && c.s - world.player.s < 200).ToArray();
                    tally.ahead += near.Length;
                    tally.samples++;
                    var closed = ClosedRoad(near).ToArray();
                    foreach (var gone in walls.Keys.Except(closed).ToArray()) walls.Remove(gone);
                    foreach (var middle in closed)
                    {
                        walls.TryGetValue(middle, out var held);
                        walls[middle] = held + sample;
                        tally.longestWall = Mathf.Max(tally.longestWall, held + sample);
                        tally.wallTime += sample;
                    }
                    stuck = controls.throttle > 0.9f && world.player.v < 30 / 3.6f && step * Dt > 5 ? stuck + sample : 0;
                    tally.longestStuck = Mathf.Max(tally.longestStuck, stuck);
                }
                tally.hits += world.hits;
                tally.distance += world.player.s;
                tally.time += Seconds;
                tally.drives++;
            }
            Debug.Log($"SIMCHECK drove {name}");
            return tally;
        }

        /// <summary>
        /// Places ahead where every lane is blocked within a stretch too short to thread: three
        /// cars, one a lane, within eight metres of each other. Named by the car in the middle.
        /// </summary>
        static IEnumerable<TrafficCar> ClosedRoad(TrafficCar[] near)
        {
            foreach (var middle in near.Where(c => RoadModel.NearestLane(c.x) == 1))
            {
                var beside = near.Where(c => Math.Abs(c.s - middle.s) < 8).ToArray();
                if (beside.Any(c => RoadModel.NearestLane(c.x) == 0) && beside.Any(c => RoadModel.NearestLane(c.x) == 2)) yield return middle;
            }
        }
    }
}
