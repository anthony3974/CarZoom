using System.Globalization;

namespace CarGame.Core
{
    /// <summary>
    /// A set distance as fast as the player can cover it. The only penalty for a bump is the speed
    /// it costs.
    /// </summary>
    public class TimeAttack : Run
    {
        public const float Distance = 3000; // metres

        /// <summary>Metres still to drive.</summary>
        public double ToGo => System.Math.Max(0, Distance - Covered);

        protected override bool Over(DriveWorld world, float dt)
        {
            if (Covered < Distance) return false;
            // Take back the part of the step driven past the line.
            var moved = world.player.s - world.player.previousS;
            if (moved > 0) Time -= dt * System.Math.Min((Covered - Distance) / moved, 1);
            return true;
        }

        public override string Headline => Format(Time);
        public override string Detail => Km(ToGo) + " to go";
        public override string Ending => "FINISHED";
        public override float Score => (float)Time;

        /// <summary>Minutes, seconds and hundredths, as 1:02.45.</summary>
        public static string Format(double seconds)
        {
            var hundredths = (long)(seconds * 100);
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}.{2:00}",
                hundredths / 6000, hundredths / 100 % 60, hundredths % 100);
        }

        public static string Format(float seconds) => Format((double)seconds);
    }
}
