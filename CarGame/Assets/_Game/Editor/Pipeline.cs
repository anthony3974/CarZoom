using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarGame.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Command line entry: import the cars, build prefabs and night scene, render PNGs, run render checks.
    /// -carName is the player's car; every generated car without a cockpit joins it as traffic.
    /// Unity -batchmode -quit -executeMethod CarGame.EditorTools.Pipeline.Run -carName testcar -renderOut DIR
    /// </summary>
    public static class Pipeline
    {
        const int Width = 2560, Height = 1440;

        struct View
        {
            public string name; public Vector3 from, at; public float fov; public bool zebra;
            public View(string n, Vector3 f, Vector3 a, float v, bool z = false) { name = n; from = f; at = a; fov = v; zebra = z; }
        }

        static readonly View[] Exterior =
        {
            new View("ext1_rear", new Vector3(0, 1.25f, -7.6f), new Vector3(0, 0.66f, 0), 26),
            new View("ext2_low_rear", new Vector3(1.7f, 0.52f, -5.6f), new Vector3(0, 0.62f, -0.4f), 36),
            new View("ext3_rear34_left", new Vector3(-4.3f, 1.35f, -5.1f), new Vector3(0, 0.62f, -0.2f), 33),
            new View("ext4_rear34_right", new Vector3(4.3f, 1.55f, -5.1f), new Vector3(0, 0.62f, -0.2f), 33),
            new View("ext5_side", new Vector3(-6.7f, 1.12f, 0), new Vector3(0, 0.62f, 0), 42),
            new View("ext6_front34", new Vector3(-4.2f, 1.25f, 5.3f), new Vector3(0, 0.62f, 0.2f), 33),
            new View("ext7_front", new Vector3(0, 0.95f, 8.4f), new Vector3(0, 0.66f, 0), 24),
            new View("ext8_top", new Vector3(-3.2f, 7.2f, -5.2f), new Vector3(0, 0.3f, 0.1f), 34),
            new View("zebra_side", new Vector3(-6.7f, 1.12f, 0), new Vector3(0, 0.62f, 0), 42, true),
            new View("zebra_rear34", new Vector3(-4.3f, 1.6f, -5.1f), new Vector3(0, 0.62f, -0.2f), 33, true),
            new View("zebra_front34", new Vector3(-4.2f, 1.6f, 5.3f), new Vector3(0, 0.62f, 0.2f), 33, true),
        };

        static readonly List<string> checks = new List<string>();
        static bool failed;
        static RenderTexture target;
        static bool phoneTier;
        static Texture2D image;

        static string Argument(string key, string fallback)
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, key);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        static void Check(string name, bool ok, string detail)
        {
            checks.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}");
            failed |= !ok;
        }

        public static void Run()
        {
            var car = Argument("-carName", "testcar");
            var output = Argument("-renderOut", Path.Combine(Application.dataPath, "../../renders/manual"));
            Directory.CreateDirectory(output);
            ShaderUtil.allowAsyncCompilation = false;
            checks.Clear();
            failed = false;

            ProjectSetup.Apply();
            ConfigureQuality();
            AssetDatabase.Refresh();
            var others = Directory.GetFiles(CarAssets.Generated, "*.fbx").Select(Path.GetFileNameWithoutExtension)
                .Where(name => name != car && !CarAssets.LoadMeta(name).interior).OrderBy(name => name, StringComparer.Ordinal);
            var models = others.Append(car).Select(name =>
            {
                AssetDatabase.ImportAsset($"{CarAssets.Generated}/{name}.fbx", ImportAssetOptions.ForceUpdate);
                var built = CarAssets.BuildPrefab(name);
                var import = CarAssets.CheckImport(name, built);
                Check($"import {name} (axes, pivots, no lights on car; mirrors and interior on the player's)", import == "OK", import);
                return built;
            }).ToList();
            var prefab = models[models.Count - 1];

            var rig = NightScene.Build(prefab, models);
            NightScene.BakeProbeAndSave();
            // Built after the scene exists: opening a new scene unloads assets held only by code.
            var presets = Looks.Build();
            var identity = Looks.Identity();
            rig.looks.presets = presets;
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), NightScene.ScenePath);
            Check("real-time lights in scene", UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length == 0,
                $"{UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length}");

            SetSize(Width, Height);
            rig.planar.renderEveryFrame = false;
            rig.mirrors.renderEveryFrame = false;
            rig.hero.GetComponent<ClusterDisplay>().Redraw();

            GameViews(rig, presets, output);
            IdentityLookCheck(rig, presets, identity);
            ExteriorViews(rig, rig.hero.gameObject, output, "");
            TrafficViews(rig, models.Where(m => m != prefab), output);
            PhoneViews(rig, output);

            rig.looks.Apply(0);
            rig.mirrors.enabled = false;
            rig.mirrors.enabled = true;
            target.Release();
            File.WriteAllLines(Path.Combine(output, "checks.txt"), checks);

            var errors = ShaderErrors();
            if (errors.Count > 0) throw new InvalidOperationException("Shader errors: " + string.Join("\n", errors));
            if (failed) throw new InvalidOperationException("Render checks failed:\n" + string.Join("\n", checks));
            // The playable scene is the night scene plus the game, so it is rebuilt with it.
            DriveScene.Build();
            Debug.Log("PIPELINE OK " + output);
        }

        /// <summary>Sets the output size used by Shoot.</summary>
        internal static void SetSize(int width, int height)
        {
            if (target) target.Release();
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
        }

        internal static void Shoot(NightScene.Rig rig)
        {
            // The first pass warms up shaders; the second is kept.
            for (var pass = 0; pass < 2; pass++)
            {
                if (rig.cameraRig.mode == CameraMode.Cockpit) rig.mirrors.RenderAll();
                if (phoneTier) Shader.SetGlobalFloat("_PlanarValid", 0);
                else rig.planar.Render(rig.camera, target.width, target.height);
                // Render requests do not refresh the post processing settings by themselves; without
                // this, bloom, tonemapping and grades are silently ignored.
                VolumeManager.instance.Update(rig.camera.transform,
                    rig.camera.GetComponent<UniversalAdditionalCameraData>().volumeLayerMask);
                RenderPipeline.SubmitRenderRequest(rig.camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            }
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
        }

        internal static void Save(string path) => File.WriteAllBytes(path, image.EncodeToPNG());

        /// <summary>Share of the frame below 5% display brightness.</summary>
        static float DarkShare()
        {
            var pixels = image.GetPixels32();
            var dark = pixels.Count(p => 0.2126f * p.r + 0.7152f * p.g + 0.0722f * p.b < 0.05f * 255);
            return dark / (float)pixels.Length;
        }

        static void GameViews(NightScene.Rig rig, LookPreset[] presets, string output)
        {
            foreach (var mode in new[] { CameraMode.Chase, CameraMode.Cockpit })
            {
                rig.cameraRig.mode = mode;
                rig.camera.aspect = (float)Width / Height;
                rig.cameraRig.Apply();
                var label = mode.ToString().ToLowerInvariant();
                for (var i = 0; i < presets.Length; i++)
                {
                    rig.looks.Apply(i);
                    Shoot(rig);
                    Save(Path.Combine(output, $"{label}_{presets[i].name}.png"));
                    checks.Add($"INFO  {label} {presets[i].name}: {DarkShare():P0} of the frame is under 5% brightness (reference: 60-70%)");
                }
                if (mode == CameraMode.Cockpit)
                {
                    rig.looks.Apply(0);
                    Shoot(rig);
                    Framing(rig);
                    var names = new[] { "rear", "left", "right" };
                    for (var i = 0; i < 3; i++) SaveMirror(rig.mirrors.Texture(i), Path.Combine(output, $"mirror_{names[i]}.png"));
                }
            }
        }

        static void SaveMirror(RenderTexture source, string path)
        {
            var copy = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, copy);
            RenderTexture.active = copy;
            var t = new Texture2D(source.width, source.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            // Flip left to right, as the mirror shader does.
            var pixels = t.GetPixels32();
            for (var y = 0; y < t.height; y++) Array.Reverse(pixels, y * t.width, t.width);
            t.SetPixels32(pixels);
            t.Apply();
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(copy);
            File.WriteAllBytes(path, t.EncodeToPNG());
        }

        static void Framing(NightScene.Rig rig)
        {
            var items = new (string name, Renderer r)[]
            {
                ("rear-view mirror", rig.hero.mirrorRear), ("left mirror", rig.hero.mirrorLeft),
                ("right mirror", rig.hero.mirrorRight), ("cluster", rig.hero.GetComponent<ClusterDisplay>().screen),
            };
            foreach (var (name, renderer) in items)
            {
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
                var margin = 1f;
                for (var c = 0; c < 8; c++)
                {
                    var corner = mesh.center + Vector3.Scale(mesh.extents,
                        new Vector3((c & 1) * 2 - 1, (c >> 1 & 1) * 2 - 1, (c >> 2 & 1) * 2 - 1));
                    var v = rig.camera.WorldToViewportPoint(renderer.transform.TransformPoint(corner));
                    margin = Mathf.Min(margin, v.z > 0 ? Mathf.Min(v.x, 1 - v.x, v.y, 1 - v.y) : -1);
                }
                Check($"cockpit framing, {name}", margin >= 0, $"closest edge margin {margin:P1} of the frame");
                Check($"cockpit {name} is drawn", renderer.enabled, renderer.enabled ? "enabled" : "disabled");
            }
            Visibility(rig, items);
        }

        /// <summary>
        /// Casts rays from the driver's eye to a grid of points on each item. Back faces are not
        /// hit, matching what the renderer draws. The cluster is meant to be seen through the wheel.
        /// </summary>
        static void Visibility(NightScene.Rig rig, (string name, Renderer r)[] items)
        {
            var colliders = new List<MeshCollider>();
            foreach (var filter in rig.hero.GetComponentsInChildren<MeshFilter>(true))
            {
                var n = filter.name;
                if (n != "Interior_LOD0" && n != "SteeringWheel_LOD0" && n != "Body_LOD0" && n != "Details_LOD0") continue;
                var collider = filter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
                colliders.Add(collider);
            }
            Physics.SyncTransforms();
            var eye = rig.camera.transform.position;
            foreach (var (name, renderer) in items)
            {
                var corners = renderer.GetComponent<MeshFilter>().sharedMesh.vertices
                    .Select(renderer.transform.TransformPoint).ToArray();
                var uv = renderer.GetComponent<MeshFilter>().sharedMesh.uv;
                Vector3 At(float u, float v)
                {
                    // Bilinear position inside the quad, found by its texture coordinates.
                    var result = Vector3.zero;
                    for (var i = 0; i < corners.Length; i++)
                        result += corners[i] * (uv[i].x > 0.5f ? u : 1 - u) * (uv[i].y > 0.5f ? v : 1 - v);
                    return result;
                }
                const int steps = 12;
                var seen = 0;
                for (var a = 0; a < steps; a++)
                for (var b = 0; b < steps; b++)
                {
                    var point = At((a + 0.5f) / steps, (b + 0.5f) / steps);
                    var distance = Vector3.Distance(eye, point) - 0.004f;
                    if (!Physics.Raycast(eye, (point - eye).normalized, distance)) seen++;
                }
                var share = seen / (float)(steps * steps);
                Check($"cockpit {name} visible from the eye", share >= 0.8f, $"{share:P0} unobstructed (needs 80%)");
            }
            foreach (var c in colliders) UnityEngine.Object.DestroyImmediate(c);
        }

        static double Difference(Color32[] a, Color32[] b)
        {
            double sum = 0;
            for (var i = 0; i < a.Length; i++)
                sum += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
            return sum / (a.Length * 3);
        }

        static void IdentityLookCheck(NightScene.Rig rig, LookPreset[] presets, LookPreset identity)
        {
            var data = rig.camera.GetComponent<UniversalAdditionalCameraData>();
            data.dithering = false;
            rig.cameraRig.mode = CameraMode.Chase;
            rig.cameraRig.Apply();
            rig.looks.Apply(0);
            Shoot(rig);
            var plain = image.GetPixels32();
            rig.looks.presets = presets.Append(identity).ToArray();
            rig.looks.Apply(presets.Length);
            Shoot(rig);
            var through = image.GetPixels32();
            rig.looks.presets = presets;
            var mean = Difference(plain, through);
            Check("identity lookup table leaves the image unchanged", mean < 1.0, $"mean difference {mean:F3} of 255");
            // The identity test passes trivially if lookups are ignored, so each grade must also do something.
            for (var i = 1; i < presets.Length; i++)
            {
                rig.looks.Apply(i);
                Shoot(rig);
                var change = Difference(plain, image.GetPixels32());
                var lookup = VolumeManager.instance.stack.GetComponent<ColorLookup>();
                Check($"grade {presets[i].name} changes the image", change > 1.0,
                    $"mean difference {change:F3} of 255; lookup active {lookup && lookup.IsActive()}, texture {(lookup && lookup.texture.value ? lookup.texture.value.name : "none")}");
            }
            rig.looks.Apply(0);
            Shoot(rig);
            var stack = VolumeManager.instance.stack;
            var bloom = stack.GetComponent<Bloom>();
            var tone = stack.GetComponent<Tonemapping>();
            Check("post processing reaches the renderer", bloom.intensity.value > 0 && tone.mode.value != TonemappingMode.None,
                $"bloom {bloom.intensity.value}, tonemapping {tone.mode.value}");
            data.dithering = true;
        }

        /// <summary>The same exterior views of each traffic model, standing where the player's car does.</summary>
        static void TrafficViews(NightScene.Rig rig, IEnumerable<GameObject> models, string output)
        {
            rig.hero.gameObject.SetActive(false);
            foreach (var model in models)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(model);
                car.GetComponent<LODGroup>().ForceLOD(0);
                ExteriorViews(rig, car, output, model.name + "_");
                UnityEngine.Object.DestroyImmediate(car);
            }
            rig.hero.gameObject.SetActive(true);
        }

        static void ExteriorViews(NightScene.Rig rig, GameObject car, string output, string prefix)
        {
            rig.cameraRig.mode = CameraMode.Chase;
            rig.cameraRig.Apply();
            rig.looks.Apply(0);
            // Only the hero car in frame.
            var traffic = GameObject.Find("Traffic");
            traffic.SetActive(false);
            var renderers = car.GetComponentsInChildren<MeshRenderer>(true);
            var originals = renderers.ToDictionary(r => r, r => r.sharedMaterials);
            var zebra = Materials.Get("Zebra", "CarZoom/Zebra");
            foreach (var view in Exterior)
            {
                rig.camera.transform.position = view.from;
                rig.camera.transform.LookAt(view.at);
                rig.camera.fieldOfView = view.fov;
                foreach (var r in renderers)
                    r.sharedMaterials = originals[r].Select(m => view.zebra && (m.name.StartsWith("Paint") || m.name == "Glass") ? zebra : m).ToArray();
                Shoot(rig);
                Save(Path.Combine(output, prefix + view.name + ".png"));
            }
            foreach (var r in renderers) r.sharedMaterials = originals[r];
            traffic.SetActive(true);
            rig.cameraRig.Apply();
        }

        /// <summary>
        /// The phone tier at the S23 Ultra's shape and render scale, drawn by the PC pipeline: it shows
        /// the streak quads and low detail models, not the phone's anti-aliasing or speed.
        /// </summary>
        static void PhoneViews(NightScene.Rig rig, string output)
        {
            const int width = 2470, height = 1152;
            SetSize(width, height);
            phoneTier = true;
            rig.mirrors.forceMobile = true;
            Shader.SetGlobalFloat("_StreakStrength", 1);
            var groups = UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None);
            foreach (var group in groups) group.ForceLOD(1);
            rig.looks.Apply(LookSelector.DefaultLook);
            foreach (var mode in new[] { CameraMode.Chase, CameraMode.Cockpit })
            {
                rig.cameraRig.mode = mode;
                rig.camera.aspect = (float)width / height;
                rig.cameraRig.Apply();
                rig.hero.ShowInterior(mode == CameraMode.Cockpit, true);
                Shoot(rig);
                Save(Path.Combine(output, $"phone_{mode.ToString().ToLowerInvariant()}.png"));
            }
            Shader.SetGlobalFloat("_StreakStrength", 0);
            rig.mirrors.forceMobile = false;
            phoneTier = false;
            foreach (var group in groups) group.ForceLOD(group.gameObject == rig.hero.gameObject ? 0 : 1);
            rig.cameraRig.mode = CameraMode.Chase;
            rig.cameraRig.Apply();
            SetSize(Width, Height);
        }

        static List<string> ShaderErrors() =>
            new[] { "WetRoad", "LampLit", "Glow", "Streak", "BlobShadow", "Interior", "Mirror", "Zebra" }
                .SelectMany(n => ShaderUtil.GetShaderMessages(Shader.Find("CarZoom/" + n))
                    .Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                    .Select(m => $"{n}: {m.message} ({m.line})"))
                .ToList();

        internal static void ConfigureQuality()
        {
            var index = Array.IndexOf(QualitySettings.names, "PC");
            if (index >= 0) QualitySettings.SetQualityLevel(index, true);
            var asset = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            asset.supportsHDR = true;
            asset.msaaSampleCount = 4;
            asset.renderScale = 1;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
        }
    }
}
