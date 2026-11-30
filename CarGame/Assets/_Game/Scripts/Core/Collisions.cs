using CarGame.Traffic;
using UnityEngine;

namespace CarGame.Core
{
    /// <summary>
    /// Peaceful bumping: cars are boxes that push each other apart and trade some speed. Nothing
    /// is damaged and nobody stops. Steps are short enough that no car can pass through another.
    /// </summary>
    public static class Collisions
    {
        const float Width = 2 * RoadModel.CarHalfWidth, Length = 2 * RoadModel.CarHalfLength;
        const float PlayerMass = 1.5f, TrafficMass = 1;

        public static void Resolve(DriveWorld world, float dt)
        {
            // Separating one pair can push a car into another or into a barrier, so go round again.
            for (var pass = 0; pass < 3; pass++)
            {
                var traffic = world.traffic;
                for (var i = 0; i < traffic.Length; i++)
                {
                    for (var j = i + 1; j < traffic.Length; j++) Pair(world, traffic[i], traffic[j]);
                    Pair(world, world.player, traffic[i]);
                }
                Walls(world, pass == 0 ? dt : 0);
            }
        }

        static void Pair(DriveWorld world, CarState a, TrafficCar b)
        {
            var across = b.x - a.x;
            var along = (float)(b.s - a.s);
            var sideways = Width - Mathf.Abs(across);
            var lengthways = Length - Mathf.Abs(along);
            if (sideways <= 0 || lengthways <= 0) return;

            // The direction they came together from: whichever gap was still open a step ago.
            var wasAcross = Mathf.Abs(b.previousX - a.previousX) < Width - 0.001f;
            var wasAlong = Mathf.Abs((float)(b.previousS - a.previousS)) < Length - 0.001f;
            bool side;
            if (!wasAcross && wasAlong) side = true;
            else if (wasAcross && !wasAlong) side = false;
            else side = sideways / Width < lengthways / Length;

            var player = a as Vehicle.PlayerCar;
            if (player != null) world.touched = true;
            var massA = player != null ? PlayerMass : TrafficMass;
            var shareA = TrafficMass / (massA + TrafficMass);
            var other = a as TrafficCar;
            float closing;
            if (side)
            {
                var direction = across >= 0 ? 1f : -1f;
                // A car pinned against a barrier cannot give way, so the other takes the whole push.
                if (a.x * direction <= -RoadModel.Limit + 0.01f) shareA = 0;
                else if (b.x * direction >= RoadModel.Limit - 0.01f) shareA = 1;
                var push = sideways + 0.002f;
                a.x -= direction * push * shareA;
                b.x += direction * push * (1 - shareA);

                var speedA = a.vx + (other?.shove ?? 0);
                closing = (speedA - (b.vx + b.shove)) * direction;
                if (closing <= 0) return;
                // Always part with a little bounce, however gentle the touch.
                var change = Mathf.Max(closing * 1.35f, 1.2f);
                if (other != null) other.shove -= direction * change * shareA;
                else a.vx -= direction * change * shareA;
                b.shove += direction * change * (1 - shareA);
                b.twistSpeed += direction * (along >= 0 ? -1 : 1) * Mathf.Min(closing, 6) * 9;
                if (player != null) player.v = Mathf.Max(0, player.v - Mathf.Min(closing * 0.25f, 2));
            }
            else
            {
                var direction = along >= 0 ? 1f : -1f; // 1: b is in front
                var push = lengthways + 0.002f;
                a.s -= direction * push * shareA;
                b.s += direction * push * (1 - shareA);

                closing = (a.v - b.v) * direction;
                if (closing <= 0) return;
                var impulse = 1.25f * closing / (1 / massA + 1 / TrafficMass);
                a.v = Mathf.Max(0, a.v - direction * impulse / massA);
                b.v = Mathf.Max(0, b.v + direction * impulse / TrafficMass);

                if (player != null && closing > 3)
                {
                    // Knock the other car toward whichever side it was already off to, or toward
                    // the middle of the road, so that the player can get by.
                    var aside = Mathf.Abs(across) > 0.2f ? Mathf.Sign(across)
                        : Mathf.Abs(b.x) > 1 ? -Mathf.Sign(b.x) : world.Range(0, 1) < 0.5f ? -1 : 1;
                    b.shove += aside * Mathf.Min(closing * 0.16f, 3.2f);
                    b.twistSpeed += aside * Mathf.Min(closing, 20) * 3.5f;
                    a.vx -= aside * Mathf.Min(closing * 0.05f, 1);
                }
            }
            if (player == null) return;
            if (closing > 1.5f && b.bumped <= 0) world.Hit(closing);
            if (closing > 0.5f)
            {
                b.bumped = 2.5f;
                // A hard hit puts the driver off a move about to be made; repeated light touches must
                // not, or a car being pushed along could never get out of the way.
                if (closing > 3) b.signalling = 0;
                b.patience = Mathf.Min(b.patience, 0.3f);
            }
        }

        static void Walls(DriveWorld world, float dt)
        {
            var player = world.player;
            if (Mathf.Abs(player.x) >= RoadModel.Limit)
            {
                world.touched = true;
                var side = Mathf.Sign(player.x);
                var into = player.vx * side;
                player.x = side * RoadModel.Limit;
                if (into > 0)
                {
                    player.vx = -side * into * 0.3f;
                    player.v = Mathf.Max(0, player.v - into * 0.3f);
                    if (into > 1.5f) world.Hit(into * 2);
                }
                // Scraping along the concrete costs a little speed.
                player.v *= 1 - 0.1f * dt;
            }
            foreach (var car in world.traffic)
            {
                if (Mathf.Abs(car.x) <= RoadModel.Limit) continue;
                var side = Mathf.Sign(car.x);
                car.x = side * RoadModel.Limit;
                if (car.shove * side > 0) car.shove *= -0.3f;
                if (car.vx * side > 0) car.vx = 0;
            }
        }
    }
}
