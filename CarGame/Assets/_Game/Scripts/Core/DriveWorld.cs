using System.Collections.Generic;
using CarGame.Traffic;
using CarGame.Vehicle;
using UnityEngine;

namespace CarGame.Core
{
    /// <summary>
    /// The whole drive as numbers: the player, a fixed pool of traffic around them, and the steps
    /// that move everything. Scores and endings belong to the modes: see <see cref="Run"/>.
    /// </summary>
    public class DriveWorld
    {
        public const float StepTime = 1f / 120;
        /// <summary>Cars sharing the road with the player, the same on every device.</summary>
        public const int TrafficCount = 20;
        /// <summary>Rows further than this behind or ahead of the player move to the other end, metres.</summary>
        public const float Behind = 50, Ahead = 330;
        /// <summary>The nearest a row from behind may appear ahead, and how far past the end one goes before leaving.</summary>
        const float Appear = Ahead - 70, Slack = 15;
        /// <summary>A car this far from its row has lost it.</summary>
        public const float Strayed = 10;
        /// <summary>How long a row waits for a car that is stuck.</summary>
        const float Patience = 1;
        /// <summary>The share of cars that travel in pairs. The rest have a row to themselves.</summary>
        const float Paired = 0.8f;

        public readonly PlayerCar player = new PlayerCar();
        public readonly TrafficCar[] traffic;
        /// <summary>The traffic's rows, the furthest ahead first.</summary>
        public readonly List<TrafficRow> rows = new List<TrafficRow>();
        readonly System.Random random;
        double time;

        /// <summary>Bumps so far, and the hardest one since it was last read, m/s.</summary>
        public int hits;
        /// <summary>The speed of the latest bump, m/s.</summary>
        public float lastHit;
        float impact;
        /// <summary>The player touched a car or a barrier in the last step, however lightly.</summary>
        public bool touched;

        public DriveWorld(int cars, int seed)
        {
            random = new System.Random(seed);
            player.x = player.previousX = 0;
            player.v = 22;
            traffic = new TrafficCar[cars];
            for (var i = 0; i < cars; i++) traffic[i] = new TrafficCar { patience = Range(0, 4), drift = Range(0, 6.28f) };

            // Pairs and singles, mixed up.
            var pairs = Mathf.RoundToInt(cars * Paired / 2);
            var singles = cars - pairs * 2;
            var next = 0;
            while (next < cars)
            {
                var pair = random.Next(pairs + singles) < pairs;
                if (pair) pairs--;
                else singles--;
                var row = new TrafficRow();
                for (var i = pair ? 2 : 1; i > 0; i--) row.cars.Add(traffic[next++]);
                rows.Add(row);
            }
            // Laid out from the back, leaving the player's lane clear around the start.
            var along = -Behind;
            var free = 0;
            for (var i = rows.Count - 1; i >= 0; i--)
            {
                var row = rows[i];
                var clear = along > -(Behind + 40) && along < 12;
                var lanes = Lanes(row.cars.Count, free, clear || (along > -30 && along < 45) ? 1 : -1);
                var behind = free;
                free = Open(lanes);
                var gap = TrafficRow.Least(free, behind) + Range(0, TrafficRow.Spread);
                if (i < rows.Count - 1)
                {
                    rows[i + 1].gap = gap;
                    along += gap;
                }
                // Not on top of the player.
                if (Mathf.Abs(along) < 14) along = 14;
                Place(row, lanes, player.s + along, TrafficRow.Flow);
            }
        }

        public float Range(float from, float to) => Mathf.Lerp(from, to, (float)random.NextDouble());

        public void Hit(float speed)
        {
            hits++;
            lastHit = speed;
            impact = Mathf.Max(impact, speed);
        }

        public float TakeImpact()
        {
            var result = impact;
            impact = 0;
            return result;
        }

        public void Step(DriveControls controls, float dt = StepTime)
        {
            touched = false;
            player.previousS = player.s;
            player.previousX = player.x;
            foreach (var car in traffic)
            {
                car.previousS = car.s;
                car.previousX = car.x;
            }
            player.Step(controls, dt);
            Regroup();
            MoveRows(dt);
            foreach (var car in traffic) TrafficAI.Step(this, car, dt);
            Collisions.Resolve(this, dt);
            Recycle();
        }

        /// <summary>Takes a car out of its row, to drive on its own at a speed.</summary>
        public void Release(TrafficCar car, float speed)
        {
            rows.Remove(car.row);
            if (car.row != null)
                foreach (var other in car.row.cars)
                    other.row = null;
            car.cruise = speed;
        }

        /// <summary>
        /// A car that has been carried far from its row, by a bump or by being pushed along, joins a
        /// nearer one that has a place for it.
        /// </summary>
        void Regroup()
        {
            foreach (var car in traffic)
            {
                var row = car.row;
                if (row == null) continue;
                var away = System.Math.Abs(car.s - row.s);
                if (away < Strayed) continue;
                TrafficRow nearest = null;
                var distance = away - 5;
                foreach (var other in rows)
                {
                    var from = System.Math.Abs(car.s - other.s);
                    if (other == row || from >= distance || other.cars.Count >= TrafficRow.MostCars) continue;
                    var taken = 0;
                    foreach (var member in other.cars) taken |= TrafficRow.Taken(member);
                    if ((taken & TrafficRow.Taken(car)) != 0) continue;
                    nearest = other;
                    distance = from;
                }
                if (nearest == null) continue;
                row.cars.Remove(car);
                nearest.cars.Add(car);
                car.row = nearest;
                if (row.cars.Count > 0) continue;
                // The row behind keeps its place, now following the one further on.
                var at = rows.IndexOf(row);
                if (at + 1 < rows.Count) rows[at + 1].gap += row.gap;
                rows.RemoveAt(at);
            }
        }

