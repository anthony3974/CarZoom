using System.Globalization;
using UnityEngine;

namespace CarGame.Core
{
    /// <summary>
    /// One run against the clock: a short countdown while the car drives itself, then a set distance
    /// as fast as the player can cover it. The only penalty for a bump is the speed it costs. Also
    /// keeps the best time.
    /// </summary>
    public class TimeAttack
    {
        public const float Distance = 3000; // metres
        public const float Countdown = 3;   // seconds
        public const string BestKey = "timeattack.best.3000";

        /// <summary>Seconds of countdown left; the clock starts when none is.</summary>
        public float Waiting { get; private set; } = Countdown;
        /// <summary>Seconds on the clock.</summary>
        public double Time { get; private set; }
        /// <summary>Metres still to drive.</summary>
        public double ToGo { get; private set; } = Distance;
        public bool Finished { get; private set; }
        double finish;

        /// <summary>Counts one step of the world, after it. True on the step that crosses the line.</summary>
        public bool Step(CarState player, float dt)
        {
            if (Finished) return false;
            if (Waiting > 0)
            {
                Waiting -= dt;
                if (Waiting <= 0) finish = player.s + Distance;
                return false;
            }
            Time += dt;
            ToGo = finish - player.s;
            if (ToGo > 0) return false;
            // Take back the part of the step driven past the line.
            var moved = player.s - player.previousS;
            if (moved > 0) Time += dt * System.Math.Max(ToGo / moved, -1);
            ToGo = 0;
            Finished = true;
            return true;
        }

        /// <summary>The best time in seconds, or zero before the first finish.</summary>
        public static float Best => PlayerPrefs.GetFloat(BestKey, 0);

        /// <summary>Keeps a time if it is the best yet, and says whether it was.</summary>
        public static bool Record(float time)
        {
            if (Best > 0 && time >= Best) return false;
            PlayerPrefs.SetFloat(BestKey, time);
            PlayerPrefs.Save();
            return true;
        }

        /// <summary>Minutes, seconds and hundredths, as 1:02.45.</summary>
        public static string Format(double seconds)
        {
            var hundredths = (long)(seconds * 100);
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}.{2:00}",
                hundredths / 6000, hundredths / 100 % 60, hundredths % 100);
        }
    }
}
