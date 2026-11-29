using System.Collections.Generic;
using CarGame.Core;
using UnityEngine;

namespace CarGame.Traffic
{
    /// <summary>
    /// A car or two travelling together across the road. Traffic is a procession of these, and two
    /// rules keep a way through it: a row always leaves a lane free, and rows stay far enough apart
    /// to move from one row's free lane to the next one's.
    /// </summary>
    public class TrafficRow
    {
        /// <summary>The usual speed of the traffic, m/s.</summary>
        public const float Flow = 25;
        /// <summary>
        /// Least distance from one row to the next when a free lane carries straight on, and the
        /// extra for each lane that has to be crossed between them.
        /// </summary>
        public const float Spacing = 23, PerLane = 4;
        /// <summary>The most by which spacing is varied above the least.</summary>
        public const float Spread = 4;
        /// <summary>How far a row's cars sit ahead of or behind it.</summary>
        public const float Stagger = 1.5f;
        const int AllLanes = (1 << RoadModel.Lanes) - 1;

        public double s;
        public float v;
        /// <summary>The distance this row likes to keep to the row ahead.</summary>
        public float gap;
        public readonly List<TrafficCar> cars = new List<TrafficCar>(MostCars);

        /// <summary>One lane fewer than the road has, so that one is always free.</summary>
        public const int MostCars = RoadModel.Lanes - 1;

        /// <summary>The lanes a car is in, leaving or about to move into, one bit each.</summary>
        public static int Taken(TrafficCar car)
        {
            var taken = 1 << car.lane;
            if (car.signalling > 0) taken |= 1 << car.signalLane;
            if (car.fromLane != car.lane && Mathf.Abs(car.x - RoadModel.LaneX(car.lane)) > 1.5f) taken |= 1 << car.fromLane;
            return taken;
        }

        public int Free()
        {
            var taken = 0;
            foreach (var car in cars) taken |= Taken(car);
            return AllLanes & ~taken;
        }

        /// <summary>The least distance between two rows with these lanes free.</summary>
        public static float Least(int freeAhead, int freeBehind)
        {
            var across = RoadModel.Lanes - 1;
            for (var a = 0; a < RoadModel.Lanes; a++)
            for (var b = 0; b < RoadModel.Lanes; b++)
                if ((freeAhead & 1 << a) != 0 && (freeBehind & 1 << b) != 0) across = Mathf.Min(across, Mathf.Abs(a - b));
            return Spacing + PerLane * across;
        }
    }
}
