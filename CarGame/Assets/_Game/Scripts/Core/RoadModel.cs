namespace CarGame.Core
{
    /// <summary>
    /// The road as the driving logic sees it: distance along it (s) and distance from the centre
    /// line (x). Three lanes between two concrete barriers.
    /// </summary>
    public static class RoadModel
    {
        public const int Lanes = 3;
        public const float LaneWidth = 3.6f;
        /// <summary>Distance from the centre line to the face of each barrier.</summary>
        public const float Wall = 7.2f;
        public const float CarHalfWidth = 0.93f;
        public const float CarHalfLength = 2.29f;
        /// <summary>Furthest a car's centre can be from the centre line.</summary>
        public const float Limit = Wall - CarHalfWidth;

        /// <summary>Lane 0 is the left (fast) lane.</summary>
        public static float LaneX(int lane) => (lane - 1) * LaneWidth;

        public static int NearestLane(float x)
        {
            var lane = (int)System.Math.Round(x / LaneWidth) + 1;
            return lane < 0 ? 0 : lane >= Lanes ? Lanes - 1 : lane;
        }
    }

    /// <summary>One car's motion. Plain data, so the logic runs without a scene.</summary>
    public class CarState
    {
        public double s, previousS;
        public float x, previousX;
        /// <summary>Forward and sideways speed, m/s.</summary>
        public float v, vx;
    }
}