        /// <summary>
        /// The front row sets the pace and each other row holds its distance to the one ahead. A
        /// row waits a moment for any of its cars that has been held back, so as to stay together.
        /// </summary>
        void MoveRows(float dt)
        {
            time += dt;
            TrafficRow ahead = null;
            foreach (var row in rows)
            {
                var wanted = ahead == null
                    ? TrafficRow.Flow + 1.5f * Mathf.Sin((float)time * 0.2f)
                    : ahead.v + Mathf.Clamp((float)(ahead.s - row.s - row.gap) * 0.35f, -4, 4);
                wanted = Mathf.Max(0, wanted);
                row.v = Mathf.MoveTowards(row.v, wanted, (wanted < row.v ? 8 : 2.5f) * dt);
                row.s += row.v * dt;
                if (ahead != null)
                {
                    var closest = ahead.s - (row.gap - 3);
                    if (row.s > closest)
                    {
                        row.s = System.Math.Max(row.s - 6 * dt, closest);
                        row.v = Mathf.Min(row.v, ahead.v);
                    }
                }
                foreach (var car in row.cars)
                {
                    // Not for long, though: traffic must not come to a stand behind a stopped player.
                    if (car.held > Patience) continue;
                    var limit = car.s - car.offset + 2.5;
                    if (row.s <= limit) continue;
                    row.s = limit;
                    row.v = Mathf.Min(row.v, car.v);
                }
                ahead = row;
            }
        }

        /// <summary>
        /// A row that has left the stretch of road around the player returns at the other end, if
        /// there is a place for it there within the stretch. Otherwise it waits where it is.
        /// </summary>
        void Recycle()
        {
            if (rows.Count < 2) return;
            var last = rows[rows.Count - 1];
            var first = rows[0];
            if (Beyond(last, -Behind - Slack))
            {
                // Left behind: come back ahead of the front row.
                var lanes = Lanes(last.cars.Count, first.Free(), -1);
                var gap = TrafficRow.Least(Open(lanes), first.Free()) + Range(0, TrafficRow.Spread);
                var at = System.Math.Max(first.s + gap, player.s + Appear);
                if (at - player.s <= Ahead)
                {
                    first.gap = gap;
                    rows.RemoveAt(rows.Count - 1);
                    rows.Insert(0, last);
                    Place(last, lanes, at, first.v);
                    return;
                }
            }
            if (first.s - player.s <= Ahead) return;
            // Run off ahead: come back behind the player, to catch the others up, and not in the
            // player's lane, since they may be standing still.
            var lanesBehind = Lanes(first.cars.Count, last.Free(), RoadModel.NearestLane(player.x));
            var room = TrafficRow.Least(last.Free(), Open(lanesBehind)) + Range(0, TrafficRow.Spread);
            var back = System.Math.Min(last.s - room, player.s - Behind);
            if (back - player.s < -Behind - Slack) return;
            first.gap = room;
            rows.RemoveAt(0);
            rows.Add(first);
            Place(first, lanesBehind, back, last.v);
        }

        bool Beyond(TrafficRow row, float along)
        {
            foreach (var car in row.cars)
                if (car.s - player.s >= along) return false;
            return true;
        }

        /// <summary>
        /// Lanes for a row's cars. The free lane usually differs from the neighbouring row's, so
        /// that getting through takes steering. <paramref name="avoid"/> is a lane to keep clear.
        /// </summary>
        int[] Lanes(int size, int neighbourFree, int avoid)
        {
            var lanes = new int[size];
            for (var attempt = 0; ; attempt++)
            {
                var first = random.Next(RoadModel.Lanes);
                var second = (first + 1 + random.Next(RoadModel.Lanes - 1)) % RoadModel.Lanes;
                lanes[0] = first;
                if (size > 1) lanes[1] = second;
                if (System.Array.IndexOf(lanes, avoid) >= 0) continue;
                if (size > 1 && Open(lanes) == neighbourFree && attempt < 8 && Range(0, 1) < 0.75f) continue;
                return lanes;
            }
        }

        static int Open(int[] lanes)
        {
            var open = (1 << RoadModel.Lanes) - 1;
            foreach (var lane in lanes) open &= ~(1 << lane);
            return open;
        }

        void Place(TrafficRow row, int[] lanes, double s, float speed)
        {
            row.s = s;
            row.v = speed;
            for (var i = 0; i < row.cars.Count; i++)
            {
                var car = row.cars[i];
                car.row = row;
                car.offset = Range(-TrafficRow.Stagger, TrafficRow.Stagger) * 0.5f;
                car.lane = car.fromLane = car.signalLane = lanes[i];
                car.s = car.previousS = s + car.offset + Mathf.Sin(car.drift);
                car.x = car.previousX = RoadModel.LaneX(lanes[i]);
                car.v = speed;
                car.vx = car.shove = car.twist = car.twistSpeed = car.signalling = car.bumped = car.held = car.pushed = 0;
                car.patience = Range(0.5f, 3);
            }
        }
    }
}
