using CarGame.Traffic;
using CarGame.Vehicle;
using UnityEngine;

namespace CarGame.Core
{
    /// <summary>
    /// The whole drive as numbers: the player, a fixed pool of traffic around them, and the steps
    /// that move everything. There is no score, no damage and no end.
    /// </summary>
    public class DriveWorld
    {
        public const float StepTime = 1f / 120;
        /// <summary>Cars sharing the road with the player, the same on every device.</summary>
        public const int TrafficCount = 20;
        /// <summary>Traffic is kept within this distance behind and ahead of the player, metres.</summary>
        public const float Behind = 140, Ahead = 360;
        /// <summary>Room left between a newly placed car and others in its lane.</summary>
        const float Spacing = 28;

        public readonly PlayerCar player = new PlayerCar();
        public readonly TrafficCar[] traffic;
        readonly System.Random random;
        float sinceWalls;

        /// <summary>Bumps so far, and the hardest one since it was last read, m/s.</summary>
        public int hits;
        float impact;

        public DriveWorld(int cars, int seed)
        {
            random = new System.Random(seed);
            player.x = player.previousX = 0;
            player.v = 22;
            traffic = new TrafficCar[cars];
            // Spread over the lanes in turn, each lane evenly with some jitter, leaving the start clear.
            var perLane = Mathf.CeilToInt(cars / (float)RoadModel.Lanes);
            var slot = (Behind + Ahead) / perLane;
            for (var i = 0; i < cars; i++)
            {
                var lane = i % RoadModel.Lanes;
                var along = -Behind + (i / RoadModel.Lanes + lane / (float)RoadModel.Lanes + Range(0, 0.25f)) * slot;
                if (Mathf.Abs(along) < 16) along = along < 0 ? -22 : 22;
                if (lane == 1 && along > -40 && along < 45) along = along < 0 ? -48 : 52;
                var car = traffic[i] = new TrafficCar { habit = Range(-2, 2), patience = Range(0, 4) };
                Place(car, lane, along);
            }
        }

        public float Range(float from, float to) => Mathf.Lerp(from, to, (float)random.NextDouble());

        public void Hit(float speed)
        {
            hits++;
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
            player.previousS = player.s;
            player.previousX = player.x;
            foreach (var car in traffic)
            {
                car.previousS = car.s;
                car.previousX = car.x;
            }
            player.Step(controls, dt);
            foreach (var car in traffic) TrafficAI.Step(this, car, dt);
            Collisions.Resolve(this, dt);
            foreach (var car in traffic) Recycle(car);
            sinceWalls += dt;
            if (sinceWalls >= 0.25f)
            {
                sinceWalls = 0;
                TrafficAI.OpenWalls(this);
            }
        }

        /// <summary>A car that has left the stretch of road around the player returns at the other end.</summary>
        void Recycle(TrafficCar car)
        {
            var along = (float)(car.s - player.s);
            var gone = along < -Behind - 15;
            if (!gone && along <= Ahead + 20) return;
            var lane = random.Next(RoadModel.Lanes);
            for (var attempt = 0; attempt < RoadModel.Lanes * 3; attempt++)
            {
                // Left behind: come back far ahead. Run off ahead: come back from behind.
                var at = gone ? Ahead - Range(0, 40) : -Behind + Range(0, 20);
                var candidate = (lane + attempt) % RoadModel.Lanes;
                if (!Free(car, candidate, at)) continue;
                Place(car, candidate, at);
                return;
            }
        }

        bool Free(TrafficCar car, int lane, float along)
        {
            var s = player.s + along;
            var speed = TrafficAI.LaneSpeed(lane) + car.habit;
            foreach (var other in traffic)
            {
                if (other == car || (other.lane != lane && Mathf.Abs(other.x - RoadModel.LaneX(lane)) > 2.1f)) continue;
                var gap = (float)(other.s - s);
                var closing = Mathf.Max(0, gap >= 0 ? speed - other.v : other.v - speed);
                if (Mathf.Abs(gap) < Spacing + closing) return false;
            }
            return true;
        }

        void Place(TrafficCar car, int lane, float along)
        {
            car.lane = car.fromLane = car.signalLane = lane;
            car.cruise = TrafficAI.LaneSpeed(lane) + car.habit;
            car.s = car.previousS = player.s + along;
            car.x = car.previousX = RoadModel.LaneX(lane);
            car.vx = car.shove = car.twist = car.twistSpeed = car.signalling = car.bumped = car.paceTime = 0;
            car.patience = Range(0.5f, 3);
            // Arrive no faster than the car in front, if one is near.
            var speed = car.cruise;
            foreach (var other in traffic)
            {
                if (other == null || other == car || other.lane != lane) continue;
                var gap = (float)(other.s - car.s);
                if (gap > 0 && gap < 70) speed = Mathf.Min(speed, other.v);
            }
            car.v = speed;
        }
    }
}
