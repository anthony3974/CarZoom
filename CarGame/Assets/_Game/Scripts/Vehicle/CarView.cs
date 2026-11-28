using System.Linq;
using UnityEngine;

namespace CarGame.Vehicle
{
    /// <summary>The visible side of one car: where it stands, its wheels, steering wheel and indicators.</summary>
    public class CarView
    {
        const float WheelRadius = 0.33f;
        const float WheelTurn = 95;      // steering wheel, degrees either way
        const float RoadWheelTurn = 12;  // front wheels, degrees either way
        // The steering column points forward and 20 degrees down (see the car generator).
        static readonly Vector3 Column = new Vector3(0, -0.34202f, 0.93969f);

        public readonly Transform body;
        readonly Transform[] wheels, steeringWheels;
        readonly GameObject indicatorLeft, indicatorRight;
        readonly LODGroup detail;
        float spin;
        int level = -1;

        public CarView(Transform body)
        {
            this.body = body;
            var parts = body.GetComponentsInChildren<Transform>(true);
            wheels = parts.Where(t => t.name.StartsWith("Wheel_")).ToArray();
            steeringWheels = parts.Where(t => t.name.StartsWith("SteeringWheel_")).ToArray();
            indicatorLeft = parts.FirstOrDefault(t => t.name == "IndicatorLeft")?.gameObject;
            indicatorRight = parts.FirstOrDefault(t => t.name == "IndicatorRight")?.gameObject;
            detail = body.GetComponent<LODGroup>();
        }

        public void Place(float x, float z, float heading, float travelled, float steer = 0)
        {
            body.SetPositionAndRotation(new Vector3(x, 0, z), Quaternion.Euler(0, heading, 0));
            spin = Mathf.Repeat(spin + travelled / WheelRadius * Mathf.Rad2Deg, 360);
            var roll = Quaternion.Euler(spin, 0, 0);
            var turned = Quaternion.Euler(0, steer * RoadWheelTurn, 0) * roll;
            foreach (var wheel in wheels) wheel.localRotation = wheel.name.StartsWith("Wheel_F") ? turned : roll;
            foreach (var wheel in steeringWheels) wheel.localRotation = Quaternion.AngleAxis(-steer * WheelTurn, Column);
        }

        /// <summary>-1 left, 1 right, 0 off.</summary>
        public void Indicate(int side, bool lit)
        {
            Show(indicatorLeft, side < 0 && lit);
            Show(indicatorRight, side > 0 && lit);
        }

        static void Show(GameObject item, bool on)
        {
            if (item && item.activeSelf != on) item.SetActive(on);
        }

        public void Detail(int wanted)
        {
            if (!detail || wanted == level) return;
            level = wanted;
            detail.ForceLOD(wanted);
        }
    }
}
