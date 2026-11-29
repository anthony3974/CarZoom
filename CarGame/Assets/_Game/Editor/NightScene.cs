using System.Collections.Generic;
using System.IO;
using CarGame.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Builds the night test scene from code with a fixed seed, following VISUAL_TARGET.md:
    /// near-black sky, rows of lamps with halos, concrete barriers, lit offices, green signs,
    /// traffic with hot tail lamps. All light is emissive, glow quads or baked; there are no
    /// real-time lights.
    /// </summary>
    public static class NightScene
    {
        const string EnvFolder = "Assets/_Game/Art/Env";
        public const string ScenePath = "Assets/_Game/Scenes/Turntable_Night.unity";
        const float LampSpacing = 14f, LampX = 5.7f, LampHeight = 7.66f;
        const int LampPattern = 10; // lamps per repeat: sides alternate, every fifth is cool white
        static readonly Color Sky = new Color32(3, 3, 6, 255);

        public class Rig
        {
            public Camera camera;
            public CarAnchors hero;
            public CameraRig cameraRig;
            public PlanarReflection planar;
            public MirrorRig mirrors;
            public LookSelector looks;
        }

        static Transform environment;

        static bool Cool(int lamp) => ((lamp % 5) + 5) % 5 == 2;
        static float LampSide(int lamp) => (lamp & 1) == 0 ? -1 : 1;
        static float LampZ(int lamp) => lamp * LampSpacing + 6f;

        static Material Surface(string name, Color colour, float response = 1)
        {
            var m = Materials.Get("Env_" + name, "CarZoom/LampLit");
            m.SetColor("_BaseColor", colour.gamma);
            m.SetFloat("_Response", response);
            m.enableInstancing = true;
            return m;
        }

        static Material Emissive(string name, Color hdr) => Materials.Lit("Env_" + name, Color.black, 0, 0.1f, hdr);

        static GameObject Prop(PrimitiveType type, string name, Vector3 position, Vector3 scale, Material material, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(environment);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(euler));
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Top-down lamp light on the road, tiling along z once per lamp pattern.</summary>
        static Texture2D BakeRoadLight(out Vector4 map, out Texture2D average)
        {
            const float left = -9f, width = 18f;
            const float period = LampPattern * LampSpacing;
            const int w = 128, h = 1024;
            var texture = new Texture2D(w, h, TextureFormat.RGBAHalf, true, true)
            {
                wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear
            };
            var warm = new Color(1.0f, 0.62f, 0.27f);
            var cool = new Color(0.72f, 0.85f, 1.0f);
            var pixels = new Color[w * h];
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var px = left + (x + 0.5f) / w * width;
                var pz = (y + 0.5f) / h * period;
                var sum = new Color(0, 0, 0, 1);
                for (var lamp = -4; lamp < LampPattern + 4; lamp++)
                {
                    var d = new Vector3(LampSide(lamp) * LampX * 0.82f - px, LampHeight, LampZ(lamp) - pz);
                    var distance = d.magnitude;
                    var cos = LampHeight / distance;
                    var relative = distance / LampHeight;
                    sum += (Cool(lamp) ? cool : warm) * (6.0f * Mathf.Pow(cos, 4) / (relative * relative));
                }
                sum.a = 1;
                pixels[y * w + x] = sum;
            }
            texture.SetPixels(pixels);
            texture.Apply(true);
            var path = $"{EnvFolder}/RoadLight.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);
            map = new Vector4(left, 1 / width, 1 / period, 1);

            var strip = new Texture2D(w, 1, TextureFormat.RGBAHalf, false, true) { wrapMode = TextureWrapMode.Clamp };
            var means = new Color[w];
            for (var x = 0; x < w; x++)
            {
                var total = Color.clear;
                for (var y = 0; y < h; y++) total += pixels[y * w + x];
                means[x] = total / h;
            }
            strip.SetPixels(means);
            strip.Apply();
            var averagePath = $"{EnvFolder}/RoadLightAverage.asset";
            AssetDatabase.DeleteAsset(averagePath);
            AssetDatabase.CreateAsset(strip, averagePath);
            average = strip;
            return texture;
        }

        static void Lamps()
        {
            var pole = Surface("Pole", new Color(0.10f, 0.10f, 0.11f), 0.4f);
            var warmCore = Emissive("LampCoreWarm", new Color(14f, 11f, 6.5f));
            var coolCore = Emissive("LampCoreCool", new Color(10f, 12f, 15f));
            // Halo colours follow the reference: warm #E8C878, cool #EAF4FF.
            var warmHalo = Materials.Glow("Env_HaloWarm", new Color(1.55f, 1.12f, 0.36f), true, pull: 0.5f);
            var coolHalo = Materials.Glow("Env_HaloCool", new Color(0.95f, 1.15f, 1.35f), true, pull: 0.5f);
            var farDot = Materials.Glow("Env_FarDot", new Color(2.2f, 1.1f, 0.25f), true);

            // Kept low: distant streaks overlap and add up.
            var warmStreak = Materials.Streak("Env_StreakWarm", new Color(0.95f, 0.61f, 0.22f), 0.65f);
            var coolStreak = Materials.Streak("Env_StreakCool", new Color(0.68f, 0.80f, 0.95f), 0.65f);

            for (var lamp = -12; lamp < 30; lamp++)
            {
                var side = LampSide(lamp);
                var z = LampZ(lamp);
                var cool = Cool(lamp);
                Prop(PrimitiveType.Cylinder, "Pole", new Vector3(side * 8.1f, 3.9f, z), new Vector3(0.18f, 3.9f, 0.18f), pole);
                Prop(PrimitiveType.Cube, "Arm", new Vector3(side * 6.9f, 7.76f, z), new Vector3(2.5f, 0.10f, 0.12f), pole);
                Prop(PrimitiveType.Cube, "LampHead", new Vector3(side * LampX, LampHeight, z), new Vector3(0.72f, 0.10f, 0.30f), cool ? coolCore : warmCore)
                    .layer = ProjectSetup.LampLayer;
                var halo = CarAssets.Quad(environment, "Halo", Vector3.zero, new Vector2(3.4f, 3.4f), cool ? coolHalo : warmHalo, Quaternion.identity, 0);
                halo.transform.position = new Vector3(side * LampX, LampHeight - 0.08f, z);
                halo.layer = ProjectSetup.LampLayer;
                var streak = CarAssets.Streak(environment, Vector3.zero, cool ? coolStreak : warmStreak, ProjectSetup.RoadLayer);
                streak.transform.position = new Vector3(side * LampX, LampHeight, z);
            }
            // Distance is marked by rows of small orange points.
            for (var i = 0; i < 70; i++)
            {
                var side = (i & 1) == 0 ? -1f : 1f;
                var dot = CarAssets.Quad(environment, "FarDot", Vector3.zero, new Vector2(0.9f, 0.9f), farDot, Quaternion.identity, 0);
                dot.layer = ProjectSetup.LampLayer;
                dot.transform.position = new Vector3(side * (6.2f + (i % 3) * 0.7f), 6.8f - (i % 5) * 0.4f, 420f + i * 4.5f);
            }
        }

        static void Barriers()
        {
            var concrete = Surface("Concrete", new Color(0.26f, 0.25f, 0.215f), 0.32f);
            var cap = Surface("ConcreteCap", new Color(0.32f, 0.31f, 0.27f), 0.36f);
            var groove = Surface("Groove", new Color(0.05f, 0.048f, 0.042f), 0.3f);
            var verge = Surface("Verge", new Color(0.012f, 0.013f, 0.013f), 0.2f);
            var reflector = Emissive("Reflector", new Color(1.1f, 0.02f, 0.01f));
            foreach (var side in new[] { -1f, 1f })
            {
                Prop(PrimitiveType.Cube, "Parapet", new Vector3(side * 7.40f, 0.50f, 150), new Vector3(0.36f, 1.0f, 620), concrete);
                Prop(PrimitiveType.Cube, "ParapetCap", new Vector3(side * 7.38f, 1.05f, 150), new Vector3(0.46f, 0.11f, 620), cap);
                foreach (var y in new[] { 0.30f, 0.62f })
                    Prop(PrimitiveType.Cube, "ParapetLine", new Vector3(side * 7.215f, y, 150), new Vector3(0.012f, 0.025f, 620), groove);
                Prop(PrimitiveType.Cube, "Verge", new Vector3(side * 62f, -0.35f, 150), new Vector3(108f, 0.2f, 620), verge);
                for (var z = -150f; z < 300f; z += 12f)
                    Prop(PrimitiveType.Cube, "Reflector", new Vector3(side * 7.21f, 0.78f, z), new Vector3(0.012f, 0.05f, 0.10f), reflector);
            }
        }

        static Texture2D WindowTexture(int index, System.Random random)
        {
            var path = $"{EnvFolder}/Windows{index}.asset";
            var texture = new Texture2D(64, 128, TextureFormat.RGBA32, true) { filterMode = FilterMode.Bilinear };
            var pixels = new Color[64 * 128];
            var warm = new Color(1f, 0.80f, 0.50f);
            var cool = new Color(0.72f, 0.86f, 1f);
            for (var floor = 0; floor < 16; floor++)
            {
                // Offices light whole floors.
                var busy = random.NextDouble() < 0.30;
                var tint = random.NextDouble() < 0.55 ? warm : cool;
                for (var bay = 0; bay < 8; bay++)
                {
                    var lit = random.NextDouble() < (busy ? 0.82 : 0.07);
                    var colour = lit ? tint * (float)(0.35 + random.NextDouble() * 0.65) : Color.black;
                    for (var y = 2; y < 6; y++)
                    for (var x = 1; x < 7; x++)
                        pixels[(floor * 8 + y) * 64 + bay * 8 + x] = colour;
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        /// <summary>Box whose side UVs repeat the window texture at a fixed size in metres.</summary>
        static void Building(Vector3 position, Vector3 size, Material material)
        {
            var go = Prop(PrimitiveType.Cube, "Building", position, size, material);
            var filter = go.GetComponent<MeshFilter>();
            var mesh = Object.Instantiate(filter.sharedMesh);
            mesh.name = "BuildingMesh";
            var uv = mesh.uv;
            var normals = mesh.normals;
            for (var i = 0; i < uv.Length; i++)
            {
                if (Mathf.Abs(normals[i].y) > 0.5f) { uv[i] = Vector2.zero; continue; }
                var across = Mathf.Abs(normals[i].x) > 0.5f ? size.z : size.x;
                uv[i] = new Vector2(uv[i].x * across / (8 * 1.5f), uv[i].y * size.y / (16 * 1.8f));
            }
            mesh.uv = uv;
            filter.sharedMesh = mesh;
        }

        static void Skyline(System.Random random)
        {
            var walls = new List<Material>();
            for (var i = 0; i < 4; i++)
            {
                var m = Materials.Lit($"Env_Building{i}", new Color(0.012f, 0.012f, 0.015f), 0, 0.05f, new Color(1.5f, 1.5f, 1.5f));
                m.SetTexture("_EmissionMap", WindowTexture(i, random));
                walls.Add(m);
            }
            for (var i = 0; i < 120; i++)
            {
                var side = i % 2 == 0 ? -1 : 1;
                var x = side * (26f + (float)random.NextDouble() * 70f);
                var z = -170f + (float)random.NextDouble() * 520f;
                var height = 6f + (float)random.NextDouble() * (Mathf.Abs(x) > 45 ? 34f : 18f);
                var w = 6f + (float)random.NextDouble() * 10f;
                Building(new Vector3(x, height / 2 - 1, z), new Vector3(w, height, w), walls[random.Next(walls.Count)]);
            }

            // A parking structure: horizontal lit slabs beside the road.
            var slab = Surface("Slab", new Color(0.12f, 0.115f, 0.10f), 0.4f);
            var deck = Emissive("DeckLight", new Color(0.85f, 0.66f, 0.30f));
            for (var floor = 0; floor < 5; floor++)
            {
                var y = 1.2f + floor * 2.3f;
                Prop(PrimitiveType.Cube, "ParkingSlab", new Vector3(21f, y, 62), new Vector3(9f, 0.55f, 34), slab);
                Prop(PrimitiveType.Cube, "ParkingLight", new Vector3(18.2f, y + 0.95f, 62), new Vector3(0.1f, 0.32f, 32), deck);
                for (var z = 46f; z <= 79f; z += 5.5f)
                    Prop(PrimitiveType.Cube, "ParkingColumn", new Vector3(17.2f, y + 1.1f, z), new Vector3(0.45f, 1.8f, 0.45f), slab);
            }
        }

        /// <summary>Abstract sign artwork: bars of lettering on a coloured ground.</summary>
        static Material SignArtwork(int seed)
        {
            var path = $"{EnvFolder}/Sign{seed}.asset";
            var texture = new Texture2D(128, 64, TextureFormat.RGBA32, true);
            var pixels = new Color[128 * 64];
            var random = new System.Random(seed);
            var ground = new Color(0.01f, 0.30f, 0.15f);
            for (var i = 0; i < pixels.Length; i++) pixels[i] = ground;
            for (var line = 0; line < 3; line++)
            {
                var y0 = 12 + line * 15;
                for (var x = 10; x < 110;)
                {
                    var w = random.Next(4, 18);
                    for (var py = y0; py < y0 + 7; py++)
                    for (var px = x; px < Mathf.Min(x + w, 116); px++)
                        pixels[py * 128 + px] = new Color(0.85f, 0.92f, 0.88f);
                    x += w + random.Next(3, 8);
                }
            }
            for (var x = 2; x < 126; x++) foreach (var y in new[] { 2, 3, 60, 61 }) pixels[y * 128 + x] = Color.white;
            texture.SetPixels(pixels);
            texture.Apply();
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);
            var material = Materials.Lit($"Env_Sign{seed}", Color.black, 0, 0.1f, new Color(0.9f, 0.9f, 0.9f));
            material.SetTexture("_EmissionMap", texture);
            return material;
        }

        static void Gantries()
        {
            var metal = Surface("Gantry", new Color(0.09f, 0.095f, 0.10f), 0.5f);
            var signs = new[] { SignArtwork(11), SignArtwork(12) };
            foreach (var z in new[] { 48f, 168f, -92f })
            {
                Prop(PrimitiveType.Cube, "Gantry", new Vector3(0, 6.5f, z), new Vector3(16.5f, 0.26f, 0.26f), metal);
                foreach (var x in new[] { -8.2f, 8.2f })
                    Prop(PrimitiveType.Cube, "GantryPost", new Vector3(x, 3.25f, z), new Vector3(0.24f, 6.5f, 0.24f), metal);
                // Quads face -z, toward approaching traffic.
                var a = CarAssets.Quad(environment, "Sign", Vector3.zero, new Vector2(4.0f, 1.6f), signs[0], Quaternion.identity, 0);
                a.transform.position = new Vector3(-2.6f, 7.45f, z - 0.2f);
                var b = CarAssets.Quad(environment, "Sign", Vector3.zero, new Vector2(3.2f, 1.4f), signs[1], Quaternion.identity, 0);
                b.transform.position = new Vector3(2.9f, 7.35f, z - 0.2f);
            }
        }

        static VolumeProfile PostProfile()
        {
            var path = $"{EnvFolder}/NightPost.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            T Add<T>() where T : VolumeComponent
            {
                var component = profile.Add<T>(true);
                component.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(component, profile);
                return component;
            }

            // Strong, soft and wide: the biggest light-quality signal in the references.
            var bloom = Add<Bloom>();
            bloom.threshold.value = 0.85f;
            bloom.intensity.value = 1.15f;
            bloom.scatter.value = 0.76f;
            bloom.highQualityFiltering.value = true;
            Add<Tonemapping>().mode.value = TonemappingMode.Neutral;
            var grade = Add<ColorAdjustments>();
            grade.postExposure.value = 0.05f;
            grade.contrast.value = 8f;
            var vignette = Add<Vignette>();
            vignette.intensity.value = 0.22f;
            vignette.smoothness.value = 0.45f;
            var lookup = Add<ColorLookup>();
            lookup.contribution.value = 0;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        /// <summary>The traffic takes the models in turn.</summary>
        static void Traffic(IReadOnlyList<GameObject> models)
        {
            var parent = new GameObject("Traffic").transform;
            var paints = new Dictionary<string, Color>
            {
                { "red", new Color(0.50f, 0.012f, 0.016f) }, { "white", new Color(0.55f, 0.56f, 0.58f) },
                { "black", new Color(0.015f, 0.016f, 0.018f) }, { "yellow", new Color(0.55f, 0.32f, 0.008f) },
            };
            // Deliberately lopsided behind the player, so a mirrored mirror would be obvious.
            var places = new (float x, float z, string paint)[]
            {
                (3.6f, 13.5f, "red"), (-3.6f, 25f, "white"), (0f, 43f, "red"), (3.6f, 66f, "black"), (-3.6f, 92f, "yellow"),
                (-3.6f, -13f, "white"), (-3.6f, -34f, "red"), (0f, -27f, "yellow"), (3.6f, -52f, "red"),
            };
            for (var n = 0; n < places.Length; n++)
            {
                var place = places[n];
                var model = models[n % models.Count];
                var car = (GameObject)PrefabUtility.InstantiatePrefab(model);
                car.name = $"Traffic_{model.name}_{place.paint}";
                car.transform.SetParent(parent);
                car.transform.position = new Vector3(place.x, 0, place.z);
                var cluster = car.GetComponent<ClusterDisplay>();
                if (cluster) Object.DestroyImmediate(cluster);
                car.GetComponent<CarAnchors>().ShowInterior(false);
                car.GetComponent<LODGroup>().ForceLOD(1);
                var paint = Materials.TrafficPaint(place.paint, paints[place.paint]);
                foreach (var renderer in car.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.gameObject.layer != ProjectSetup.RoadLayer) renderer.gameObject.layer = 0;
                    var materials = renderer.sharedMaterials;
                    for (var i = 0; i < materials.Length; i++)
                        if (materials[i].name.StartsWith("Paint")) materials[i] = paint;
                    renderer.sharedMaterials = materials;
                }
            }
        }

        public static Rig Build(GameObject carPrefab, IReadOnlyList<GameObject> trafficModels)
        {
            Directory.CreateDirectory(EnvFolder);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            environment = new GameObject("Environment").transform;
            var random = new System.Random(3974);

            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.19f, 0.20f, 0.25f);
            RenderSettings.ambientEquatorColor = new Color(0.26f, 0.21f, 0.155f);
            RenderSettings.ambientGroundColor = new Color(0.075f, 0.064f, 0.052f);

            var globals = new GameObject("NightGlobals").AddComponent<NightGlobals>();
            globals.bakedLight = BakeRoadLight(out var map, out var average);
            globals.bakedLightMap = map;
            globals.bakedLightAverage = average;
            globals.lampRow = new Vector4(LampX, LampHeight);
            globals.cabinLight = new Color(1.05f, 0.87f, 0.66f);
            globals.Apply();

            var road = Prop(PrimitiveType.Quad, "Road", new Vector3(0, 0, 150), new Vector3(15f, 620f, 1),
                Materials.Get("Env_WetRoad", "CarZoom/WetRoad"), new Vector3(90, 0, 0));
            road.layer = ProjectSetup.RoadLayer;
            Barriers();
            Lamps();
            Gantries();
            Skyline(random);
            foreach (var t in environment.GetComponentsInChildren<Transform>())
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ReflectionProbeStatic);

            var rig = new Rig();
            var car = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
            car.name = "Hero";
            car.GetComponent<LODGroup>().ForceLOD(0);
            rig.hero = car.GetComponent<CarAnchors>();
            Traffic(trafficModels);

            var volume = new GameObject("PostProcessing").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = PostProfile();

            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.farClipPlane = 800;
            camera.allowHDR = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Sky;
            var data = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.renderShadows = false;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.dithering = true;
            rig.camera = camera;
            rig.cameraRig = camera.gameObject.AddComponent<CameraRig>();
            rig.cameraRig.car = rig.hero;
            rig.planar = camera.gameObject.AddComponent<PlanarReflection>();
            rig.mirrors = camera.gameObject.AddComponent<MirrorRig>();
            rig.mirrors.car = rig.hero;
            rig.mirrors.cameraRig = rig.cameraRig;
            rig.looks = camera.gameObject.AddComponent<LookSelector>();
            rig.looks.volume = volume;
            var phone = camera.gameObject.AddComponent<PhoneMode>();
            phone.cameraRig = rig.cameraRig;
            phone.planar = rig.planar;
            phone.mirrors = rig.mirrors;
            phone.looks = rig.looks;
            rig.cameraRig.Apply();

            var probe = new GameObject("ReflectionProbe").AddComponent<ReflectionProbe>();
            probe.transform.position = new Vector3(0, 1.05f, 0);
            probe.size = new Vector3(80, 30, 200);
            probe.resolution = 512;
            probe.hdr = true;
            probe.intensity = 3.0f;
            probe.farClipPlane = 600;
            probe.clearFlags = UnityEngine.Rendering.ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = Sky;
            probe.mode = ReflectionProbeMode.Baked;
            return rig;
        }

        public static void BakeProbeAndSave()
        {
            var probe = Object.FindFirstObjectByType<ReflectionProbe>();
            var path = $"{EnvFolder}/NightProbe.exr";
            Shader.SetGlobalFloat("_PlanarValid", 0);
            if (!Lightmapping.BakeReflectionProbe(probe, path))
                throw new System.InvalidOperationException("Reflection probe bake failed");
            AssetDatabase.Refresh();
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
            if (!cube) throw new System.InvalidOperationException("Probe cubemap missing");
            probe.mode = ReflectionProbeMode.Custom;
            probe.customBakedTexture = cube;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cube;
            RenderSettings.reflectionIntensity = 1.8f;
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath);
        }
    }
}
