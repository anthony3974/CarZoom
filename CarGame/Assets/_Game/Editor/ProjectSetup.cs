using UnityEditor;
using UnityEditor.Android;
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

        /// <summary>Raise both for every release: F-Droid refuses a version it already has.</summary>
        public const string Version = "0.6.0";
        public const int VersionCode = 6;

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
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.Android.bundleVersionCode = VersionCode;
            // Landscape, either way up.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = PlayerSettings.allowedAutorotateToLandscapeRight = true;
            Icons();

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

        /// <summary>The icon drawn by tools/icon/make.py.</summary>
        static void Icons()
        {
            Texture2D Load(string name)
            {
                var path = $"Assets/_Game/Art/Icon/{name}.png";
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (!importer) throw new System.InvalidOperationException("Missing icon " + path);
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }

            var square = Load("icon_square");
            var kinds = new (PlatformIconKind kind, Texture2D[] layers)[]
            {
                (AndroidPlatformIconKind.Adaptive, new[] { Load("icon_background"), Load("icon_foreground") }),
                (AndroidPlatformIconKind.Round, new[] { Load("icon_round") }),
                (AndroidPlatformIconKind.Legacy, new[] { square }),
            };
            foreach (var (kind, layers) in kinds)
            {
                var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
                foreach (var icon in icons) icon.SetTextures(layers);
                PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
            }
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { square }, IconKind.Any);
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
