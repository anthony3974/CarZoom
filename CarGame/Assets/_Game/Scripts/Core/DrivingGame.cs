using System.Collections.Generic;
using CarGame.Rendering;
using CarGame.Road;
using CarGame.Traffic;
using CarGame.UI;
using CarGame.Vehicle;
using UnityEngine;

namespace CarGame.Core
{
    /// <summary>
    /// The peaceful drive: reads the controls, runs the driving logic in fixed steps and draws the
    /// result on the looping road. The player stays within one stretch of scenery; traffic is drawn
    /// relative to the player. It opens on the start screen, where the car drives itself.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class DrivingGame : MonoBehaviour
    {
        public CameraRig cameraRig;
        public LookSelector looks;
        public PhoneMode phone;
        public DriveHud hud;
        public Transform environment, trafficCars;

        /// <summary>Drives in place of the player, for automated checks.</summary>
        public System.Func<DriveWorld, DriveControls> autopilot;
        public DriveWorld World { get; private set; }
        public DriveControls LastControls { get; private set; }
        public GameMenu Menu { get; private set; }
        public bool Paused => Menu && Menu.Current == GameMenu.Page.Pause;
        /// <summary>The mode being played.</summary>
        public GameMode Mode => Menu ? Menu.Mode : GameMode.Arcade;

        static readonly int TravelId = Shader.PropertyToID("_RoadTravel");
        // The road shaders are at their moving look from this many metres a frame. Staying there at
        // every speed keeps the surface the same where the scenery repeats, with nothing switching.
        const float MovingTravel = 0.12f;

        CarView hero;
        readonly List<CarView> traffic = new List<CarView>();
        ClusterDisplay cluster;
        Transform probe;
        bool phoneTier;
        float accumulator, clock;
        double drawnS;

        void Start()
        {
            phoneTier = Application.isMobilePlatform || (phone && phone.forcePhone);
            RoadLoop.Build(environment, phoneTier);
            World = new DriveWorld(DriveWorld.TrafficCount, System.Environment.TickCount);
            hud.touchControls |= phone && phone.forcePhone;

            hero = new CarView(cameraRig.car.transform);
            // The phone tier picks its own detail afterwards.
            hero.Detail(0);
            cluster = cameraRig.car.GetComponent<ClusterDisplay>();

            // The scene holds a mix of models and colours; more are copies of them, taken in turn.
            var originals = new List<Transform>();
            foreach (Transform car in trafficCars) originals.Add(car);
            for (var i = 0; i < World.traffic.Length; i++)
            {
                var car = i < originals.Count ? originals[i] : Instantiate(originals[i % originals.Count], trafficCars);
                traffic.Add(new CarView(car));
            }
            for (var i = World.traffic.Length; i < originals.Count; i++) originals[i].gameObject.SetActive(false);

            var found = FindFirstObjectByType<ReflectionProbe>();
            if (found) probe = found.transform;
            cameraRig.following = true;
            Menu = gameObject.AddComponent<GameMenu>();
            Menu.Show(GameMenu.Page.Title);
            ShowMenu();
            drawnS = World.player.s;
            Draw(0, 0);
        }

        void OnDisable() => Shader.SetGlobalFloat(TravelId, 0);

        void OnApplicationPause(bool away)
        {
            if (away) accumulator = 0;
        }

        void Update()
        {
            var controls = new DriveControls();
            bool camera = false, look = false;
            // A menu has the input to itself.
            if (Menu.Open) Menu.Read();
            else
            {
                controls = hud.Read(out camera, out look, out var pause);
                if (pause) Menu.Show(GameMenu.Page.Pause);
            }
            if (camera) cameraRig.mode = cameraRig.mode == CameraMode.Chase ? CameraMode.Cockpit : CameraMode.Chase;
            if (look && looks.presets.Length > 0) looks.Apply((looks.selected + 1) % looks.presets.Length);
            hud.showSpeed = cameraRig.mode == CameraMode.Chase;
            ShowMenu();
            if (Paused)
            {
                cameraRig.shake = 0;
                return;
            }

            // A long hitch should not throw the cars down the road.
            var step = Mathf.Min(Time.deltaTime, 0.1f);
            clock += step;
            accumulator += step;
            while (accumulator >= DriveWorld.StepTime)
            {
                if (Menu.OnStartScreen) controls = TitleDriver.Drive(World);
                else if (autopilot != null) controls = autopilot(World);
                World.Step(controls);
                accumulator -= DriveWorld.StepTime;
            }
            LastControls = controls;
            Draw(accumulator / DriveWorld.StepTime, step);
        }

        /// <summary>The driving display makes way for a menu, and the camera circles the car on the start screen.</summary>
        void ShowMenu()
        {
            hud.enabled = !Menu.Open;
            cameraRig.showcase = Menu.OnStartScreen;
        }

        /// <summary>Puts everything where it is, part way between the last two steps.</summary>
        void Draw(float blend, float step)
        {
            var player = World.player;
            var s = player.previousS + (player.s - player.previousS) * blend;
            var x = Mathf.Lerp(player.previousX, player.x, blend);
            var z = RoadLoop.Wrap(s);
            hero.Place(x, z, Heading(player.vx, player.v), (float)(s - drawnS), player.wheel);

            var blink = Mathf.Repeat(clock, 0.7f) < 0.4f;
            for (var i = 0; i < traffic.Count; i++)
            {
                TrafficCar car = World.traffic[i];
                var along = (float)(car.previousS + (car.s - car.previousS) * blend - s);
                var view = traffic[i];
                view.Place(Mathf.Lerp(car.previousX, car.x, blend), z + along,
                    Heading(car.vx + car.shove * 0.3f, car.v) + car.twist, car.v * step);
                view.Indicate(car.Indicator, blink);
                var near = phoneTier ? along > -20 && along < 28 : along > -35 && along < 60;
                view.Detail(near ? 1 : 2);
            }

            cameraRig.followX = step > 0 ? Mathf.Lerp(cameraRig.followX, x * 0.94f, 1 - Mathf.Exp(-step / 0.12f)) : x * 0.94f;
            cameraRig.speed = player.v / PlayerCar.TopSpeed;
            cameraRig.shake = Mathf.Max(cameraRig.shake * Mathf.Exp(-step / 0.16f), Mathf.Clamp01(World.TakeImpact() / 14));
            if (probe) probe.position = new Vector3(probe.position.x, probe.position.y, z);

            // Metres per frame at 60 frames a second.
            Shader.SetGlobalFloat(TravelId, Mathf.Max(player.v / 60, MovingTravel));
            hud.speed = Mathf.RoundToInt(player.v * 3.6f);
            if (cluster)
            {
                cluster.speed = hud.speed;
                cluster.gear = player.gear;
                cluster.revs = player.revs;
            }
            drawnS = s;
        }

        /// <summary>The way a car points, from how fast it moves sideways and forward.</summary>
        static float Heading(float sideways, float forward) =>
            Mathf.Clamp(Mathf.Atan2(sideways, Mathf.Max(forward, 9)) * Mathf.Rad2Deg * 0.85f, -14, 14);
    }
}
