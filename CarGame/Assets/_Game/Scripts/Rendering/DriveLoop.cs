using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CarGame.Rendering
{
    /// <summary>
    /// Playable preview of the night road: in Play mode every car drives forward on a road that
    /// loops. Space pauses. There is no steering or collision; gameplay is Phase 2.
    /// It adds itself to the night scene when that scene starts, and changes only the running copy.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class DriveLoop : MonoBehaviour
    {
        const float Speed = 128 / 3.6f;   // the cluster reads 128 km/h
        const float Period = 420;         // three lamp patterns and a whole number of lane dashes
        const float TileStart = -170;     // the stretch of scenery that is repeated
        const float BehindLimit = -150;   // traffic further behind than this reappears ahead
        const float WheelRadius = 0.33f;
        const float RoadCentre = 250, RoadLength = 1680; // covers one copy behind and two ahead

        static readonly int TravelId = Shader.PropertyToID("_RoadTravel");

        class Car
        {
            public Transform body;
            public Transform[] wheels;
            public Vector3 start;
            public float relative; // speed compared with the player's car, m/s
            public float spin;
        }

        readonly List<Car> traffic = new List<Car>();
        Car hero;
        Transform probe;
        float distance, elapsed;
        bool paused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Attach()
        {
            var rig = FindFirstObjectByType<CameraRig>();
            if (rig && rig.car && !rig.GetComponent<DriveLoop>() && GameObject.Find("Environment") && GameObject.Find("Traffic"))
                rig.gameObject.AddComponent<DriveLoop>();
        }

        void Start()
        {
            RepeatScenery(GameObject.Find("Environment").transform);

            hero = Track(GetComponent<CameraRig>().car.transform, 0);
            foreach (Transform body in GameObject.Find("Traffic").transform)
            {
                // One speed per lane, so cars in a lane never close on each other.
                var x = body.position.x;
                traffic.Add(Track(body, x > 1 ? -3f : x < -1 ? -4f : 0f));
            }
            // The phone tier chooses its own detail levels.
            if (!Application.isMobilePlatform)
            {
                hero.body.GetComponent<LODGroup>().ForceLOD(0);
                foreach (var car in traffic) car.body.GetComponent<LODGroup>().ForceLOD(1);
            }
            var found = FindFirstObjectByType<ReflectionProbe>();
            if (found) probe = found.transform;

            // Metres per frame at 60 fps. The road shaders only need to know that the road is moving.
            Shader.SetGlobalFloat(TravelId, Speed / 60);
        }

        void OnDisable() => Shader.SetGlobalFloat(TravelId, 0);

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame) paused = !paused;
            if (paused) return;

            // A long hitch should not throw the cars down the road.
            var step = Mathf.Min(Time.deltaTime, 0.1f);
            distance = Mathf.Repeat(distance + Speed * step, Period);
            elapsed += step;

            var z = hero.start.z + distance;
            Move(hero, z, Speed * step);
            foreach (var car in traffic)
            {
                var ahead = car.start.z - hero.start.z + car.relative * elapsed;
                ahead = Mathf.Repeat(ahead - BehindLimit, Period) + BehindLimit;
                Move(car, z + ahead, (Speed + car.relative) * step);
            }
            // The probe keeps its one baked picture and follows the car, so the paint stays lit.
            if (probe) probe.position = new Vector3(probe.position.x, probe.position.y, z);
        }

        static Car Track(Transform body, float relative) => new Car
        {
            body = body,
            start = body.position,
            relative = relative,
            wheels = body.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Wheel_")).ToArray(),
        };

        static void Move(Car car, float z, float travelled)
        {
            car.body.position = new Vector3(car.start.x, car.start.y, z);
            car.spin = Mathf.Repeat(car.spin + travelled / WheelRadius * Mathf.Rad2Deg, 360);
            foreach (var wheel in car.wheels) wheel.localRotation = Quaternion.Euler(car.spin, 0, 0);
        }

        /// <summary>
        /// Keeps one period of scenery and copies it behind and ahead, so that jumping back by one
        /// period looks the same. The road and barriers are simply made long enough.
        /// </summary>
        static void RepeatScenery(Transform environment)
        {
            foreach (var item in environment.Cast<Transform>().ToArray())
            {
                var position = item.position;
                if (item.name == "Road" || item.name.StartsWith("Parapet") || item.name == "Verge")
                {
                    item.position = new Vector3(position.x, position.y, RoadCentre);
                    // The road is a quad laid flat, so its length is the local y axis.
                    var scale = item.localScale;
                    if (item.name == "Road") scale.y = RoadLength; else scale.z = RoadLength;
                    item.localScale = scale;
                    continue;
                }
                // Distant dots stood in for lamps beyond the end of the road; real copies replace them.
                if (item.name == "FarDot" || position.z < TileStart || position.z >= TileStart + Period)
                {
                    item.gameObject.SetActive(false);
                    continue;
                }
                foreach (var copies in new[] { -1, 1, 2 })
                {
                    var copy = Instantiate(item.gameObject, environment);
                    copy.name = item.name;
                    copy.transform.position = position + Vector3.forward * (copies * Period);
                }
            }
        }
    }
}
