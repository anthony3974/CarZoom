using CarGame.Core;
using CarGame.Rendering;
using CarGame.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CarGame.EditorTools
{
    /// <summary>
    /// The playable scene: the night test scene with the game added and indicators on the traffic.
    /// Unity -batchmode -quit -executeMethod CarGame.EditorTools.DriveScene.Build
    /// </summary>
    public static class DriveScene
    {
        public const string ScenePath = "Assets/_Game/Scenes/Drive_Night.unity";

        public static void Build()
        {
            var scene = EditorSceneManager.OpenScene(NightScene.ScenePath);
            var rig = Object.FindFirstObjectByType<CameraRig>();
            var game = rig.gameObject.AddComponent<DrivingGame>();
            game.cameraRig = rig;
            game.looks = rig.GetComponent<LookSelector>();
            game.phone = rig.GetComponent<PhoneMode>();
            game.hud = rig.gameObject.AddComponent<DriveHud>();
            game.environment = GameObject.Find("Environment").transform;
            game.trafficCars = GameObject.Find("Traffic").transform;
            if (!game.looks || !game.phone || game.trafficCars.childCount == 0 || game.looks.presets.Length == 0)
                throw new System.InvalidOperationException("The night scene is incomplete: run the render pipeline first");

            var amber = Materials.Glow("Glow_Indicator", new Color(3.2f, 1.25f, 0.04f), true, pull: 0.45f, directional: 1);
            foreach (Transform car in game.trafficCars)
            {
                var lamps = car.GetComponent<CarAnchors>();
                Indicator(car, "IndicatorLeft", -1, lamps, amber);
                Indicator(car, "IndicatorRight", 1, lamps, amber);
            }
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new System.InvalidOperationException("Could not save " + ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("DRIVE SCENE OK");
        }

        /// <summary>A rear and a front amber glow on one side, switched together.</summary>
        static void Indicator(Transform car, string name, float side, CarAnchors lamps, Material material)
        {
            var group = new GameObject(name).transform;
            group.SetParent(car, false);
            Vector3 rear = lamps.indicatorRear, front = lamps.indicatorFront;
            CarAssets.Quad(group, "Rear", new Vector3(side * rear.x, rear.y, rear.z), new Vector2(0.75f, 0.55f), material,
                Quaternion.Euler(0, 180, 0), 0);
            CarAssets.Quad(group, "Front", new Vector3(side * front.x, front.y, front.z), new Vector2(0.55f, 0.4f), material,
                Quaternion.identity, 0);
            group.gameObject.SetActive(false);
        }
    }
}
