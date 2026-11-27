using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarGame.EditorTools
{
    /// <summary>Opens a URP scene in the windowed editor, lets it draw for a while, writes a report and quits.</summary>
    public static class EditorVulkanCheck
    {
        const double Seconds = 25;
        const double TimeoutSeconds = 150;
        const int MinTicks = 200;
        static double start;
        static int ticks;

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            start = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            ticks++;
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
            var elapsed = EditorApplication.timeSinceStartup - start;
            if (elapsed < Seconds || (ticks < MinTicks && elapsed < TimeoutSeconds)) return;
            EditorApplication.update -= Tick;
            var pipeline = GraphicsSettings.currentRenderPipeline;
            var report =
                $"api={SystemInfo.graphicsDeviceType}\n" +
                $"device={SystemInfo.graphicsDeviceName}\n" +
                $"pipeline={(pipeline ? pipeline.GetType().Name + " " + pipeline.name : "none")}\n" +
                $"scene={EditorSceneManager.GetActiveScene().path}\n" +
                $"batchmode={Application.isBatchMode}\n" +
                $"sceneViews={SceneView.sceneViews.Count}\n" +
                $"ticks={ticks}\n" +
                $"seconds={elapsed:F0}\n";
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../renders/editor_vulkan.txt"));
            File.WriteAllText(path, report);
            bool ok = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Vulkan && pipeline != null && ticks >= MinTicks;
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
