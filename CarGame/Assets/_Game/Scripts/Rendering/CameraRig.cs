using UnityEngine;
using UnityEngine.InputSystem;

namespace CarGame.Rendering
{
    public enum CameraMode { Chase, Cockpit }

    /// <summary>
    /// One camera, two views: high chase camera and driver's eye. C switches. On the start screen it
    /// circles the car instead.
    /// </summary>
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

        [Header("Start screen")]
        [Tooltip("Distance from the car to the side and along the road at the widest points of the circle.")]
        public float showcaseSide = 6f;
        public float showcaseLength = 7.4f;
        [Tooltip("Above the roofs of passing cars, so that none goes through the camera.")]
        public float showcaseHeight = 2.1f;
        public float showcaseFieldOfView = 42;
        [Tooltip("Degrees a second.")]
        public float showcaseTurn = 7;
        /// <summary>Time to swing from the circle into the chase view, seconds.</summary>
        const float SwingTime = 1.2f;
        const float FirstAngle = 35;

        [Header("Set by the game while driving")]
        [System.NonSerialized] public bool showcase;
        /// <summary>Where the camera is on its circle, degrees; 0 is directly behind the car.</summary>
        [System.NonSerialized] public float showcaseAngle = FirstAngle;
        // How far the swing back to the chase view has got: 0 on the circle, 1 done.
        float swing = 1;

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
            if (showcase)
            {
                showcaseAngle = Mathf.Repeat(showcaseAngle + showcaseTurn * Time.unscaledDeltaTime + 180, 360) - 180;
                swing = 0;
                return;
            }
            if (swing < 1)
            {
                swing = Mathf.Min(1, swing + Time.unscaledDeltaTime / SwingTime);
                if (swing >= 1) showcaseAngle = FirstAngle;
            }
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
            if (showcase || (swing < 1 && mode == CameraMode.Chase))
            {
                Circle(view, root.position, showcase ? 0 : Mathf.SmoothStep(0, 1, swing));
                car.ShowInterior(false);
                return;
            }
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

        /// <summary>
        /// The start screen's view, with the car right of centre to leave room for the menu.
        /// <paramref name="done"/> carries it round into the chase view, from 0 to 1.
        /// </summary>
        void Circle(Camera view, Vector3 at, float done)
        {
            var angle = Mathf.Lerp(showcaseAngle, 0, done) * Mathf.Deg2Rad;
            var anchor = at;
            if (following) anchor.x = Mathf.Lerp(at.x, followX, done);
            var offset = new Vector3(Mathf.Sin(angle) * showcaseSide,
                Mathf.Lerp(showcaseHeight, chaseOffset.y, done),
                -Mathf.Cos(angle) * Mathf.Lerp(showcaseLength, -chaseOffset.z, done));
            var position = anchor + offset;
            // Never inside a barrier.
            position.x = Mathf.Clamp(position.x, -Core.RoadModel.Wall + 0.7f, Core.RoadModel.Wall - 0.7f);
            var target = anchor + Vector3.Lerp(new Vector3(0, 0.7f, 0), chaseLookAt, done);
            var fieldOfView = Mathf.Lerp(showcaseFieldOfView, chaseFieldOfView + 9 * speed * speed, done);
            var aside = Mathf.Atan(0.3f * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * view.aspect) * Mathf.Rad2Deg;
            transform.position = position;
            transform.rotation = Quaternion.Euler(0, -aside * (1 - done), 0) * Quaternion.LookRotation(target - position);
            view.fieldOfView = fieldOfView;
            view.nearClipPlane = 0.1f;
        }
    }
}
