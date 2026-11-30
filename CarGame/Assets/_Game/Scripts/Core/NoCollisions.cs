namespace CarGame.Core
{
    /// <summary>
    /// As far as possible without touching anything: the first touch of a car or a barrier ends it.
    /// A least speed well above the traffic's means the player cannot sit behind it in safety.
    /// </summary>
    public class NoCollisions : Run
    {
        public const float LeastSpeed = 130 / 3.6f;

        public override float Pace => LeastSpeed;
        protected override bool Over(DriveWorld world, float dt) => world.touched;
        public override string Headline => Km(Covered);
        public override string Detail => $"touch nothing  ·  at least {KmH(Pace)} km/h";
        public override string Ending => "CRASHED";
        public override float Score => (float)Covered;
    }
}
