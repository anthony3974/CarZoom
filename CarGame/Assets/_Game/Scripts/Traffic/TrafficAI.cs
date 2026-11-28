using CarGame.Core;
using UnityEngine;

namespace CarGame.Traffic
{
    /// <summary>
    /// How other drivers behave: each keeps a safe distance to whatever is ahead (the player
    /// included), indicates and changes lane when it is safe, gets out of the way after a bump, and
    /// the three of a kind abreast that would close the road drift apart.
    /// </summary>
    public static class TrafficAI
    {
        const float Acceleration = 2.5f, ComfortableBraking = 4, HardestBraking = 9;
        const float Headway = 1.0f, StandingGap = 4;
        const float Length = 2 * RoadModel.CarHalfLength;
        const float SignalTime = 0.8f;
        const float MaxSideSpeed = 1.8f;
        /// <summary>Two cars closer sideways than this are in each other's way.</summary>
        const float Overlap = 2.1f;

        /// <summary>The usual speed of a lane, m/s: fastest on the left.</summary>
        public static float LaneSpeed(int lane) => lane == 0 ? 30 : lane == 1 ? 25 : 20.5f;

        public static void Step(DriveWorld world, TrafficCar car, float dt)
        {
            car.patience -= dt;
            car.bumped = Mathf.Max(0, car.bumped - dt);
            car.paceTime = Mathf.Max(0, car.paceTime - dt);

            var leader = Leader(world, car, out var gap, out var onlyBehindUs);
            ChangeLane(world, car, leader, gap, dt);

            var wanted = car.paceTime > 0 ? car.pace : car.cruise;
            var free = car.v <= wanted ? 1 - Mathf.Pow(car.v / wanted, 4) : -Mathf.Min((car.v / wanted - 1) * 2, 1.5f);
            var push = free;
            if (leader != null)
            {
                // A car being pulled out from behind may creep closer than one that is queueing.
                var standing = onlyBehindUs ? 0.8f : StandingGap;
                var desired = standing + Mathf.Max(0, car.v * (onlyBehindUs ? 0.3f : Headway) +
                    car.v * (car.v - leader.v) / (2 * Mathf.Sqrt(Acceleration * ComfortableBraking)));
                var ratio = desired / Mathf.Max(gap, 0.4f);
                push -= ratio * ratio;
            }
            var a = Mathf.Clamp(Acceleration * push, -HardestBraking, Acceleration);
            car.v = Mathf.Max(0, car.v + a * dt);

            // Steer toward the middle of the lane. A standing car cannot move sideways.
            var most = Mathf.Min(MaxSideSpeed, 0.35f * car.v);
            var target = Mathf.Clamp((RoadModel.LaneX(car.lane) - car.x) * 1.6f, -most, most);
            car.vx = Mathf.MoveTowards(car.vx, target, 4 * dt);
            car.shove *= Mathf.Exp(-dt / 0.45f);
            car.s += car.v * dt;
            car.x += (car.vx + car.shove) * dt;

            car.twistSpeed += (-55 * car.twist - 7 * car.twistSpeed) * dt;
            car.twist += car.twistSpeed * dt;
        }

        /// <summary>The nearest car ahead that is in the way, and the clear distance to it.</summary>
        static CarState Leader(DriveWorld world, TrafficCar car, out float gap, out bool onlyBehindUs)
        {
            CarState best = null;
            var distance = float.MaxValue;
            onlyBehindUs = false;
            var targetX = RoadModel.LaneX(car.lane);
            var moving = Mathf.Abs(car.x - targetX) > 0.4f;
            for (var i = -1; i < world.traffic.Length; i++)
            {
                CarState other = i < 0 ? world.player : (CarState)world.traffic[i];
                if (other == car) continue;
                var ahead = (float)(other.s - car.s);
                if (ahead <= 0 || ahead >= distance) continue;
                var here = Mathf.Abs(other.x - car.x) < Overlap;
                var there = Mathf.Abs(other.x - targetX) < Overlap ||
                            (other is TrafficCar t && t.lane == car.lane);
                if (!here && !there) continue;
                best = other;
                distance = ahead;
                onlyBehindUs = moving && !there;
            }
            gap = best == null ? float.MaxValue : distance - Length;
            return best;
        }

