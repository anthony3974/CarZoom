using CarGame.Traffic;
using CarGame.Vehicle;
using UnityEngine;

namespace CarGame.Core
{
    /// <summary>
    /// Drives the player's car behind the start screen: gently along the middle lane at the speed of
    /// the traffic, slowing for whatever is ahead.
    /// </summary>
    public static class TitleDriver
    {
        const float Gap = 14;          // metres kept to the car ahead, centre to centre
        const float SideSpeed = 1.4f;  // fastest drift back to the middle, m/s
        const float Overlap = 2.2f;
        const float Alongside = 9;     // a car in another lane this close along the road is alongside
        const float Ease = 3;          // speed difference used to get clear of it, m/s

        public static DriveControls Drive(DriveWorld world)
        {
            var player = world.player;
            var target = RoadModel.LaneX(1);
            // Stay put while someone is alongside the way back to the middle.
            if (Mathf.Abs(player.x - target) > 0.3f)
                foreach (var car in world.traffic)
                    if (System.Math.Abs(car.s - player.s) < 9 && Mathf.Abs(car.x - target) < Overlap &&
                        Mathf.Abs(car.x - player.x) >= Overlap)
                        target = player.x;

            // A car alongside blocks the camera's view: drop back from one that is level or ahead,
            // draw away from one behind.
            var wanted = TrafficRow.Flow;
            var nearest = Alongside;
            foreach (var car in world.traffic)
            {
                var ahead = (float)(car.s - player.s);
                if (Mathf.Abs(ahead) >= Mathf.Abs(nearest) || Mathf.Abs(car.x - player.x) < Overlap) continue;
                nearest = ahead;
                // Never far from the usual speed, or the two would slow each other to a stand.
                wanted = Mathf.Clamp(car.v + (ahead >= 0 ? -Ease : Ease), TrafficRow.Flow - 2 * Ease, TrafficRow.Flow + Ease);
            }
            foreach (var car in world.traffic)
            {
                var ahead = (float)(car.s - player.s);
                if (ahead <= 0 || ahead > 80) continue;
                if (Mathf.Abs(car.x - player.x) >= Overlap && Mathf.Abs(car.x - target) >= Overlap &&
                    Mathf.Abs(RoadModel.LaneX(car.lane) - target) >= Overlap) continue;
                wanted = Mathf.Min(wanted, Mathf.Max(0, car.v + (ahead - Gap) * 0.5f));
            }

            var change = wanted - player.v;
            var controls = new DriveControls();
            if (change < -0.5f) controls.brake = Mathf.Clamp01(-change * 0.2f);
            else controls.throttle = Mathf.Clamp01(PlayerCar.Holding(player.v) + change * 0.3f);
            var sideways = Mathf.Clamp((target - player.x) * 0.8f, -SideSpeed, SideSpeed);
            controls.steer = Mathf.Clamp(sideways / Mathf.Max(PlayerCar.Reach(player.v), 0.5f), -1, 1);
            return controls;
        }
    }
}
