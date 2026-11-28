using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CarGame.Rendering
{
    /// <summary>
    /// The phone tier: streak quads in place of the planar reflection, lighter anti-aliasing and
    /// bloom, lower car detail, a 60 fps cap and a frame rate measurement, written to the log.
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
        [Tooltip("Show the frame rate on screen as well as in the log")]
        public bool showReport;

        const float Window = 5;
        static readonly int StreakId = Shader.PropertyToID("_StreakStrength");

        readonly float[] times = new float[1024];
        int count;
        float elapsed, since;
        string report = "measuring";
        bool active;
        GUIStyle style;
        CameraMode measuredMode;
        int measuredLook;

        // "-phoneTier" on the command line previews the phone tier in a PC build.
        void Awake() => forcePhone |= Array.IndexOf(Environment.GetCommandLineArgs(), "-phoneTier") >= 0;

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
            if (cameraRig.mode != measuredMode || looks.selected != measuredLook)
            {
                // Start the measurement again for the new view.
                measuredMode = cameraRig.mode;
                measuredLook = looks.selected;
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
            if (!active || !showReport) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 40) };
            GUI.Label(new Rect(Screen.width * 0.05f, 8, Screen.width * 0.9f, style.fontSize * 2), report, style);
        }
    }
}
