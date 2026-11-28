using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Builds the driving game into car-game/Builds.
    /// Android: Unity -batchmode -quit -buildTarget Android -executeMethod CarGame.EditorTools.PhoneBuild.Run
    /// Linux:   Unity -batchmode -quit -buildTarget Linux64 -executeMethod CarGame.EditorTools.PhoneBuild.Linux
    /// </summary>
    public static class PhoneBuild
    {
        public static void Run() => Build(BuildTarget.Android, BuildTargetGroup.Android, "CarZoom.apk");

        public static void Linux() => Build(BuildTarget.StandaloneLinux64, BuildTargetGroup.Standalone, "linux/CarZoom.x86_64");

        static void Build(BuildTarget target, BuildTargetGroup group, string name)
        {
            ProjectSetup.Apply();
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds", name));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            EditorUserBuildSettings.buildAppBundle = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { DriveScene.ScenePath },
                locationPathName = path,
                target = target,
                targetGroup = group,
                options = BuildOptions.None,
            });
            var summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
                throw new System.InvalidOperationException($"{target} build {summary.result}: {summary.totalErrors} errors");
            Debug.Log($"PIPELINE BUILD OK {path} {summary.totalSize / 1048576f:F0} MB");
        }
    }
}
