using System.Globalization;
using UnityEngine;

namespace CarGame.Core
{
    /// <summary>
    /// Two minutes to score by passing cars closely at speed. A pass counts as the player gets clear
    /// of a car it came up behind. Calls that follow one another build a chain which multiplies their
    /// points; a touch breaks the chain, and so does too long without a call.
    /// </summary>
    public class CloseCalls : Run
    {
        public const float Duration = 120; // seconds
        /// <summary>
        /// The widest gap between the two cars' sides that counts, and that counts as very close,
        /// metres. Two cars each in the middle of neighbouring lanes are 1.74 m apart.
        /// </summary>
        public const float Close = 1, VeryClose = 0.45f;
        public const int ClosePoints = 100, VeryClosePoints = 250;
        /// <summary>The slowest at which a pass counts, m/s.</summary>
        public const float LeastSpeed = 120 / 3.6f;
        /// <summary>Seconds a chain lasts without another call, and the most it multiplies by.</summary>
        public const float ChainTime = 5;
        public const int MostTimes = 5;
        /// <summary>
        /// How far apart along the road two cars are when one is just clear of the other, and how far
        /// ahead a car has to get before a touch near it is forgotten.
        /// </summary>
        const float Clear = 2 * RoadModel.CarHalfLength, Forgotten = Clear + 1;
        const float NewsTime = 0.9f;

        /// <summary>What has happened between the player and one car.</summary>
        struct Pass
        {
            public bool ahead, spoiled;
            public float closest;
        }

        Pass[] passes;
        float lapse, since = NewsTime;
        string news;

        public int Points { get; private set; }
        /// <summary>Calls in the chain now running; none if it has been broken or has lapsed.</summary>
        public int Chain { get; private set; }
        /// <summary>Calls made so far, whether the latest was a very close one, and chains lost; for the sound.</summary>
        public int Calls { get; private set; }
        public bool LastVery { get; private set; }
        public int Breaks { get; private set; }
        /// <summary>What the next call's points would be multiplied by.</summary>
        public int NextTimes => Mathf.Min(Chain + 1, MostTimes);

        protected override bool Over(DriveWorld world, float dt)
        {
            if (passes == null) passes = new Pass[world.traffic.Length];
            since += dt;
            lapse -= dt;
            if (lapse <= 0) Chain = 0;
            if (world.touched && Chain > 0)
            {
                Chain = 0;
                Breaks++;
                Say("CHAIN LOST");
            }

            var player = world.player;
            for (var i = 0; i < passes.Length; i++)
            {
                var car = world.traffic[i];
                var along = (float)(car.s - player.s);
                ref var pass = ref passes[i];
                // A car that has been touched does not count until it has been left well alone.
                if (along > Forgotten) pass.spoiled = false;
                else if (world.touched && along > -Clear) pass.spoiled = true;

                if (along >= Clear)
                {
                    pass.ahead = true;
                    pass.closest = float.MaxValue;
                }
                else if (along > -Clear)
                    pass.closest = Mathf.Min(pass.closest, Mathf.Abs(car.x - player.x) - 2 * RoadModel.CarHalfWidth);
                else if (pass.ahead)
                {
                    pass.ahead = false;
                    if (!pass.spoiled && pass.closest < Close && player.v >= LeastSpeed) Call(pass.closest);
                }
            }

            if (Time < Duration) return false;
            Time = Duration;
            return true;
        }

        void Call(float gap)
        {
            var times = NextTimes;
            var very = gap < VeryClose;
            var points = (very ? VeryClosePoints : ClosePoints) * times;
            Points += points;
            Chain++;
            Calls++;
            LastVery = very;
            lapse = ChainTime;
            Say($"{(very ? "VERY CLOSE" : "CLOSE")}  +{points}");
        }

        void Say(string word)
        {
            news = word;
            since = 0;
        }

        public override string Headline => Format(Points);

        public override string Detail
        {
            get
            {
                var seconds = Mathf.CeilToInt((float)(Duration - Time));
                var clock = $"{seconds / 60}:{seconds % 60:00} left";
                return Chain > 0 ? $"{clock}  ·  next pass ×{NextTimes} for {Mathf.CeilToInt(lapse)} s"
                    : $"{clock}  ·  pass close at {KmH(LeastSpeed)} km/h or more";
            }
        }

        public override string News => since < NewsTime ? news : null;
        public override string Ending => "TIME UP";
        public override float Score => Points;

        /// <summary>Points as written on screen, as 12,400 pts.</summary>
        public static string Format(float points) => points.ToString("N0", CultureInfo.InvariantCulture) + " pts";
    }
}
