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
                transform.position = root.TransformPoint(chaseOffset);
                transform.rotation = Quaternion.LookRotation(root.TransformPoint(chaseLookAt) - transform.position);
                view.fieldOfView = chaseFieldOfView;
                view.nearClipPlane = 0.1f;
            }
            else
            {
                transform.position = root.TransformPoint(car.eye);
                transform.rotation = root.rotation * Quaternion.Euler(cockpitPitchDown, cockpitYawRight, 0);
                view.fieldOfView = cockpitFieldOfView;
                view.nearClipPlane = 0.04f;
            }
            car.ShowInterior(mode == CameraMode.Cockpit, Application.isMobilePlatform);
        }
    }
}
