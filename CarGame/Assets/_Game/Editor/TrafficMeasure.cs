using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarGame.Core;
using CarGame.Vehicle;
using UnityEngine;

namespace CarGame.EditorTools
{
    /// <summary>
    /// The route checker's own test, with traffic planted by hand, and the measurement of how often
    /// the real traffic leaves a way through. Plain code: tools/routes.py runs it without the editor.
    /// </summary>
    public static class TrafficMeasure
    {
        const float Dt = DriveWorld.StepTime;
        /// <summary>How often a drive is judged.</summary>
        const float Sample = 0.5f;
        /// <summary>Time after a bump in which a missing route is excused.</summary>
        const float Excused = 2;

        public delegate DriveControls Driver(DriveWorld world);

        // ---- Self-test -------------------------------------------------------------------------

        struct Planted
        {
            public float lane, along, speed;
        }

        static Planted Car(int lane, float along, float speed) => new Planted { lane = lane, along = along, speed = speed };

        static DriveWorld Plant(float speed, params Planted[] cars)
        {
            var world = new DriveWorld(cars.Length, 1);
            world.player.v = speed;
            world.player.x = world.player.previousX = 0;
            for (var i = 0; i < cars.Length; i++)
            {
                var car = world.traffic[i];
                var lane = (int)cars[i].lane;
                car.lane = car.fromLane = car.signalLane = lane;
                car.s = car.previousS = world.player.s + cars[i].along;
                car.x = car.previousX = RoadModel.LaneX(lane);
                world.Release(car, cars[i].speed);
                car.v = cars[i].speed;
                car.vx = car.shove = car.signalling = car.bumped = 0;
                car.patience = 1000; // planted traffic stays in its lanes
            }
            return world;
        }

        public static void SelfTest(Action<string, bool, string> check)
        {
            var route = new RouteCheck();

            void Expect(string name, bool wanted, Func<DriveWorld> make)
            {
                var player = route.FromPlayer(make());
                var road = route.Road(make());
                check($"route checker, {name}", player.found == wanted && road.found == wanted && !player.gaveUp && !road.gaveUp,
                    $"expected {(wanted ? "a route" : "none")}; from the player {Word(player)}, road {Word(road)}");
            }

            Expect("two abreast leave a lane", true, () => Plant(36, Car(0, 40, 25), Car(1, 40, 25)));
            Expect("three abreast", false, () => Plant(36, Car(0, 40, 25), Car(1, 40, 25), Car(2, 40, 25)));
            Expect("diagonal wall", false, () => Plant(36, Car(0, 40, 25), Car(1, 47, 25), Car(2, 54, 25)));
            Expect("diagonal wall, other way", false, () => Plant(36, Car(2, 40, 25), Car(1, 47, 25), Car(0, 54, 25)));
            Expect("wide stagger to weave through", true, () => Plant(36, Car(1, 35, 25), Car(0, 65, 25), Car(2, 95, 25)));

            var queued = route.FromPlayer(Plant(25, Car(0, 14, 25), Car(1, 14, 25), Car(2, 14, 25)));
            check("route checker, queueing behind a wall is no route", !queued.found, Word(queued));
            var overtake = route.FromPlayer(Plant(25, Car(1, 25, 25)));
            check("route checker, slow behind one car", overtake.found, Word(overtake));

            // A gap in lane 0 and 2 further up cannot be reached past the cars alongside.
            var boxed = route.FromPlayer(Plant(36, Car(1, 16, 25), Car(0, 0, 36), Car(2, 0, 36)));
            check("route checker, boxed in beside an open road", !boxed.found, Word(boxed));

            // A wall whose right-hand car pulls away: above 150 km/h there is time only by braking.
            Func<DriveWorld> opening = () => Plant(65, Car(0, 75, 25), Car(1, 75, 25), Car(2, 75, 33));
            var braking = route.FromPlayer(opening());
            var without = route.FromPlayer(opening(), noBraking: 100);
            check("route checker, braking only above 150 km/h", braking.found && !without.found,
                $"braking to 150 allowed {Word(braking)}, not allowed {Word(without)}");
            // The same kind of wall, nearer and below 150 km/h: braking would do it, so there is no route.
            Func<DriveWorld> close = () => Plant(41, Car(0, 24, 25), Car(1, 24, 25), Car(2, 24, 29));
            var late = route.FromPlayer(close());
            var allowed = route.FromPlayer(close(), noBraking: 25);
            check("route checker, no braking below 150 km/h", !late.found && allowed.found,
                $"as ruled {Word(late)}, if braking were allowed {Word(allowed)}");

            Replay(check, "weaving through a stagger", Plant(36, Car(1, 35, 25), Car(0, 65, 25), Car(2, 95, 25)));
            Replay(check, "braking through an opening wall", opening());
        }

        static string Word(RouteCheck.Result result) => result.found ? "found" : result.gaveUp ? "gave up" : "none";

        /// <summary>A route that is found can really be driven: follow it in the game's own steps.</summary>
        static void Replay(Action<string, bool, string> check, string name, DriveWorld world)
        {
            var driver = Follower();
            var last = world.traffic.Max(c => c.s);
            for (var t = 0f; t < 20 && world.player.s < world.traffic.Max(c => c.s) + 6; t += Dt)
                world.Step(driver(world));
            var passed = world.traffic.All(c => c.s < world.player.s);
            check($"route checker, driven: {name}", passed && world.hits == 0, $"passed {passed}, bumps {world.hits}");
        }

        // ---- Drivers ---------------------------------------------------------------------------

