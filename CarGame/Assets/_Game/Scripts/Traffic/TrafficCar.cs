using CarGame.Core;

namespace CarGame.Traffic
{
    public class TrafficCar : CarState
    {
        /// <summary>The lane being driven in or moved to, and the one just left.</summary>
        public int lane, fromLane;
        /// <summary>The row this car travels with, or none for a car driving on its own.</summary>
        public TrafficRow row;
        /// <summary>Where the car sits relative to its row, and the point in its slow drift about that.</summary>
        public float offset, drift;
        /// <summary>The speed wanted by a car on its own.</summary>
        public float cruise;
        /// <summary>How long something in the way has kept this car behind its row.</summary>
        public float held;
        /// <summary>How long the player has been on this car's rear bumper.</summary>
        public float pushed;
        /// <summary>Sideways speed left over from a bump.</summary>
        public float shove;
        /// <summary>Visual twist after a bump, degrees and degrees per second.</summary>
        public float twist, twistSpeed;
        /// <summary>Time left showing the indicator before moving over, or zero.</summary>
        public float signalling;
        /// <summary>The lane being signalled for.</summary>
        public int signalLane;
        /// <summary>Time before another lane change may be considered.</summary>
        public float patience;
        /// <summary>Set for a short while after being bumped: the driver wants out of the way.</summary>
        public float bumped;

        /// <summary>-1 left, 1 right, 0 no indicator.</summary>
        public int Indicator
        {
            get
            {
                if (signalling > 0) return signalLane > lane ? 1 : -1;
                if (fromLane == lane || System.Math.Abs(x - RoadModel.LaneX(lane)) < 0.35f) return 0;
                return lane > fromLane ? 1 : -1;
            }
        }
    }
}