        static void ChangeLane(DriveWorld world, TrafficCar car, CarState leader, float gap, float dt)
        {
            if (car.signalling > 0)
            {
                car.signalling -= dt;
                if (car.signalling > 0) return;
                car.signalling = 0;
                if (Safe(world, car, car.signalLane) && !Closes(world, car, car.signalLane))
                {
                    car.fromLane = car.lane;
                    car.lane = car.signalLane;
                    car.cruise = LaneSpeed(car.lane) + car.habit;
                    car.patience = world.Range(3, 7);
                }
                else car.patience = 0.6f;
                return;
            }

            var x = RoadModel.LaneX(car.lane);
            if (car.fromLane != car.lane && Mathf.Abs(car.x - x) > RoadModel.LaneWidth / 2 && Alongside(world, car, car.lane))
            {
                // Someone has appeared in the gap before we were half way: go back.
                (car.lane, car.fromLane) = (car.fromLane, car.lane);
                car.cruise = LaneSpeed(car.lane) + car.habit;
                car.patience = 2;
                return;
            }
            if (car.patience > 0 || Mathf.Abs(car.x - x) > 0.5f) return;

            var blocked = leader != null && leader.v < car.cruise - 2 && gap < Mathf.Max(45, car.v * 2.5f);
            var restless = world.Range(0, 1) < dt / 35;
            if (!blocked && !restless && car.bumped <= 0) return;

            var chosen = -1;
            var room = car.bumped > 0 ? 0 : blocked ? gap + 8 : 40;
            var first = world.Range(0, 1) < 0.5f ? -1 : 1;
            foreach (var step in new[] { first, -first })
            {
                var lane = car.lane + step;
                if (lane < 0 || lane >= RoadModel.Lanes || !Safe(world, car, lane) || Closes(world, car, lane)) continue;
                var space = SpaceAhead(world, car, lane);
                if (space <= room) continue;
                chosen = lane;
                room = space;
            }
            if (chosen < 0)
            {
                car.patience = 0.4f;
                return;
            }
            car.signalLane = chosen;
            car.signalling = car.bumped > 0 || car.v < 3 ? 0.35f : SignalTime;
        }

        static bool Occupies(CarState other, int lane)
        {
            var x = RoadModel.LaneX(lane);
            if (other is TrafficCar t)
                return Mathf.Abs(t.x - x) < Overlap || t.lane == lane || (t.signalling > 0 && t.signalLane == lane);
            // The player is given more room, and credit for where they are heading.
            return Mathf.Abs(other.x - x) < Overlap + 0.4f || Mathf.Abs(other.x + other.vx * 0.5f - x) < Overlap + 0.4f;
        }

        static bool Safe(DriveWorld world, TrafficCar car, int lane)
        {
            for (var i = -1; i < world.traffic.Length; i++)
            {
                CarState other = i < 0 ? world.player : (CarState)world.traffic[i];
                if (other == car || !Occupies(other, lane)) continue;
                var ahead = (float)(other.s - car.s);
                var clear = Mathf.Abs(ahead) - Length;
                var needed = ahead >= 0
                    ? 3 + Mathf.Max(0, car.v - other.v) * 1.6f
                    : 5 + Mathf.Max(0, other.v - car.v) * (i < 0 ? 2.2f : 1.6f);
                if (clear < needed) return false;
            }
            return true;
        }

        static bool Alongside(DriveWorld world, TrafficCar car, int lane)
        {
            var x = RoadModel.LaneX(lane);
            for (var i = -1; i < world.traffic.Length; i++)
            {
                CarState other = i < 0 ? world.player : (CarState)world.traffic[i];
                if (other == car || Mathf.Abs(other.x - x) >= Overlap) continue;
                if (Mathf.Abs((float)(other.s - car.s)) < Length + 1.2f) return true;
            }
            return false;
        }

        static float SpaceAhead(DriveWorld world, TrafficCar car, int lane)
        {
            var space = 200f;
            for (var i = -1; i < world.traffic.Length; i++)
            {
                CarState other = i < 0 ? world.player : (CarState)world.traffic[i];
                if (other == car || !Occupies(other, lane)) continue;
                var ahead = (float)(other.s - car.s);
                if (ahead > 0) space = Mathf.Min(space, ahead - Length);
            }
            return space;
        }

        /// <summary>Cars this close along the road, one in each lane, leave no way through.</summary>
        const float Abreast = 11;

        /// <summary>Whether moving to a lane would put this car level with one in each other lane.</summary>
        static bool Closes(DriveWorld world, TrafficCar car, int lane)
        {
            var taken = 1 << lane;
            foreach (var other in world.traffic)
                if (other != car && Mathf.Abs((float)(other.s - car.s)) <= Abreast) taken |= 1 << other.lane;
            return taken == (1 << RoadModel.Lanes) - 1;
        }

        /// <summary>
        /// When every lane is taken within a car length or so, the road is closed to a driver coming
        /// up behind. The front car of the group speeds up and the others fall back from it.
        /// </summary>
        public static void OpenWalls(DriveWorld world)
        {
            var traffic = world.traffic;
            foreach (var middle in traffic)
            {
                if (RoadModel.NearestLane(middle.x) != 1) continue;
                TrafficCar left = null, right = null;
                foreach (var other in traffic)
                {
                    if (Mathf.Abs((float)(other.s - middle.s)) > Abreast) continue;
                    var lane = RoadModel.NearestLane(other.x);
                    if (lane == 0) left = other;
                    else if (lane == 2) right = other;
                }
                if (left == null || right == null) continue;
                var front = middle;
                if (left.s > front.s) front = left;
                if (right.s > front.s) front = right;
                var rear = middle;
                if (left.s < rear.s) rear = left;
                if (right.s < rear.s) rear = right;
                // Set against the group's own speed: the lanes' usual speeds differ too much to go by.
                var fastest = Mathf.Max(left.v, middle.v, right.v);
                var slowest = Mathf.Min(left.v, middle.v, right.v);
                front.pace = fastest + 6;
                rear.pace = Mathf.Max(8, slowest - 6);
                front.paceTime = rear.paceTime = 2.5f;
            }
        }
    }
}