        /// <summary>Holds 100 km/h and never steers.</summary>
        public static Driver Cruiser() => w => new DriveControls { throttle = w.player.v < 28 ? 1 : 0 };

        /// <summary>A simple good driver: heads for the lane with the most room.</summary>
        public static DriveControls Weaver(DriveWorld world)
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

        public static Driver Randomly(int seed)
        {
            var random = new System.Random(seed);
            var held = new DriveControls();
            return w =>
            {
                if (random.NextDouble() < Dt * 2)
                    held = new DriveControls
                    {
                        steer = random.Next(-1, 2), throttle = random.NextDouble() < 0.7 ? 1 : 0,
                        brake = random.NextDouble() < 0.15 ? 1 : 0,
                    };
                return held;
            };
        }

        /// <summary>
        /// Drives whatever route the checker finds, choosing again five times a second. When it is
        /// caught without a route, the traffic is to blame rather than the driving.
        /// </summary>
        public static Driver Follower()
        {
            var route = new RouteCheck();
            var held = new DriveControls();
            var wait = 0;
            return w =>
            {
                if (wait-- > 0) return held;
                wait = 23; // 0.2 s of steps
                // With room to spare if there is such a route, as a sensible driver would.
                var result = route.FromPlayer(w, 0, comfort: true);
                if (!result.found) result = route.FromPlayer(w, 0);
                if (result.found) held = result.first;
                else
                {
                    // Nothing drivable: slow down and make for room until there is.
                    held = Weaver(w);
                    held.throttle = 0;
                    held.brake = 0.6f;
                }
                return held;
            };
        }

        // ---- Measurement -----------------------------------------------------------------------

        class Spell
        {
            public int missing;
            public float run, longest;

            public void Add(bool none)
            {
                if (none)
                {
                    missing++;
                    run += Sample;
                    longest = Mathf.Max(longest, run);
                }
                else run = 0;
            }
        }

        class Drive
        {
            public int samples, judged, hits, gaveUp;
            public double distance, ahead;
            public readonly Spell player = new Spell(), road = new Spell();
        }

        static Drive Run(int seed, float seconds, Driver driver)
        {
            var drive = new Drive();
            var world = new DriveWorld(DriveWorld.TrafficCount, seed);
            var route = new RouteCheck();
            var since = 100f;
            var every = Mathf.RoundToInt(Sample / Dt);
            var steps = Mathf.RoundToInt(seconds / Dt);
            var hits = 0;
            for (var step = 1; step <= steps; step++)
            {
                world.Step(driver(world));
                since += Dt;
                var bumped = world.hits != hits;
                hits = world.hits;
                foreach (var car in world.traffic) bumped |= car.bumped >= 2.5f;
                if (bumped) since = 0;
                // The first five seconds are the drive getting going.
                if (step % every != 0 || step * Dt < 5) continue;
                drive.samples++;
                drive.ahead += world.traffic.Count(c => c.s - world.player.s > 5 && c.s - world.player.s < 200);
                if (since < Excused)
                {
                    drive.player.run = drive.road.run = 0;
                    continue;
                }
                drive.judged++;
                var mine = route.FromPlayer(world);
                var road = route.Road(world);
                drive.player.Add(!mine.found);
                drive.road.Add(!road.found);
                if (mine.gaveUp || road.gaveUp) drive.gaveUp++;
            }
            drive.hits = world.hits;
            drive.distance = world.player.s;
            return drive;
        }

        /// <summary>A table of many seeded drives, one line for each kind of driver.</summary>
        public static string Measure(int seeds, float seconds, int threads)
        {
            var drivers = new (string name, Func<int, Driver> make)[]
            {
                ("cruising", _ => Cruiser()),
                ("weaving", _ => Weaver),
                ("random", seed => Randomly(seed * 7919)),
                ("following the checker", _ => Follower()),
            };
            var lines = new List<string>
            {
                $"{seeds} drives of {seconds:F0} s for each driver, judged every {Sample} s, " +
                $"leaving out {Excused:F0} s after a bump.",
                "driver | judged | no route from player | longest | road closed | longest | drives with road closed | " +
                "cars within 200 m | bumps/min | km/h | gave up",
            };
            // Every drive is its own job, so that one slow kind of driver does not leave threads idle.
            var all = new Drive[drivers.Length * seeds];
            Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, all.Length).ToArray(), true),
                new ParallelOptions { MaxDegreeOfParallelism = threads },
                job => all[job] = Run(job % seeds + 1, seconds, drivers[job / seeds].make(job % seeds + 1)));
            for (var kind = 0; kind < drivers.Length; kind++)
            {
                var name = drivers[kind].name;
                var drives = all.Skip(kind * seeds).Take(seeds).ToArray();
                double judged = drives.Sum(d => d.judged), samples = drives.Sum(d => d.samples), time = seeds * (double)seconds;
                lines.Add($"{name} | {judged / samples:P0} | {drives.Sum(d => d.player.missing) / judged:P1} | " +
                          $"{drives.Max(d => d.player.longest):F1} s | {drives.Sum(d => d.road.missing) / judged:P1} | " +
                          $"{drives.Max(d => d.road.longest):F1} s | {drives.Count(d => d.road.missing > 0)} of {seeds} | " +
                          $"{drives.Sum(d => d.ahead) / samples:F2} | {drives.Sum(d => d.hits) / (time / 60):F1} | " +
                          $"{drives.Sum(d => d.distance) / time * 3.6:F0} | {drives.Sum(d => d.gaveUp)}");
            }
            return string.Join("\n", lines);
        }
    }
}
