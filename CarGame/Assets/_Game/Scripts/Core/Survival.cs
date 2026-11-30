using UnityEngine;

namespace CarGame.Core
{
    /// <summary>
    /// As far as possible before the third hit, on a car or a barrier, while the least speed keeps
    /// rising. A hit is followed by a moment in which nothing counts, and one long touch counts once.
    /// </summary>
    public class Survival : Run
    {
        public const int Hits = 3;
        /// <summary>The least speed at the start and at its highest, and the seconds between them.</summary>
        public const float FirstPace = 110 / 3.6f, TopPace = 180 / 3.6f, Climb = 180;
        /// <summary>Seconds after a hit in which another does not count, and how long cars must have parted.</summary>
        public const float Grace = 2, Parting = 0.5f;
        const float NewsTime = 0.9f;

        /// <summary>Hits the player can still take, the last of which ends the run.</summary>
        public int Left { get; private set; } = Hits;
        float safe, since = NewsTime;

        public override float Pace => Mathf.Lerp(FirstPace, TopPace, (float)(Time / Climb));

        protected override bool Over(DriveWorld world, float dt)
        {
            safe -= dt;
            since += dt;
            if (!world.touched) return false;
            if (safe > 0)
            {
                safe = Mathf.Max(safe, Parting);
                return false;
            }
            safe = Grace;
            since = 0;
            return --Left == 0;
        }

        public override string Headline => Km(Covered);
        public override string Detail => $"{Left} {(Left == 1 ? "hit" : "hits")} left  ·  at least {KmH(Pace)} km/h";
        public override string News => since < NewsTime ? "HIT!" : null;
        public override string Ending => "OUT";
        public override float Score => (float)Covered;
    }
}
