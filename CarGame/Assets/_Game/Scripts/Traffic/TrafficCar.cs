using CarGame.Core;

namespace CarGame.Traffic
{
    public class TrafficCar : CarState
    {
        /// <summary>The lane being driven in or moved to, and the one just left.</summary>
        public int lane, fromLane;
        /// <summary>Added to the lane's usual speed: each driver differs a little.</summary>
        public float habit;
        /// <summary>The speed this driver wants.</summary>
        public float cruise;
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
        /// <summary>A temporary wanted speed in place of the usual one, used to open a closed road.</summary>
        public float pace, paceTime;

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
