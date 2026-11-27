using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CarGame.EditorTools
{
    /// <summary>Applies the project settings the plan requires. Safe to run repeatedly.</summary>
    public static class ProjectSetup
    {
        public const int RoadLayer = 8;       // road and flat decals: left out of the planar reflection
        public const int HeroLayer = 9;       // player car exterior
        public const int InteriorLayer = 10;  // player cockpit
        public const int LampLayer = 11;      // street lamps: left out of the planar reflection at speed

        public static void Apply()
        {
            PlayerSettings.companyName = "Personal";
            PlayerSettings.productName = "CarZoom";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "personal.carzoom");

            foreach (var target in new[] { BuildTarget.StandaloneLinux64, BuildTarget.Android })
            {
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                PlayerSettings.SetGraphicsAPIs(target, new[] { GraphicsDeviceType.Vulkan });
            }

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;

            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tags.FindProperty("layers");
            layers.GetArrayElementAtIndex(RoadLayer).stringValue = "Road";
            layers.GetArrayElementAtIndex(HeroLayer).stringValue = "Hero";
            layers.GetArrayElementAtIndex(InteriorLayer).stringValue = "HeroInterior";
            layers.GetArrayElementAtIndex(LampLayer).stringValue = "Lamps";
            tags.ApplyModifiedProperties();

            AddMobileQuality();

            AssetDatabase.SaveAssets();
            Debug.Log("ProjectSetup applied");
        }

        /// <summary>Android needs its own quality level; the PC one is excluded there.</summary>
        static void AddMobileQuality()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (!pipeline) throw new System.InvalidOperationException("Mobile render pipeline asset is missing");
            pipeline.msaaSampleCount = 2;
            EditorUtility.SetDirty(pipeline);

            var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            var levels = quality.FindProperty("m_QualitySettings");
            for (var i = 0; i < levels.arraySize; i++)
                if (levels.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue == "Mobile") return;
            levels.InsertArrayElementAtIndex(levels.arraySize);
            var level = levels.GetArrayElementAtIndex(levels.arraySize - 1);
            level.FindPropertyRelative("name").stringValue = "Mobile";
            level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipeline;
            level.FindPropertyRelative("vSyncCount").intValue = 0;
            var excluded = level.FindPropertyRelative("excludedTargetPlatforms");
            excluded.arraySize = 1;
            excluded.GetArrayElementAtIndex(0).stringValue = "Standalone";
            quality.ApplyModifiedProperties();
        }
    }
}
