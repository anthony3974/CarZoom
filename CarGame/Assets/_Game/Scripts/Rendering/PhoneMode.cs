using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CarGame.Rendering
{
    /// <summary>
    /// The phone tier: streak quads in place of the planar reflection, lighter anti-aliasing and
    /// bloom, lower car detail, a 60 fps cap, touch controls and a frame rate readout.
    /// Tap the left half of the screen to switch camera, the right half for the next look.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class PhoneMode : MonoBehaviour
    {
        public CameraRig cameraRig;
        public PlanarReflection planar;
        public MirrorRig mirrors;
        public LookSelector looks;
        [Tooltip("Use the phone tier on PC, to preview it.")]
        public bool forcePhone;

        const float Window = 5;
        static readonly int StreakId = Shader.PropertyToID("_StreakStrength");

        readonly float[] times = new float[1024];
        int count;
        float elapsed, since;
        string report = "measuring";
        bool active;
        GUIStyle style;

        void Start()
        {
            active = forcePhone || Application.isMobilePlatform;
            Shader.SetGlobalFloat(StreakId, active ? 1 : 0);
            if (!active) return;
            planar.enabled = false;
            mirrors.forceMobile = true;
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            GetComponent<UniversalAdditionalCameraData>().antialiasing = AntialiasingMode.None;
            if (looks.volume && looks.volume.profile.TryGet(out Bloom bloom)) bloom.highQualityFiltering.Override(false);
            foreach (var group in FindObjectsByType<LODGroup>(FindObjectsSortMode.None)) group.ForceLOD(1);
        }

        void OnDisable() => Shader.SetGlobalFloat(StreakId, 0);

        void Update()
        {
            if (!active) return;
            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
            {
                if (touch.primaryTouch.position.ReadValue().x < Screen.width / 2f)
                    cameraRig.mode = cameraRig.mode == CameraMode.Chase ? CameraMode.Cockpit : CameraMode.Chase;
                else if (looks.presets.Length > 0)
                    looks.Apply((looks.selected + 1) % looks.presets.Length);
                // Start the measurement again for the new view.
                count = 0;
                elapsed = since = 0;
                return;
            }
            var delta = Time.unscaledDeltaTime;
            since += delta;
            if (since < 1) return; // let loading and switching settle
            if (count < times.Length) times[count++] = delta;
            elapsed += delta;
            if (elapsed < Window) return;
            Array.Sort(times, 0, count);
            var slow = Mathf.Max(1, count / 100);
            float worst = 0;
            for (var i = count - slow; i < count; i++) worst += times[i];
            report = $"{cameraRig.mode} {count / elapsed:F1} fps, 1% low {slow / worst:F1}, worst {times[count - 1] * 1000:F1} ms";
            Debug.Log($"PERF t={Time.realtimeSinceStartup:F0}s {report} {Screen.width}x{Screen.height}");
            count = 0;
            elapsed = 0;
        }

        void OnGUI()
        {
            if (!active) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 40) };
            GUI.Label(new Rect(Screen.width * 0.05f, 8, Screen.width * 0.9f, style.fontSize * 2), report, style);
        }
    }
}
