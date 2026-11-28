using UnityEngine;
using UnityEngine.InputSystem;

namespace CarGame.Rendering
{
    public enum CameraMode { Chase, Cockpit }

    /// <summary>One camera, two views: high chase camera and driver's eye. C switches.</summary>
    [RequireComponent(typeof(Camera)), DefaultExecutionOrder(0)]
    public class CameraRig : MonoBehaviour
    {
        public CarAnchors car;
        public CameraMode mode = CameraMode.Chase;

        [Header("Chase")]
        public Vector3 chaseOffset = new Vector3(0, 2.15f, -6.3f);
        public Vector3 chaseLookAt = new Vector3(0, 0.75f, 5.0f);
        public float chaseFieldOfView = 46;

        [Header("Cockpit")]
        [Tooltip("Vertical field of view. Wide enough to keep both side mirrors in a 16:9 frame.")]
        public float cockpitFieldOfView = 72;
        public float cockpitPitchDown = 9;
        public float cockpitYawRight = 8;

        [Header("Set by the game while driving")]
        [System.NonSerialized] public bool following;
        /// <summary>Where the chase camera sits across the road; it trails the car a little.</summary>
        [System.NonSerialized] public float followX;
        /// <summary>Share of top speed: the view widens with it.</summary>
        [System.NonSerialized] public float speed;
        /// <summary>Jolt from a bump, 0 to 1.</summary>
        [System.NonSerialized] public float shake;

        void Start() => Apply();

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.cKey.wasPressedThisFrame)
                mode = mode == CameraMode.Chase ? CameraMode.Cockpit : CameraMode.Chase;
        }

        void LateUpdate() => Apply();

        public void Apply()
        {
            if (!car) return;
            var view = GetComponent<Camera>();
            var root = car.transform;
            if (mode == CameraMode.Chase)
            {
                // The road is straight, so the chase view stays square to it as the car turns.
                var anchor = root.position;
                if (following) anchor.x = followX;
                var jolt = new Vector3(Mathf.Sin(Time.time * 47), Mathf.Sin(Time.time * 61), 0) * (0.09f * shake);
                transform.position = anchor + chaseOffset + jolt;
                transform.rotation = Quaternion.LookRotation(anchor + chaseLookAt - transform.position);
                view.fieldOfView = chaseFieldOfView + 9 * speed * speed;
                view.nearClipPlane = 0.1f;
            }
            else
            {
                transform.position = root.TransformPoint(car.eye);
                transform.rotation = root.rotation * Quaternion.Euler(cockpitPitchDown + 0.7f * shake * Mathf.Sin(Time.time * 53),
                    cockpitYawRight, 0.9f * shake * Mathf.Sin(Time.time * 41));
                view.fieldOfView = cockpitFieldOfView + 4 * speed * speed;
                view.nearClipPlane = 0.04f;
            }
            car.ShowInterior(mode == CameraMode.Cockpit, Application.isMobilePlatform);
        }
    }
}
