using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CarGame.Rendering;
using UnityEditor;
using UnityEngine;

namespace CarGame.EditorTools
{
    [Serializable]
    public class CarMeta
    {
        public string name;
        public string vertex_hash;
        public float[] paint;
        public int[] lod_triangles;
        public float[] eye, tail_lamp, head_lamp, indicator_rear, indicator_front;
        /// <summary>Only the player's car has a cockpit and working mirrors; traffic cars are exterior only.</summary>
        public bool interior;
        public MirrorSet mirrors;
        public CarSize dimensions_target;
        public float[] tail_halo;
        public bool tail_bar;
    }

    [Serializable] public class CarSize { public float length, width, height, wheelbase; }

    [Serializable] public class MirrorAnchor { public float[] position, normal; }
    [Serializable] public class MirrorSet { public MirrorAnchor Mirror_L, Mirror_R, Mirror_Rear; }

    /// <summary>Import settings and prefab building for generated cars. Generated files are never edited by hand.</summary>
    public class CarAssets : AssetPostprocessor
    {
        public const string Generated = "Assets/_Game/Art/Cars/Generated";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Generated)) return;
            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1;
            importer.useFileScale = true;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.preserveHierarchy = true;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (Application.isBatchMode) return; // the pipeline builds prefabs explicitly
            foreach (var path in imported.Where(p => p.StartsWith(Generated) && p.EndsWith(".fbx")))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                EditorApplication.delayCall += () => BuildPrefab(name);
            }
        }

        public static CarMeta LoadMeta(string car) =>
            JsonUtility.FromJson<CarMeta>(File.ReadAllText($"{Generated}/{car}.json"));

        public static GameObject BuildPrefab(string car)
        {
            var meta = LoadMeta(car);
            var paint = new Color(meta.paint[0], meta.paint[1], meta.paint[2], 1);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Generated}/{car}.fbx");
            if (!model) throw new InvalidOperationException("Model did not import: " + car);
            var instance = (GameObject)UnityEngine.Object.Instantiate(model);
            instance.name = car;
            try
            {
                foreach (var group in instance.GetComponentsInChildren<LODGroup>(true))
                    UnityEngine.Object.DestroyImmediate(group);

                var transforms = instance.GetComponentsInChildren<Transform>(true);
                foreach (var tire in transforms.Where(t => t.name.StartsWith("Tire_")))
                    tire.SetParent(transforms.First(t => t.name == "Wheel_" + tire.name.Substring(5, 2)), true);

                var levels = new SortedDictionary<int, List<Renderer>>();
                var interior = new[] { new List<Renderer>(), new List<Renderer>() };
                var anchors = instance.AddComponent<CarAnchors>();
                var cluster = meta.interior ? instance.AddComponent<ClusterDisplay>() : null;
                // The player's car owns the "Paint" material; each other model has its own.
                var paintName = meta.interior ? "Paint" : "Paint_" + car;
                foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    renderer.enabled = true;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.sharedMaterials = renderer.sharedMaterials
                        .Select(m => Materials.Car(Regex.Replace(m.name, @"\.\d+$", ""), paint, paintName)).ToArray();
                    renderer.gameObject.layer = ProjectSetup.HeroLayer;
                    var n = renderer.name;
                    var match = Regex.Match(n, @"_LOD(\d)");
                    var level = match.Success ? int.Parse(match.Groups[1].Value) : -1;
                    if (n.StartsWith("Interior_") || n.StartsWith("SteeringWheel_"))
                    {
                        renderer.gameObject.layer = ProjectSetup.InteriorLayer;
                        interior[level].Add(renderer);
                    }
                    else if (n.StartsWith("Screen_") || n == "Mirror_Rear")
                    {
                        renderer.gameObject.layer = ProjectSetup.InteriorLayer;
                        interior[0].Add(renderer);
                        interior[1].Add(renderer);
                        if (n == "Screen_Cluster") cluster.screen = renderer;
                        if (n == "Mirror_Rear") anchors.mirrorRear = renderer;
                    }
                    else if (n == "Mirror_L") anchors.mirrorLeft = renderer;
                    else if (n == "Mirror_R") anchors.mirrorRight = renderer;
                    else
                    {
                        if (level < 0) throw new InvalidOperationException("Unexpected renderer: " + n);
                        if (!levels.ContainsKey(level)) levels[level] = new List<Renderer>();
                        levels[level].Add(renderer);
                    }
                }
                anchors.interiorHigh = interior[0].ToArray();
                anchors.interiorLow = interior[1].ToArray();
                if (meta.interior)
                {
                    anchors.eye = Point(meta.eye);
                    anchors.mirrorLeftPosition = Point(meta.mirrors.Mirror_L.position);
                    anchors.mirrorRightPosition = Point(meta.mirrors.Mirror_R.position);
                }
                anchors.indicatorRear = Point(meta.indicator_rear);
                anchors.indicatorFront = Point(meta.indicator_front);
                anchors.ShowInterior(false);

                var lodGroup = instance.AddComponent<LODGroup>();
                var heights = new[] { 0.35f, 0.12f, 0.01f };
                lodGroup.SetLODs(levels.Values.Select((list, i) => new LOD(heights[i], list.ToArray())).ToArray());
                lodGroup.RecalculateBounds();
                AddGlows(instance.transform, meta);
                AssetDatabase.SaveAssets();
                Directory.CreateDirectory("Assets/_Game/Prefabs");
                return PrefabUtility.SaveAsPrefabAsset(instance, $"Assets/_Game/Prefabs/{car}.prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        static Vector3 Point(float[] p) => new Vector3(p[0], p[1], p[2]);

        public static GameObject Quad(Transform parent, string name, Vector3 position, Vector2 size, Material material,
            Quaternion rotation, int layer)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = new Vector3(size.x, size.y, 1);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>
        /// A quad that CarZoom/Streak lays on the road. It is placed at the light but drawn well away
        /// from it, so its bounds are widened to stop it being culled while still in view.
        /// </summary>
        public static GameObject Streak(Transform parent, Vector3 position, Material material, int layer)
        {
            const string path = "Assets/_Game/Art/Env/Streak.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                mesh = new Mesh
                {
                    name = "Streak",
                    vertices = new[] { new Vector3(-0.5f, 0), new Vector3(0.5f, 0), new Vector3(-0.5f, 0), new Vector3(0.5f, 0) },
                    uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) },
                    triangles = new[] { 0, 2, 1, 1, 2, 3 },
                    bounds = new Bounds(Vector3.zero, new Vector3(40, 24, 240)),
                };
                AssetDatabase.CreateAsset(mesh, path);
            }
            var go = new GameObject("Streak") { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Halos, light pools and contact shadow: the car's lighting, with no real-time lights.</summary>
        static void AddGlows(Transform car, CarMeta meta)
        {
            Vector3 tail = Point(meta.tail_lamp), head = Point(meta.head_lamp);
            var size = meta.dimensions_target;
            var glows = new GameObject("Glows").transform;
            glows.SetParent(car, false);
            var flat = Quaternion.Euler(90, 0, 0);
            var backward = Quaternion.Euler(0, 180, 0);
            var tailHalo = Materials.Glow("Glow_Tail", new Color(0.80f, 0.018f, 0.008f), true, pull: 0.35f, directional: 1);
            var tailBar = Materials.Glow("Glow_TailBar", new Color(0.17f, 0.004f, 0.002f), true, pull: 0.35f, directional: 1);
            var headHalo = Materials.Glow("Glow_Head", new Color(0.62f, 0.73f, 0.90f), true, pull: 0.35f, directional: 1);
            foreach (var side in new[] { -1f, 1f })
            {
                var t = new Vector3(Mathf.Abs(tail.x) * side, tail.y, tail.z);
                var h = new Vector3(Mathf.Abs(head.x) * side, head.y, head.z);
                Quad(glows, "TailHalo", t, new Vector2(meta.tail_halo[0], meta.tail_halo[1]), tailHalo, backward, ProjectSetup.HeroLayer);
                Quad(glows, "HeadHalo", h, new Vector2(0.62f, 0.42f), headHalo, Quaternion.identity, ProjectSetup.HeroLayer);
            }
            // Only a car with a lamp bar across the tail glows between its lamps.
            if (meta.tail_bar)
                Quad(glows, "TailBarHalo", new Vector3(0, tail.y, tail.z - 0.05f), new Vector2(2.3f, 0.45f), tailBar, backward, ProjectSetup.HeroLayer);
            var road = ProjectSetup.RoadLayer;
            var tailStreak = Materials.Streak("Streak_Tail", new Color(1.6f, 0.03f, 0.015f), 0.42f);
            foreach (var side in new[] { -1f, 1f })
                Streak(glows, new Vector3(Mathf.Abs(tail.x) * side, tail.y, tail.z - 0.05f), tailStreak, road);
            Quad(glows, "HeadlightPool", new Vector3(0, 0.012f, 19.5f), new Vector2(9f, 34f),
                Materials.Glow("Pool_Head", new Color(0.085f, 0.095f, 0.11f), false, shape: 2), flat, road);
            Quad(glows, "TailSpill", new Vector3(0, 0.014f, -size.length / 2 - 0.675f), new Vector2(2.3f, 2.0f),
                Materials.Glow("Pool_Tail", new Color(0.055f, 0.001f, 0.001f), false, shape: 1), flat, road);
            Quad(glows, "ContactShadow", new Vector3(0, 0.008f, 0), new Vector2(size.width + 0.53f, size.length + 0.55f),
                Materials.Get("ContactShadow", "CarZoom/BlobShadow"), flat, road);
        }

        /// <summary>Checks that the exporter's axes, scale and pivots arrive intact.</summary>
        public static string CheckImport(string car, GameObject prefab)
        {
            var meta = LoadMeta(car);
            var problems = new List<string>();
            var root = prefab.transform;
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
                if (!t.GetComponentsInParent<Transform>(true).Any(a => a.name == "Glows") && (Quaternion.Angle(t.localRotation, Quaternion.identity) > 0.01f || (t.localScale - Vector3.one).magnitude > 1e-4f))
                    problems.Add($"{t.name}: rotation {t.localEulerAngles} scale {t.localScale}");
            Transform Find(string n) => root.GetComponentsInChildren<Transform>(true).First(t => t.name == n);
            var fl = root.InverseTransformPoint(Find("Wheel_FL").position);
            var rr = root.InverseTransformPoint(Find("Wheel_RR").position);
            // Unity: +Z forward, +X right, so front-left has x < 0 and z > 0.
            if (!(fl.x < 0 && fl.z > 0 && rr.x > 0 && rr.z < 0)) problems.Add($"axes wrong: FL {fl} RR {rr}");
            if (Mathf.Abs(fl.z - rr.z - meta.dimensions_target.wheelbase) > 0.01f || Mathf.Abs(fl.y - 0.33f) > 0.005f) problems.Add($"scale or pivot wrong: FL {fl} RR {rr}");
            foreach (var tire in prefab.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("Tire_")))
                if (tire.transform.localPosition.magnitude > 0.001f) problems.Add($"{tire.name} is off its pivot: {tire.transform.localPosition}");
            var heads = prefab.GetComponentsInChildren<MeshRenderer>(true).First(r => r.name == "Details_LOD0");
            var mesh = heads.GetComponent<MeshFilter>().sharedMesh;
            for (var s = 0; s < mesh.subMeshCount; s++)
            {
                var slot = heads.sharedMaterials[s].name;
                var z = heads.transform.TransformPoint(mesh.GetSubMesh(s).bounds.center).z;
                if (slot == "LampWhiteGlow" && z < 1.5f) problems.Add("headlamps are not at +Z");
                if (slot == "Plate" && z > -1.5f) problems.Add("number plate is not at -Z");
            }
            if (prefab.GetComponentsInChildren<Light>(true).Length != 0) problems.Add("car prefab contains real-time lights");
            if (!meta.interior) return problems.Count == 0 ? "OK" : string.Join("; ", problems);
            var anchors = prefab.GetComponent<CarAnchors>();
            if (!anchors.mirrorRear || !anchors.mirrorLeft || !anchors.mirrorRight) problems.Add("a mirror is missing");
            if (anchors.interiorHigh.Length < 5 || anchors.interiorLow.Length < 5) problems.Add("interior renderers are missing");
            if (!(anchors.eye.x < 0 && anchors.mirrorLeftPosition.x < 0 && anchors.mirrorRightPosition.x > 0)) problems.Add("driver or mirrors on the wrong side");
            var cabin = prefab.GetComponentsInChildren<MeshFilter>(true).First(f => f.name == "Interior_LOD0").sharedMesh;
            if (cabin.colors.Length != cabin.vertexCount) problems.Add("interior has no baked vertex colours");
            return problems.Count == 0 ? "OK" : string.Join("; ", problems);
        }
    }
}
