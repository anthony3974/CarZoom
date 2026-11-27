using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarGame.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Renders the passing-lights clip: the saved night scene with every car driving down the road,
    /// both cameras, as numbered PNGs. The scene is changed in memory only and never saved.
    /// The game uses one fixed reflection probe; here it is re-baked at the car for every frame, so
    /// that lamps travel across the paint. The in-game version of that is Phase 2 work.
    /// Unity -batchmode -quit -executeMethod CarGame.EditorTools.Clip.Run -clipOut DIR [-clipFrames N] [-clipStep N]
    /// </summary>
    public static class Clip
    {
        const int Width = 1920, Height = 1080, Rate = 60, Seconds = 10;
        const float Speed = 128 / 3.6f;  // the cluster reads 128 km/h
        const float Shift = 420;         // three lamp patterns, so copied lamps line up
        const float WheelRadius = 0.33f;
        const string TempFolder = "Assets/_ClipTemp";

        public static void Run()
        {
            var output = Argument("-clipOut", null) ?? throw new System.ArgumentException("-clipOut DIR is required");
            var count = int.Parse(Argument("-clipFrames", (Rate * Seconds).ToString()));
            var step = int.Parse(Argument("-clipStep", "1"));
            foreach (var mode in new[] { "chase", "cockpit" }) Directory.CreateDirectory(Path.Combine(output, mode));
            Directory.CreateDirectory(TempFolder);
            ShaderUtil.allowAsyncCompilation = false;
            Pipeline.ConfigureQuality();
            EditorSceneManager.OpenScene(NightScene.ScenePath);

            var camera = Camera.main;
            var rig = new NightScene.Rig
            {
                camera = camera,
                cameraRig = camera.GetComponent<CameraRig>(),
                planar = camera.GetComponent<PlanarReflection>(),
                mirrors = camera.GetComponent<MirrorRig>(),
                looks = camera.GetComponent<LookSelector>(),
            };
            rig.hero = rig.cameraRig.car;
            rig.planar.renderEveryFrame = false;
            rig.mirrors.renderEveryFrame = false;
            rig.hero.GetComponent<ClusterDisplay>().Redraw();
            rig.hero.GetComponent<LODGroup>().ForceLOD(0);

            ExtendRoad(GameObject.Find("Environment").transform);

            var cars = new List<(Transform car, Vector3 start, float speed)> { (rig.hero.transform, rig.hero.transform.position, Speed) };
            foreach (Transform car in GameObject.Find("Traffic").transform)
            {
                car.GetComponent<LODGroup>().ForceLOD(1);
                // One speed per lane, so cars in a lane never close on each other.
                var x = car.position.x;
                var relative = x > 1 ? -3f : x < -1 ? -4f : 0f;
                cars.Add((car, car.position, Speed + relative));
            }
            var wheels = cars.Select(c => c.car.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name.StartsWith("Wheel_")).ToArray()).ToArray();

            var probe = Object.FindFirstObjectByType<ReflectionProbe>();
            var height = probe.transform.position.y;
            Pipeline.SetSize(Width, Height);
            Shader.SetGlobalFloat("_RoadTravel", Speed / Rate);

            for (var frame = 0; frame < count; frame += step)
            {
                var time = frame / (float)Rate;
                for (var i = 0; i < cars.Count; i++)
                {
                    var (car, start, speed) = cars[i];
                    car.position = start + Vector3.forward * (speed * time);
                    var angle = speed * time / WheelRadius * Mathf.Rad2Deg;
                    foreach (var wheel in wheels[i]) wheel.localRotation = Quaternion.Euler(angle % 360, 0, 0);
                }
                Physics.SyncTransforms();
                BakeProbe(probe, new Vector3(0, height, rig.hero.transform.position.z), $"{TempFolder}/probe{frame % 2}.exr");

                foreach (var mode in new[] { CameraMode.Chase, CameraMode.Cockpit })
                {
                    rig.cameraRig.mode = mode;
                    camera.aspect = (float)Width / Height;
                    rig.cameraRig.Apply();
                    rig.looks.Apply(LookSelector.DefaultLook);
                    Pipeline.Shoot(rig);
                    Pipeline.Save(Path.Combine(output, mode.ToString().ToLowerInvariant(), $"{frame / step:0000}.png"));
                }
                if (frame / step % 60 == 0) Debug.Log($"CLIP frame {frame}/{count}");
            }
            rig.mirrors.enabled = false;
            Shader.SetGlobalFloat("_RoadTravel", 0);
            AssetDatabase.DeleteAsset(TempFolder);
            Debug.Log("CLIP OK " + output);
        }

        static string Argument(string key, string fallback)
        {
            var args = System.Environment.GetCommandLineArgs();
            var i = System.Array.IndexOf(args, key);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        static void BakeProbe(ReflectionProbe probe, Vector3 position, string path)
        {
            probe.transform.position = position;
            probe.mode = ReflectionProbeMode.Baked;
            RenderSettings.customReflectionTexture = null;
            Shader.SetGlobalFloat("_PlanarValid", 0);
            if (!Lightmapping.BakeReflectionProbe(probe, path)) throw new System.InvalidOperationException("Probe bake failed");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
            if (!cube) throw new System.InvalidOperationException("Probe cubemap missing: " + path);
            probe.mode = ReflectionProbeMode.Custom;
            probe.customBakedTexture = cube;
            RenderSettings.customReflectionTexture = cube;
        }

        /// <summary>The scene ends about 400 m ahead; the car covers 356 m, so repeat it further on.</summary>
        static void ExtendRoad(Transform environment)
        {
            foreach (var item in environment.Cast<Transform>().ToArray())
            {
                var p = item.position;
                if (item.name == "Road" || item.name.StartsWith("Parapet") || item.name == "Verge")
                {
                    item.position = p + Vector3.forward * (Shift / 2);
                    // The road is a quad laid flat, so its length is the local y axis.
                    var scale = item.localScale;
                    if (item.name == "Road") scale.y += Shift; else scale.z += Shift;
                    item.localScale = scale;
                    continue;
                }
                if (item.name == "FarDot") { item.position = p + Vector3.forward * Shift; continue; }
                var from = item.name switch
                {
                    "Building" => 350f, "Gantry" or "GantryPost" or "Sign" => 200f, "Reflector" => 300f, _ => 413f
                };
                if (p.z + Shift <= from) continue;
                var copy = Object.Instantiate(item.gameObject, environment);
                copy.name = item.name;
                copy.transform.position = p + Vector3.forward * Shift;
            }
        }
    }
}
