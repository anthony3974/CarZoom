using CarGame.Core;
using UnityEngine;

namespace CarGame.Traffic
{
    /// <summary>
    /// How other drivers behave: each keeps its place in its row and a safe distance to whatever is
    /// ahead (the player included), indicates and changes lane when it is safe and leaves a way
    /// through, and gets out of the way after a bump.
    /// </summary>
    public static class TrafficAI
    {
        const float Acceleration = 2.5f, ComfortableBraking = 4, HardestBraking = 9;
        const float Headway = 1.0f, RowHeadway = 0.5f, StandingGap = 4;
        /// <summary>Time held back after which a driver moves over even if that closes the road behind.</summary>
        const float Fed = 1.5f;
        /// <summary>Time with the player on the rear bumper after which a driver gets out of the way.</summary>
        const float Pushed = 0.25f;
        /// <summary>How long before the player arrives that a driver stops changing lane.</summary>
        const float Notice = 4;
        const float Length = 2 * RoadModel.CarHalfLength;
        const float SignalTime = 0.8f;
        const float MaxSideSpeed = 1.8f;
        /// <summary>Two cars closer sideways than this are in each other's way.</summary>
        const float Overlap = 2.1f;

        public static void Step(DriveWorld world, TrafficCar car, float dt)
        {
            car.patience -= dt;
            car.bumped = Mathf.Max(0, car.bumped - dt);

            var leader = Leader(world, car, out var gap, out var onlyBehindUs);
            ChangeLane(world, car, leader, gap, dt);

            var row = car.row;
            float a;
            if (row != null)
            {
                // Close on the car's place in its row, gently.
                var place = (float)(row.s - car.s) + car.offset + Mathf.Sin(car.drift);
                // A car knocked well out of place gets back quickly, so as not to block the way.
                var hurry = Mathf.Abs(place) > 6;
                var catchUp = hurry ? 10 : 5;
                var wanted = Mathf.Max(0, row.v + Mathf.Clamp(place * 0.8f, -catchUp, catchUp));
                // Far ahead of a row that is crawling, it drives on: stopping to wait could pin the
                // player, or whoever else is in between, for good.
                if (place < -DriveWorld.Strayed) wanted = Mathf.Max(wanted, TrafficRow.Flow - 10);
                a = Mathf.Clamp((wanted - car.v) * (hurry ? 4 : 2), hurry ? -HardestBraking : -6, hurry ? 5 : Acceleration);
                car.drift += dt * 0.4f;
            }
            else
                a = Acceleration * (car.v <= car.cruise
                    ? 1 - Mathf.Pow(car.v / car.cruise, 4) : -Mathf.Min((car.v / car.cruise - 1) * 2, 1.5f));
            var holding = false;
            if (leader != null)
            {
                // A car being pulled out from behind may creep closer than one that is queueing.
                // Rows run closer together than a car on its own would follow.
                var standing = onlyBehindUs ? 0.8f : StandingGap;
                var headway = onlyBehindUs ? 0.3f : row != null ? RowHeadway : Headway;
                var desired = standing + Mathf.Max(0, car.v * headway +
                    car.v * (car.v - leader.v) / (2 * Mathf.Sqrt(Acceleration * ComfortableBraking)));
                var ratio = desired / Mathf.Max(gap, 0.4f);
                var limit = row != null ? Acceleration * (1 - ratio * ratio) : a - Acceleration * ratio * ratio;
                // Stuck behind the player, or behind a car that is stuck.
                holding = row != null && limit < a + 0.5f && car.v < TrafficRow.Flow - 6 &&
                          (leader == world.player || (leader is TrafficCar stuck && stuck.held > 0));
                a = Mathf.Min(a, limit);
            }
            a = Mathf.Clamp(a, -HardestBraking, row != null ? 5 : Acceleration);
            car.held = holding ? car.held + dt : 0;
            var player = world.player;
            var onBumper = car.s - player.s > 0 && car.s - player.s < Length + 1.5f &&
                           Mathf.Abs(player.x - car.x) < Overlap && player.v > car.v - 1;
            car.pushed = onBumper ? car.pushed + dt : 0;
            // Never brake against the player pushing from behind: get going, if nothing is ahead.
            if (onBumper && gap > StandingGap) a = Mathf.Max(a, 1);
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
                var forced = car.bumped > 0 || car.pushed > Pushed || car.held > 0;
                if (Safe(world, car, car.signalLane) && Allowed(world, car, car.signalLane) &&
                    (forced || !Approached(world, car)))
                {
                    car.fromLane = car.lane;
                    car.lane = car.signalLane;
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
                car.patience = 2;
                return;
            }
            // A driver being pushed along does not sit out the usual wait.
            var pressed = car.pushed > Pushed;
            if (pressed) car.patience = Mathf.Min(car.patience, 0.3f);
            if (car.patience > 0 || Mathf.Abs(car.x - x) > 0.5f) return;

            var wanted = car.row?.v ?? car.cruise;
            var blocked = car.held > 0.3f || (leader != null && leader.v < wanted - 2 && gap < Mathf.Max(45, car.v * 2.5f));
            // A car alone in its row has room to wander; this is most of the movement in the traffic.
            var restless = world.Range(0, 1) < dt / (car.row != null && car.row.cars.Count == 1 ? 9 : 35);
            var away = car.bumped > 0 || car.pushed > Pushed;
            if (!blocked && !restless && !away) return;
            if (!away && car.held <= 0 && Approached(world, car)) return;

            var chosen = -1;
            var room = away ? 0 : blocked ? gap + 8 : 40;
            var first = world.Range(0, 1) < 0.5f ? -1 : 1;
            foreach (var step in new[] { first, -first })
            {
                var lane = car.lane + step;
                if (lane < 0 || lane >= RoadModel.Lanes || !Safe(world, car, lane) || !Allowed(world, car, lane)) continue;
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
            car.signalling = away || car.v < 3 ? 0.35f : SignalTime;
        }

        /// <summary>
        /// Whether the player is coming up fast and close. Moving across then could shut a way
        /// through that they are already committed to, so a driver waits.
        /// </summary>
        static bool Approached(DriveWorld world, TrafficCar car)
        {
            var ahead = (float)(car.s - world.player.s);
            var closing = world.player.v - car.v;
            return closing > 2 && ahead > -Length && ahead < closing * Notice + 15;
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

        /// <summary>
        /// Whether a move keeps a way through: the car's row must still have a lane free, one that
        /// can be reached from the free lanes of the rows around it. A driver who has been held up
        /// by the player for a while, or is being pushed along, moves over as long as there is room
        /// in the lane.
        /// </summary>
        static bool Allowed(DriveWorld world, TrafficCar car, int lane)
        {
            var row = car.row;
            // A car that has lost its row has no place in it to protect.
            if (row == null || System.Math.Abs(car.s - row.s) > DriveWorld.Strayed) return true;
            var others = 0;
            foreach (var other in row.cars)
                if (other != car) others |= TrafficRow.Taken(other);
            if (car.held > Fed || car.pushed > Pushed) return (others & 1 << lane) == 0;
            var free = ((1 << RoadModel.Lanes) - 1) & ~(others | 1 << car.lane | 1 << lane);
            if (free == 0) return false;
            var at = world.rows.IndexOf(row);
            if (at > 0 && world.rows[at - 1].s - row.s < TrafficRow.Least(world.rows[at - 1].Free(), free) - 1) return false;
            return at >= world.rows.Count - 1 ||
                   row.s - world.rows[at + 1].s >= TrafficRow.Least(free, world.rows[at + 1].Free()) - 1;
        }
    }
}
