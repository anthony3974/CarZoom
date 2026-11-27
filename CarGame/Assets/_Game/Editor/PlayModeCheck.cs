using System.Collections.Generic;
using System.IO;
using CarGame.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Plays the night scene in the windowed editor: both cameras, every look preset and both
    /// mirror quality levels. Writes a report and screenshots, then quits.
    /// Unity -projectPath P -executeMethod CarGame.EditorTools.PlayModeCheck.Run -checkOut DIR
    /// </summary>
    public static class PlayModeCheck
    {
        const double Timeout = 180;
        static readonly List<string> errors = new List<string>();
        static string output;
        static double started;
        static int frames, lastFrame = -1, mainRenders;
        static bool optionsEnabled, planarSeen;
        static EnterPlayModeOptions options;
        static string mirrorReport = "";
        static bool mirrorsOk = true;

        public static void Run()
        {
            var args = System.Environment.GetCommandLineArgs();
            output = args[System.Array.IndexOf(args, "-checkOut") + 1];
            Directory.CreateDirectory(output);
            EditorSceneManager.OpenScene(NightScene.ScenePath);
            optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            options = EditorSettings.enterPlayModeOptions;
            // Keep this script's state across the switch into play mode.
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            Application.logMessageReceived += OnLog;
            RenderPipelineManager.endCameraRendering += OnRendered;
            started = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            EditorApplication.EnterPlaymode();
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message);
        }

        static void OnRendered(ScriptableRenderContext context, Camera camera)
        {
            if (Application.isPlaying && camera == Camera.main && !camera.targetTexture) mainRenders++;
        }

        static void CheckMirrors(MirrorRig mirrors, string label)
        {
            for (var i = 0; i < 3; i++)
            {
                var texture = mirrors.Texture(i);
                if (!texture) { mirrorsOk = false; mirrorReport += $"{label} mirror {i}: missing; "; continue; }
                var copy = new Texture2D(texture.width, texture.height, TextureFormat.RGBAFloat, false, true);
                RenderTexture.active = texture;
                copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                RenderTexture.active = null;
                var lit = 0;
                foreach (var c in copy.GetPixels()) if (c.maxColorComponent > 0.02f) lit++;
                var share = lit / (float)(texture.width * texture.height);
                mirrorsOk &= share > 0.05f;
                mirrorReport += $"{label} mirror {i}: {texture.width}x{texture.height}, {share:P0} lit; ";
                Object.DestroyImmediate(copy);
            }
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup - started > Timeout) { Finish("timed out"); return; }
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            frames++;

            var rig = Object.FindFirstObjectByType<CameraRig>();
            var mirrors = Object.FindFirstObjectByType<MirrorRig>();
            var looks = Object.FindFirstObjectByType<LookSelector>();
            planarSeen |= Shader.GetGlobalFloat("_PlanarValid") > 0.5f;

            if (frames == 90) ScreenCapture.CaptureScreenshot(Path.Combine(output, "play_chase.png"));
            if (frames == 100) rig.mode = CameraMode.Cockpit;
            if (frames > 100 && frames < 220 && frames % 25 == 0) looks.Apply((looks.selected + 1) % looks.presets.Length);
            if (frames == 220) looks.Apply(LookSelector.DefaultLook);
            if (frames == 260)
            {
                CheckMirrors(mirrors, "PC");
                ScreenCapture.CaptureScreenshot(Path.Combine(output, "play_cockpit.png"));
            }
            if (frames == 270) mirrors.forceMobile = true;
            if (frames == 360) CheckMirrors(mirrors, "phone");
            if (frames == 370) rig.mode = CameraMode.Chase;
            if (frames >= 420) Finish("completed");
        }

        static void Finish(string how)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            RenderPipelineManager.endCameraRendering -= OnRendered;
            var ok = how == "completed" && errors.Count == 0 && mirrorsOk && planarSeen && mainRenders > 0;
            File.WriteAllText(Path.Combine(output, "playmode.txt"),
                $"{(ok ? "PASS" : "FAIL")} {how}\nframes {frames}\nmain camera renders {mainRenders}\n" +
                $"planar reflection active {planarSeen}\nmirrors {mirrorReport}\nerrors {errors.Count}\n{string.Join("\n", errors)}\n");
            EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
            EditorSettings.enterPlayModeOptions = options;
            EditorApplication.isPlaying = false;
            AssetDatabase.SaveAssets();
            EditorApplication.delayCall += () => EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
