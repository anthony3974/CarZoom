using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Builds the turntable APK into car-game/Builds only. This app is never published: install it
    /// with adb. Unity -batchmode -quit -buildTarget Android -executeMethod CarGame.EditorTools.PhoneBuild.Run
    /// </summary>
    public static class PhoneBuild
    {
        public static void Run()
        {
            ProjectSetup.Apply();
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds/carzoom-turntable.apk"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            EditorUserBuildSettings.buildAppBundle = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { NightScene.ScenePath },
                locationPathName = path,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            });
            var summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
                throw new System.InvalidOperationException($"Android build {summary.result}: {summary.totalErrors} errors");
            Debug.Log($"PHONE BUILD OK {path} {summary.totalSize / 1048576f:F0} MB");
        }
    }
}
