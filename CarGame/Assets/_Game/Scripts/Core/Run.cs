using System.Globalization;

namespace CarGame.Core
{
    /// <summary>
    /// One scored drive, from a countdown to an end. The car drives itself through the countdown;
    /// each mode then says when the run is over, what the score is and what to write on screen.
    /// </summary>
    public abstract class Run
    {
        public const float Countdown = 3; // seconds

        /// <summary>Seconds of countdown left; the run starts when none is.</summary>
        public float Waiting { get; private set; } = Countdown;
        /// <summary>Seconds since the countdown.</summary>
        public double Time { get; protected set; }
        /// <summary>Metres driven since the countdown.</summary>
        public double Covered { get; private set; }
        public bool Finished { get; private set; }
        double from;

        /// <summary>Counts one step of the world, after it. True on the step that ends the run.</summary>
        public bool Step(DriveWorld world, float dt)
        {
            if (Finished) return false;
            var player = world.player;
            if (Waiting > 0)
            {
                Waiting -= dt;
                if (Waiting <= 0)
                {
                    from = player.s;
                    player.least = Pace;
                }
                return false;
            }
            Time += dt;
            Covered = player.s - from;
            Finished = Over(world, dt);
            player.least = Pace;
            return Finished;
        }

        protected abstract bool Over(DriveWorld world, float dt);

        /// <summary>The speed the car is held to just now, m/s; zero for none.</summary>
        public virtual float Pace => 0;
        /// <summary>The large figure at the top of the screen, and the line under it.</summary>
        public abstract string Headline { get; }
        public abstract string Detail { get; }
        /// <summary>A word to flash above the car, if anything has just happened.</summary>
        public virtual string News => null;
        /// <summary>The heading of the results.</summary>
        public abstract string Ending { get; }
        public abstract float Score { get; }

        /// <summary>A distance in metres as kilometres, as 1.24 km.</summary>
        public static string Km(double metres) =>
            (metres / 1000).ToString("0.00", CultureInfo.InvariantCulture) + " km";

        protected static int KmH(float speed) => (int)System.Math.Round(speed * 3.6);
    }
}
