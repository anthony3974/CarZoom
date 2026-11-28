using CarGame.Core;
using UnityEngine;

namespace CarGame.Vehicle
{
    public struct DriveControls
    {
        /// <summary>-1 left to 1 right.</summary>
        public float steer;
        public float throttle, brake;
    }

    /// <summary>Arcade handling: no wheels or tyres are simulated. Also a pretend six-speed gearbox.</summary>
    public class PlayerCar : CarState
    {
        public const float TopSpeed = 70;          // 252 km/h
        const float Acceleration = 7.2f, Braking = 11;
        const float MaxSideSpeed = 7.5f, SideResponse = 0.11f;

        // Speeds in m/s at which each gear is left for the next one up.
        static readonly float[] Shift = { 0, 14, 24, 34, 44.5f, 56, TopSpeed };

        public int gear = 1;
        /// <summary>Engine speed as a share of the rev counter.</summary>
        public float revs = 0.15f;
        /// <summary>The smoothed steering position, for the steering wheel.</summary>
        public float wheel;

        public void Step(DriveControls controls, float dt)
        {
            var steer = Mathf.Clamp(controls.steer, -1, 1);
            var throttle = Mathf.Clamp01(controls.throttle);
            var brake = Mathf.Clamp01(controls.brake);
            if (brake > 0) throttle = 0;

            var pull = Acceleration * (1 - Mathf.Pow(Mathf.Clamp01(v / TopSpeed), 1.5f));
            var drag = (1 - throttle) * (0.35f + 0.00025f * v * v);
            v = Mathf.Clamp(v + (throttle * pull - brake * Braking - drag) * dt, 0, TopSpeed);

            // No sliding sideways when standing still; a little calmer near top speed.
            var reach = Mathf.Min(v * 0.30f, MaxSideSpeed) * Mathf.Lerp(1, 0.85f, Mathf.InverseLerp(45, TopSpeed, v));
            vx += (steer * reach - vx) * (1 - Mathf.Exp(-dt / SideResponse));
            wheel += (steer - wheel) * (1 - Mathf.Exp(-dt / 0.08f));

            s += v * dt;
            x += vx * dt;
            Gearbox(dt);
        }

        void Gearbox(float dt)
        {
            if (gear < 6 && v > Shift[gear]) gear++;
            else if (gear > 1 && v < Shift[gear - 1] - 2.5f) gear--;
            var low = gear == 1 ? 0 : Shift[gear - 1] * 0.55f;
            var target = Mathf.Lerp(0.15f, 0.88f, Mathf.InverseLerp(low, Shift[gear], v));
            revs += (target - revs) * (1 - Mathf.Exp(-dt / 0.07f));
        }
    }
}
