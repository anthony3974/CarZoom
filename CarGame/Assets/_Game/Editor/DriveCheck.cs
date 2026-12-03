using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarGame.Core;
using CarGame.Rendering;
using CarGame.Sound;
using CarGame.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Plays the driving scene with no window. It checks the start screen, has a scripted driver weave
    /// through traffic in both cameras, then presses the real controls through the input system. Pictures are rendered
    /// off screen, so they do not include the on-screen controls. Writes a report, then quits.
    /// Unity -batchmode (without -quit or -nographics) -projectPath P
    /// -executeMethod CarGame.EditorTools.DriveCheck.Run -checkOut DIR [-phone]
    /// </summary>
    public static class DriveCheck
    {
        const double Timeout = 300;
        static readonly List<string> errors = new List<string>();
        static readonly List<string> lines = new List<string>();
        static string output;
        static double started;
        static int lastFrame = -1;
        static bool failed, phoneRun, optionsEnabled, done;
        static Dictionary<string, float> bestsBefore;
        static EnterPlayModeOptions options;
        static InputSettings.EditorInputBehaviorInPlayMode inputBehaviour;
        static InputSettings.BackgroundBehavior background;
        static IEnumerator script;

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            output = args[Array.IndexOf(args, "-checkOut") + 1];
            phoneRun = args.Contains("-phone");
            Directory.CreateDirectory(output);
            if (!Application.isBatchMode) throw new InvalidOperationException("Run this check with -batchmode");
            ShaderUtil.allowAsyncCompilation = false;
            // The check starts without best scores and puts the real ones back afterwards.
            bestsBefore = GameMode.All.Where(m => m.record != null).ToDictionary(m => m.record.key, m => m.record.Best);
            foreach (var key in bestsBefore.Keys) PlayerPrefs.DeleteKey(key);
            EditorSceneManager.OpenScene(DriveScene.ScenePath);
            // Not saved: the phone tier and touch controls.
            if (phoneRun) Object.FindFirstObjectByType<PhoneMode>().forcePhone = true;
            else Pipeline.ConfigureQuality();
            optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            options = EditorSettings.enterPlayModeOptions;
            // Keep this script's state across the switch into play mode.
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            // Pressed keys must arrive even if the editor window is not in front.
            inputBehaviour = InputSystem.settings.editorInputBehaviorInPlayMode;
            background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.logMessageReceived += OnLog;
            started = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message + "\n" + stack);
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup - started > Timeout) { Finish("timed out"); return; }
            if (!EditorApplication.isPlaying)
            {
                if (script != null) Finish("left play mode early");
                return;
            }
            EditorApplication.QueuePlayerLoopUpdate();
            if (Time.frameCount == lastFrame || Time.frameCount < 3) return;
            lastFrame = Time.frameCount;
            script ??= Script();
            try
            {
                if (!script.MoveNext()) Finish("completed");
            }
            catch (Exception e)
            {
                errors.Add(e.ToString());
                Finish("failed");
            }
        }

        static void Check(string name, bool ok, string detail)
        {
            lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}");
            failed |= !ok;
        }

        static IEnumerator Wait(float seconds, Action each = null)
        {
            var until = Time.time + seconds;
            while (Time.time < until)
            {
                each?.Invoke();
                yield return null;
            }
        }

        // The S23 Ultra's shape and render scale, or 4K.
        static int Width => phoneRun ? 2470 : 3840;
        static int Height => phoneRun ? 1152 : 2160;
        static RenderTexture target;
        static Texture2D image, dot;

        /// <summary>Draws a whole frame off screen and waits for the graphics card to finish it.</summary>
        static void Render(DrivingGame game)
        {
            if (!target)
            {
                target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                dot = new Texture2D(1, 1, TextureFormat.RGB24, false);
            }
            var rig = game.cameraRig;
            var camera = rig.GetComponent<Camera>();
            camera.aspect = (float)Width / Height;
            if (rig.mode == CameraMode.Cockpit && !phoneRun) rig.GetComponent<MirrorRig>().RenderAll();
            if (phoneRun) Shader.SetGlobalFloat("_PlanarValid", 0);
            else rig.GetComponent<PlanarReflection>().Render(camera, Width, Height);
            VolumeManager.instance.Update(camera.transform, camera.GetComponent<UniversalAdditionalCameraData>().volumeLayerMask);
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture.active = target;
            dot.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            RenderTexture.active = null;
        }

        static Color32[] Shot(DrivingGame game, string name)
        {
            Render(game);
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
            return image.GetPixels32();
        }

        /// <summary>Time to draw a frame at full size, processor and graphics card one after the other.</summary>
        static string Cost(DrivingGame game)
        {
            for (var i = 0; i < 20; i++) Render(game);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            const int frames = 120;
            for (var i = 0; i < frames; i++) Render(game);
            return $"{watch.Elapsed.TotalMilliseconds / frames:F1} ms a frame drawn off screen at {Width}x{Height}";
        }

        static IEnumerator Script()
        {
            var game = Object.FindFirstObjectByType<DrivingGame>();
            var rig = game.cameraRig;
            var menus = phoneRun ? TouchMenus(game) : KeyMenus(game);
            var title = TitleScreen(game);
            while (title.MoveNext()) yield return null;
            // The first run through the menus stops once the game is being played.
            while (menus.MoveNext() && menus.Current == null) yield return null;
            game.autopilot = TrafficMeasure.Weaver;
            var begin = game.World.player.s;
            var sound = game.GetComponent<CarAudio>();
            var heard = new Heard { world = game.World, hits = game.World.hits, crashes = sound.Crashes, whooshes = sound.Whooshes };

            foreach (var mode in new[] { CameraMode.Chase, CameraMode.Cockpit })
            {
                rig.mode = mode;
                var label = mode.ToString().ToLowerInvariant();
                var shots = 0;
                var signalled = false;
                var bumped = false;
                var hits = game.World.hits;
                var from = Time.time;
                var w = Wait(30);
                while (w.MoveNext())
                {
                    var t = Time.time - from;
                    heard.Sample(sound, game.World.player.v);
                    if (t > 3 + shots * 6 && shots < 5)
                    {
                        Shot(game, $"{label}_{shots++}");
                    }
                    if (!signalled && game.World.traffic.Any(c => c.Indicator != 0 && c.s - game.World.player.s > 6 && c.s - game.World.player.s < 35))
                    {
                        signalled = true;
                        Shot(game, label + "_indicator");
                    }
                    else if (!bumped && game.World.hits > hits)
                    {
                        bumped = true;
                        Shot(game, label + "_bump");
                    }
                    yield return null;
                }
                lines.Add($"INFO  {label}: {Cost(game)}, bumps {game.World.hits - hits}");
            }
            Sounds(game, sound, heard);
            var travelled = game.World.player.s - begin;
            Check("the scripted driver gets along the road", travelled > 1500, $"{travelled:F0} m in a minute");
            var placed = true;
            var cars = game.trafficCars.Cast<Transform>().Where(t => t.gameObject.activeSelf).ToArray();
            foreach (var car in cars) placed &= Mathf.Abs(car.position.x) <= RoadModel.Limit + 0.05f && Mathf.Abs(car.position.y) < 0.01f;
            Check("traffic is on the road", placed && cars.Length == DriveWorld.TrafficCount, $"{cars.Length} cars");

            rig.mode = CameraMode.Chase;
            game.autopilot = null;
            var controls = phoneRun ? Touches(game) : Keys(game);
            while (controls.MoveNext()) yield return null;
            while (menus.MoveNext()) yield return null;
            var seam = Seam(game);
            while (seam.MoveNext()) yield return null;
            var scored = ScoredRuns(game);
            while (scored.MoveNext()) yield return null;
        }

        /// <summary>What the sound did over a drive: how far the engine and wind moved with the speed.</summary>
        class Heard
        {
            public DriveWorld world;
            public int hits, crashes, whooshes;
            public float slowPitch = 99, fastPitch, slowWind = 99, fastWind, fastSpeed, slowSpeed = 99, loudest, lowest = 99, highest;

            public void Sample(CarAudio sound, float speed)
            {
                lowest = Mathf.Min(lowest, sound.EnginePitch);
                highest = Mathf.Max(highest, sound.EnginePitch);
                loudest = Mathf.Max(loudest, sound.EngineVolume + sound.WindVolume + sound.TyreVolume);
                if (speed < slowSpeed) { slowSpeed = speed; slowPitch = sound.EnginePitch; slowWind = sound.WindVolume; }
                if (speed > fastSpeed) { fastSpeed = speed; fastPitch = sound.EnginePitch; fastWind = sound.WindVolume; }
            }
        }

        /// <summary>
        /// The sound is made up in code, so the checks are on its numbers: every clip is clean and loops
        /// without a click, the engine and the wind rise with the speed, passes and bumps are each heard.
        /// The clips are also written out as .wav files, to listen to.
        /// </summary>
        static void Sounds(DrivingGame game, CarAudio sound, Heard heard)
        {
            Check("there is a listener for the sound", Object.FindFirstObjectByType<AudioListener>() != null, "");
            var folder = Path.Combine(output, "sounds");
            Directory.CreateDirectory(folder);
            var clean = true;
            var report = "";
            foreach (var (clip, loops) in sound.Clips())
            {
                var data = new float[clip.samples];
                clip.GetData(data, 0);
                var peak = data.Max(d => Mathf.Abs(d));
                var rms = Mathf.Sqrt(data.Sum(d => d * d) / data.Length);
                var seam = Mathf.Abs(data[0] - data[data.Length - 1]);
                // Neighbouring samples of a smooth loop are close: a seam is judged against the loop's own steps.
                var step = 0f;
                for (var i = 1; i < data.Length; i++) step = Mathf.Max(step, Mathf.Abs(data[i] - data[i - 1]));
                var ok = !data.Any(d => float.IsNaN(d) || float.IsInfinity(d)) && peak <= 1 && peak > 0.05f && rms > 0.01f &&
                         (!loops || seam <= Mathf.Max(0.15f, step * 1.2f));
                clean &= ok;
                if (!ok) report += $" {clip.name} (peak {peak:F2}, rms {rms:F3}, seam {seam:F2})";
                WriteWave(Path.Combine(folder, clip.name + ".wav"), data);
            }
            Check("every sound is clean and the loops have no seam", clean, report.Length == 0 ? "all clips" : report);
            // Six gears: the note climbs through each and drops back at the change, so the speed alone does not set it.
            Check("the engine's note sweeps the range of the revs", heard.lowest >= 0.9f && heard.highest <= 3.2f && heard.highest > 2.3f && heard.highest > heard.lowest * 1.4f,
                $"pitch {heard.lowest:F2} to {heard.highest:F2}; {heard.slowPitch:F2} at {heard.slowSpeed * 3.6f:F0} km/h, {heard.fastPitch:F2} at {heard.fastSpeed * 3.6f:F0} km/h");
            Check("the wind rises with the speed", heard.fastWind > heard.slowWind * 1.5f && heard.fastWind > 0.1f,
                $"{heard.slowWind:F2} then {heard.fastWind:F2}");
            Check("the whole mix stays clear of clipping", heard.loudest < 1.2f, $"{heard.loudest:F2}");
            Check("passing cars are heard", sound.Whooshes - heard.whooshes >= 3, $"{sound.Whooshes - heard.whooshes} passes");
            var bumps = game.World == heard.world ? game.World.hits - heard.hits : -1;
            Check("every bump is heard", bumps >= 0 && sound.Crashes - heard.crashes == bumps, $"{sound.Crashes - heard.crashes} crashes for {bumps} bumps");
        }

        static void WriteWave(string path, float[] data)
        {
            using var file = new BinaryWriter(File.Create(path));
            file.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            file.Write(36 + data.Length * 2);
            file.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            file.Write(16);
            file.Write((short)1);
            file.Write((short)1);
            file.Write(Synth.Rate);
            file.Write(Synth.Rate * 2);
            file.Write((short)2);
            file.Write((short)16);
            file.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            file.Write(data.Length * 2);
            foreach (var sample in data) file.Write((short)(Mathf.Clamp(sample, -1, 1) * 32767));
        }

        /// <summary>
        /// Two pictures a centimetre apart on either side of the point where the scenery repeats
        /// must be all but identical.
        /// </summary>
        static IEnumerator Seam(DrivingGame game)
        {
            var player = game.World.player;
            var join = (Math.Floor(player.s / Road.RoadLoop.Period) + 2) * Road.RoadLoop.Period;
            var pictures = new List<Color32[]>();
            foreach (var mode in new[] { CameraMode.Chase, CameraMode.Cockpit })
            {
                game.cameraRig.mode = mode;
                pictures.Clear();
                foreach (var offset in new[] { -0.005, 0.005 })
                {
                    // Long enough for the trailing chase camera to settle.
                    var settle = Time.time + 1.5f;
                    while (Time.time < settle)
                    {
                        player.s = player.previousS = join + offset;
                        player.v = player.vx = 0;
                        player.x = player.previousX = 0;
                        game.cameraRig.shake = 0;
                        ClearRoad(game);
                        yield return null;
                    }
                    pictures.Add(Shot(game, $"seam_{mode.ToString().ToLowerInvariant()}_{pictures.Count}"));
                }
                double sum = 0;
                var changed = 0;
                for (var i = 0; i < pictures[0].Length; i++)
                {
                    var a = pictures[0][i];
                    var b = pictures[1][i];
                    var d = Math.Max(Math.Abs(a.r - b.r), Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b)));
                    sum += d;
                    if (d > 24) changed++;
                }
                var share = changed / (double)pictures[0].Length;
                Check($"no jump where the road repeats, {mode.ToString().ToLowerInvariant()}", share < 0.01,
                    $"{share:P2} of pixels changed noticeably, mean difference {sum / pictures[0].Length:F2} of 255");
            }
        }

        /// <summary>Clears the road around the player so that pedals can be measured without bumps.</summary>
        /// <summary>
        /// The scored modes from the mode screen: countdown, pause, retry, endings, best scores and
        /// the way out. Menus are tapped and the car is driven by script. For Time attack it is jumped
        /// to just short of the line; hits are made by putting a car on it or it on a barrier.
        /// </summary>
        static IEnumerator ScoredRuns(DrivingGame game)
        {
            var screen = InputSystem.AddDevice<Touchscreen>();
            var id = 2000;
            IEnumerator Tap(string label)
            {
                var at = game.Menu.Centre(label);
                if (at == null) throw new InvalidOperationException($"No {label} button on {game.Menu.Current}");
                id++;
                InputSystem.QueueStateEvent(screen, new TouchState
                    { touchId = id, phase = UnityEngine.InputSystem.TouchPhase.Began, position = at.Value });
                for (var i = 0; i < 3; i++) yield return null;
                InputSystem.QueueStateEvent(screen, new TouchState
                    { touchId = id, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = at.Value });
                for (var i = 0; i < 3; i++) yield return null;
            }
            IEnumerator Go()
            {
                while (game.Run.Waiting > 0) yield return null;
            }
            // Moves the whole road along, so that the traffic stays as it is around the player.
            void Jump(double metres)
            {
                var world = game.World;
                world.player.s += metres;
                world.player.previousS += metres;
                foreach (var car in world.traffic)
                {
                    car.s += metres;
                    car.previousS += metres;
                }
                foreach (var row in world.rows) row.s += metres;
            }

            game.autopilot = _ => new Vehicle.DriveControls { brake = 1 };
            game.Menu.Show(GameMenu.Page.Pause);
            foreach (var label in new[] { "MAIN MENU", "PLAY", "TIME ATTACK" })
            {
                var tap = Tap(label);
                while (tap.MoveNext()) yield return null;
            }
            Check("TIME ATTACK starts a fresh run", game.Mode == GameMode.TimeAttack && !game.Menu.Open && game.Run != null &&
                game.Run.Waiting > 2 && game.Run.Time == 0 && game.World.player.s < 100, $"{game.Mode.name}, {game.Menu.Current}");
            var wait = Wait(1.5f);
            while (wait.MoveNext()) yield return null;
            Check("the car drives itself through the countdown", game.World.player.v > 18 && !game.BrakeLightsOn &&
                game.Run.Time == 0, $"{game.World.player.v * 3.6f:F0} km/h with the brake held");
            var go = Go();
            while (go.MoveNext()) yield return null;
            var speed = game.World.player.v;
            wait = Wait(1);
            while (wait.MoveNext()) yield return null;
            Check("after the countdown the player drives and the clock runs", game.World.player.v < speed - 5 &&
                game.BrakeLightsOn && game.Run.Time > 0.8 && game.Run.Time < 1.3 && ((TimeAttack)game.Run).ToGo < TimeAttack.Distance,
                $"{game.Run.Time:F2} s, {((TimeAttack)game.Run).ToGo:F0} m to go");

            game.Menu.Show(GameMenu.Page.Pause);
            yield return null;
            var clock = game.Run.Time;
            wait = Wait(1);
            while (wait.MoveNext()) yield return null;
            Check("pause stops the clock", game.Run.Time - clock < 0.001, $"{game.Run.Time - clock:F3} s passed");
            var old = game.Run;
            var step = Tap("RETRY");
            while (step.MoveNext()) yield return null;
            Check("RETRY in the pause menu starts over", game.Run != old && game.Run.Waiting > 2 && game.Run.Time == 0 &&
                !game.Menu.Open, $"{game.Menu.Current}");

            var first = 0f;
            foreach (var late in new[] { 0.5f, 2.5f })
            {
                game.autopilot = _ => new Vehicle.DriveControls { throttle = 1 };
                go = Go();
                while (go.MoveNext()) yield return null;
                wait = Wait(late);
                while (wait.MoveNext()) yield return null;
                Jump(((TimeAttack)game.Run).ToGo - 40);
                var run = game.Run;
                var started = Time.time;
                while (!run.Finished && Time.time - started < 10) yield return null;
                var time = (float)run.Time;
                var past = game.World.player.s;
                Check("crossing the line shows the results", run.Finished && game.Menu.Current == GameMenu.Page.Results &&
                    game.Menu.Report.Contains(TimeAttack.Format(time)), game.Menu.Report);
                // A press straight away is a leftover from driving.
                step = Tap("RETRY");
                while (step.MoveNext()) yield return null;
                Check("the results ignore a press at once", game.Menu.Current == GameMenu.Page.Results, $"{game.Menu.Current}");
                wait = Wait(1);
                while (wait.MoveNext()) yield return null;
                Check("the road stands still behind the results", Math.Abs(game.World.player.s - past) < 0.01 &&
                    Math.Abs(run.Time - time) < 0.001, $"moved {game.World.player.s - past:F2} m");
                if (first == 0)
                {
                    first = time;
                    Check("the first time is the best", Mathf.Abs(GameMode.TimeAttack.record.Best - time) < 0.001f &&
                        game.Menu.Report.Contains("NEW BEST"), game.Menu.Report);
                    step = Tap("RETRY");
                    while (step.MoveNext()) yield return null;
                    Check("RETRY on the results starts over", game.Run != run && game.Run.Time == 0 && !game.Menu.Open,
                        $"{game.Menu.Current}");
                }
                else
                    Check("a slower time leaves the best", time > first && Mathf.Abs(GameMode.TimeAttack.record.Best - first) < 0.001f &&
                        game.Menu.Report.Contains("Best " + TimeAttack.Format(first)), game.Menu.Report);
            }
            Check("times are written as minutes and seconds", TimeAttack.Format(62.456) == "1:02.45", TimeAttack.Format(62.456));
            step = Tap("MAIN MENU");
            while (step.MoveNext()) yield return null;
            Check("MAIN MENU from the results clears the road", game.Menu.Current == GameMenu.Page.Title && game.Run == null &&
                game.World.player.s < 100, $"{game.Menu.Current}, {game.World.player.s:F0} m");
            foreach (var label in new[] { "PLAY", "ARCADE" })
            {
                step = Tap(label);
                while (step.MoveNext()) yield return null;
            }
            Check("Arcade has no clock", game.Mode == GameMode.Arcade && game.Run == null && !game.Menu.Open, game.Mode.name);

            IEnumerator Choose(params string[] labels)
            {
                foreach (var label in labels)
                {
                    var tap = Tap(label);
                    while (tap.MoveNext()) yield return null;
                }
            }
            // Drives on with the traffic kept out of the way.
            IEnumerator Clear(float seconds, Action each = null)
            {
                var clear = Wait(seconds, () =>
                {
                    ClearRoad(game);
                    each?.Invoke();
                });
                while (clear.MoveNext()) yield return null;
            }
            // Puts a car on the player's and gives the game a few steps to notice.
            IEnumerator Ram()
            {
                var player = game.World.player;
                var car = game.World.traffic[0];
                car.s = car.previousS = player.s + RoadModel.CarHalfLength;
                car.x = car.previousX = player.x;
                var moment = Wait(0.15f);
                while (moment.MoveNext()) yield return null;
            }
            void Centre()
            {
                var player = game.World.player;
                player.x = player.previousX = player.vx = 0;
            }

            game.autopilot = _ => new Vehicle.DriveControls { brake = 1 };
            game.Menu.Show(GameMenu.Page.Pause);
            step = Choose("MAIN MENU", "PLAY");
            while (step.MoveNext()) yield return null;
            Check("the mode screen offers every mode", GameMode.All.All(m => game.Menu.Centre(m.name) != null) &&
                game.Menu.Centre("BACK") != null, string.Join(", ", GameMode.All.Select(m => m.name)));

            step = Choose("NO COLLISIONS");
            while (step.MoveNext()) yield return null;
            Check("NO COLLISIONS starts a fresh run", game.Run is NoCollisions && game.Run.Waiting > 2 &&
                game.World.player.s < 100 && game.World.player.least == 0, $"{game.Mode.name}");
            go = Go();
            while (go.MoveNext()) yield return null;
            step = Clear(5);
            while (step.MoveNext()) yield return null;
            var least = NoCollisions.LeastSpeed;
            Check("braking stops at the least speed", Mathf.Abs(game.World.player.v - least) < 0.5f && game.BrakeLightsOn &&
                !game.Run.Finished && game.Run.Covered > 100,
                $"{game.World.player.v * 3.6f:F0} km/h with the brake held, {game.Run.Covered:F0} m");
            game.Menu.Show(GameMenu.Page.Pause);
            Check("its pause menu offers retry", game.Menu.Centre("RETRY") != null, "RETRY");
            game.Menu.Show(GameMenu.Page.None);
            yield return null;
            var drive = game.Run;
            step = Ram();
            while (step.MoveNext()) yield return null;
            var record = GameMode.NoCollisions.record;
            Check("touching a car ends the run", drive.Finished && game.Menu.Current == GameMenu.Page.Results &&
                game.Menu.Report.Contains("CRASHED") && game.Menu.Report.Contains("NEW BEST") &&
                Mathf.Abs(record.Best - drive.Score) < 0.01f, game.Menu.Report);
            var kept = record.Best;
            step = Clear(1);
            while (step.MoveNext()) yield return null;
            game.autopilot = null;
            step = Choose("RETRY");
            while (step.MoveNext()) yield return null;
            go = Go();
            while (go.MoveNext()) yield return null;
            step = Clear(0.4f);
            while (step.MoveNext()) yield return null;
            drive = game.Run;
            Check("a new run is under way", !drive.Finished && drive.Covered > 0 && !game.Menu.Open, $"{drive.Covered:F0} m");
            game.World.player.x = game.World.player.previousX = RoadModel.Limit;
            step = Clear(0.15f);
            while (step.MoveNext()) yield return null;
            Check("touching a barrier ends it too, and a shorter run leaves the best", drive.Finished &&
                game.Menu.Current == GameMenu.Page.Results && drive.Score < kept && Mathf.Abs(record.Best - kept) < 0.01f &&
                game.Menu.Report.Contains("Best "), game.Menu.Report);
            var pause = Wait(1);
            while (pause.MoveNext()) yield return null;

            step = Choose("MAIN MENU", "PLAY", "SURVIVAL");
            while (step.MoveNext()) yield return null;
            Check("SURVIVAL starts a fresh run", game.Run is Survival && game.Run.Waiting > 2 &&
                game.World.player.s < 100, $"{game.Mode.name}");
            go = Go();
            while (go.MoveNext()) yield return null;
            var survival = (Survival)game.Run;
            step = Clear(4);
            while (step.MoveNext()) yield return null;
            Check("the least speed rises", survival.Pace > Survival.FirstPace + 0.2f &&
                game.World.player.v > survival.Pace - 0.5f,
                $"{Survival.FirstPace * 3.6f:F0} to {survival.Pace * 3.6f:F1} km/h, driving {game.World.player.v * 3.6f:F0}");
            step = Ram();
            while (step.MoveNext()) yield return null;
            Check("a hit costs one of three and is announced", survival.Left == 2 && !survival.Finished &&
                survival.News == "HIT!", $"{survival.Left} left");
            step = Ram();
            while (step.MoveNext()) yield return null;
            Check("a second hit at once does not count", survival.Left == 2, $"{survival.Left} left");
            Centre();
            step = Clear(2.5f);
            while (step.MoveNext()) yield return null;
            game.autopilot = _ => new Vehicle.DriveControls { steer = 1 };
            game.World.player.x = game.World.player.previousX = RoadModel.Limit;
            step = Clear(3.5f);
            while (step.MoveNext()) yield return null;
            Check("a long scrape along a barrier counts once", survival.Left == 1 && !survival.Finished,
                $"{survival.Left} left after 3.5 s against it");
            game.autopilot = null;
            Centre();
            step = Clear(2.5f);
            while (step.MoveNext()) yield return null;
            step = Ram();
            while (step.MoveNext()) yield return null;
            record = GameMode.Survival.record;
            Check("the third hit ends the run", survival.Finished && survival.Left == 0 &&
                game.Menu.Current == GameMenu.Page.Results && game.Menu.Report.Contains("OUT") &&
                Mathf.Abs(record.Best - survival.Score) < 0.01f, game.Menu.Report);
            pause = Wait(1);
            while (pause.MoveNext()) yield return null;

            // Holds the first car at a distance along the road and a gap to the side of the player's.
            IEnumerator Beside(float along, float gap)
            {
                var moment = Wait(0.1f, () =>
                {
                    ClearRoad(game);
                    var player = game.World.player;
                    var car = game.World.traffic[0];
                    car.s = car.previousS = player.s + along;
                    car.x = car.previousX = player.x + 2 * RoadModel.CarHalfWidth + gap;
                    car.v = player.v;
                    car.vx = car.shove = 0;
                });
                while (moment.MoveNext()) yield return null;
            }
            // Takes the player past the first car, at a speed.
            IEnumerator Pass(float gap, float speed = 45)
            {
                Centre();
                game.World.player.v = speed;
                foreach (var along in new[] { 7f, 0f, -7f })
                {
                    var part = Beside(along, gap);
                    while (part.MoveNext()) yield return null;
                }
            }

            step = Choose("MAIN MENU", "PLAY", "CLOSE CALLS");
            while (step.MoveNext()) yield return null;
            Check("CLOSE CALLS starts a fresh run", game.Run is CloseCalls && game.Run.Waiting > 2 &&
                game.World.player.s < 100, $"{game.Mode.name}");
            game.autopilot = _ => new Vehicle.DriveControls { throttle = 1 };
            go = Go();
            while (go.MoveNext()) yield return null;
            var calls = (CloseCalls)game.Run;
            step = Clear(1.2f);
            while (step.MoveNext()) yield return null;
            step = Pass(1.74f);
            while (step.MoveNext()) yield return null;
            Check("passing a lane apart scores nothing", calls.Points == 0 && calls.Chain == 0, calls.Headline);
            step = Pass(0.7f);
            while (step.MoveNext()) yield return null;
            Check("a close pass scores and is announced", calls.Points == CloseCalls.ClosePoints && calls.Chain == 1 &&
                calls.News == "CLOSE  +100", $"{calls.Headline}, {calls.News}");
            step = Pass(0.2f);
            while (step.MoveNext()) yield return null;
            var points = CloseCalls.ClosePoints + 2 * CloseCalls.VeryClosePoints;
            Check("a very close pass next scores more, doubled", calls.Points == points && calls.Chain == 2 &&
                calls.Detail.Contains("×3"), $"{calls.Headline}, {calls.Detail}");
            game.autopilot = _ => new Vehicle.DriveControls { brake = 1 };
            step = Pass(0.5f, 25);
            while (step.MoveNext()) yield return null;
            Check("a slow pass does not count", calls.Points == points, $"{game.World.player.v * 3.6f:F0} km/h, {calls.Headline}");
            game.autopilot = _ => new Vehicle.DriveControls { throttle = 1 };
            step = Clear(CloseCalls.ChainTime);
            while (step.MoveNext()) yield return null;
            Check("a chain lapses without another call", calls.Chain == 0, calls.Detail);
            step = Pass(0.7f);
            while (step.MoveNext()) yield return null;
            points += CloseCalls.ClosePoints;
            Centre();
            step = Beside(7, 0.7f);
            while (step.MoveNext()) yield return null;
            step = Ram();
            while (step.MoveNext()) yield return null;
            Check("a touch breaks the chain but not the run", calls.Chain == 0 && calls.Points == points &&
                !calls.Finished && calls.News == "CHAIN LOST", $"{calls.Headline}, {calls.News}");
            Centre();
            foreach (var along in new[] { 0f, -7f })
            {
                step = Beside(along, 0.5f);
                while (step.MoveNext()) yield return null;
            }
            Check("passing the car just touched does not count", calls.Points == points, calls.Headline);
            // The two minutes are skipped over.
            var clockOf = typeof(CarGame.Core.Run).GetProperty("Time");
            clockOf.SetValue(calls, CloseCalls.Duration - 0.3);
            step = Clear(0.6f);
            while (step.MoveNext()) yield return null;
            record = GameMode.CloseCalls.record;
            Check("time up shows the points and keeps the best", calls.Finished && game.Menu.Current == GameMenu.Page.Results &&
                game.Menu.Report.Contains("TIME UP") && game.Menu.Report.Contains(CloseCalls.Format(points)) &&
                game.Menu.Report.Contains("NEW BEST") && Mathf.Abs(record.Best - points) < 0.01f, game.Menu.Report);
            pause = Wait(1);
            while (pause.MoveNext()) yield return null;
            step = Choose("RETRY");
            while (step.MoveNext()) yield return null;
            go = Go();
            while (go.MoveNext()) yield return null;
            clockOf.SetValue(game.Run, CloseCalls.Duration - 0.3);
            step = Clear(0.6f);
            while (step.MoveNext()) yield return null;
            Check("a run without points leaves the best", game.Menu.Current == GameMenu.Page.Results &&
                Mathf.Abs(record.Best - points) < 0.01f && game.Menu.Report.Contains("Best " + CloseCalls.Format(points)),
                game.Menu.Report);
            pause = Wait(1);
            while (pause.MoveNext()) yield return null;
            game.autopilot = null;

            step = Choose("MAIN MENU", "PLAY", "ARCADE");
            while (step.MoveNext()) yield return null;
            Check("Arcade has no least speed afterwards", game.Run == null && game.World.player.least == 0, game.Mode.name);
            InputSystem.RemoveDevice(screen);
        }

        static void ClearRoad(DrivingGame game)
        {
            var player = game.World.player;
            for (var i = 0; i < game.World.traffic.Length; i++)
            {
                var car = game.World.traffic[i];
                if (Math.Abs(car.s - player.s) < 120) car.s = car.previousS = player.s + 200 + i * 12;
            }
        }

        /// <summary>The start screen: the car drives itself while the camera circles it.</summary>
        static IEnumerator TitleScreen(DrivingGame game)
        {
            var rig = game.cameraRig;
            var player = game.World.player;
            Check("opens on the start screen", game.Menu.Current == GameMenu.Page.Title, $"{game.Menu.Current}");
            var angle = rig.showcaseAngle;
            var s = player.s;
            var wait = Wait(3);
            while (wait.MoveNext()) yield return null;
            var turned = Mathf.DeltaAngle(angle, rig.showcaseAngle);
            Check("camera circles the car", turned > 10, $"{turned:F0} degrees in 3 s");
            Check("the car drives itself", player.s - s > 40 && Mathf.Abs(player.x) < 1,
                $"{player.s - s:F0} m, x {player.x:F1}");
            // All round the circle, to look at.
            for (var a = -180; a < 180; a += 45)
            {
                rig.showcaseAngle = a;
                yield return null;
                yield return null;
                Shot(game, $"title_{a + 180:000}");
            }
            rig.showcaseAngle = 35;
        }

        /// <summary>
        /// Works the menus with keys. Hands back null while getting into the game, a marker once there,
        /// then carries on through the pause menu.
        /// </summary>
        static IEnumerator KeyMenus(DrivingGame game)
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var player = game.World.player;
            IEnumerator Press(params Key[] keys)
            {
                var wait = Wait(0.2f, () => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)));
                while (wait.MoveNext()) yield return null;
                wait = Wait(0.2f, () => InputSystem.QueueStateEvent(keyboard, new KeyboardState()));
                while (wait.MoveNext()) yield return null;
            }
            IEnumerator Run(IEnumerator step)
            {
                while (step.MoveNext()) yield return null;
            }

            // Not W or S: those move between the buttons.
            var held = Wait(1.5f, () => InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D)));
            while (held.MoveNext()) yield return null;
            Check("steering does nothing on the start screen", Mathf.Abs(player.x) < 1, $"x {player.x:F1} with D held");
            var step = Run(Press());
            while (step.MoveNext()) yield return null;
            step = Run(Press(Key.Enter));
            while (step.MoveNext()) yield return null;
            Check("Enter on PLAY offers the modes", game.Menu.Current == GameMenu.Page.Modes && game.cameraRig.showcase &&
                GameMode.All.All(m => game.Menu.Centre(m.name) != null) && game.Menu.Centre("BACK") != null,
                $"{game.Menu.Current}");
            var s = player.s;
            var drive = Wait(1);
            while (drive.MoveNext()) yield return null;
            Check("the car drives itself behind the modes", player.s - s > 10, $"{player.s - s:F0} m in 1 s");
            step = Run(Press(Key.Escape));
            while (step.MoveNext()) yield return null;
            Check("Escape leaves the modes", game.Menu.Current == GameMenu.Page.Title, $"{game.Menu.Current}");
            step = Run(Press(Key.Enter));
            while (step.MoveNext()) yield return null;
            step = Run(Press(Key.Enter));
            while (step.MoveNext()) yield return null;
            Check("Enter on ARCADE starts the game", game.Menu.Current == GameMenu.Page.None && !game.cameraRig.showcase &&
                game.Mode == GameMode.Arcade, $"{game.Menu.Current}, {game.Mode.name}");
            InputSystem.RemoveDevice(keyboard);
            yield return "playing";

            keyboard = InputSystem.AddDevice<Keyboard>();
            step = Run(Press(Key.Escape));
            while (step.MoveNext()) yield return null;
            Check("Escape pauses", game.Paused, $"{game.Menu.Current}");
            Check("pause menu offers resume, main menu and quit", game.Menu.Centre("RESUME") != null &&
                game.Menu.Centre("MAIN MENU") != null && game.Menu.Centre("QUIT GAME") != null, "all three");
            step = Run(Press(Key.Escape));
            while (step.MoveNext()) yield return null;
            Check("Escape resumes", game.Menu.Current == GameMenu.Page.None, $"{game.Menu.Current}");
            step = Run(Press(Key.Escape));
            while (step.MoveNext()) yield return null;
            step = Run(Press(Key.DownArrow));
            while (step.MoveNext()) yield return null;
            step = Run(Press(Key.Enter));
            while (step.MoveNext()) yield return null;
            Check("MAIN MENU returns to the start screen", game.Menu.Current == GameMenu.Page.Title && game.cameraRig.showcase &&
                game.Menu.Centre("PLAY") != null && game.Menu.Centre("QUIT") != null, $"{game.Menu.Current}");
            step = Run(Press(Key.Space));
            while (step.MoveNext()) yield return null;
            step = Run(Press(Key.Space));
            while (step.MoveNext()) yield return null;
            s = player.s;
            var settle = Wait(2);
            while (settle.MoveNext()) yield return null;
            Check("playing again", game.Menu.Current == GameMenu.Page.None && player.s > s, $"{game.Menu.Current}");
            Shot(game, "play_again");
            InputSystem.RemoveDevice(keyboard);
        }

        /// <summary>As <see cref="KeyMenus"/>, by tapping the screen.</summary>
        static IEnumerator TouchMenus(DrivingGame game)
        {
            var screen = InputSystem.AddDevice<Touchscreen>();
            var id = 1000;
            IEnumerator Tap(Vector2 at)
            {
                id++;
                InputSystem.QueueStateEvent(screen, new TouchState
                    { touchId = id, phase = UnityEngine.InputSystem.TouchPhase.Began, position = at });
                for (var i = 0; i < 3; i++) yield return null;
                InputSystem.QueueStateEvent(screen, new TouchState
                    { touchId = id, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = at });
                var wait = Wait(0.3f);
                while (wait.MoveNext()) yield return null;
            }
            IEnumerator TapItem(string label)
            {
                var at = game.Menu.Centre(label);
                if (at == null) throw new InvalidOperationException($"No {label} button on {game.Menu.Current}");
                return Tap(at.Value);
            }
            var pauseButton = DriveHud.Place(DriveHud.Button.Pause, Screen.safeArea).centre;

            var step = TapItem("PLAY");
            while (step.MoveNext()) yield return null;
            Check("tapping PLAY offers the modes", game.Menu.Current == GameMenu.Page.Modes && game.cameraRig.showcase,
                $"{game.Menu.Current}");
            step = TapItem("BACK");
            while (step.MoveNext()) yield return null;
            Check("tapping BACK leaves the modes", game.Menu.Current == GameMenu.Page.Title, $"{game.Menu.Current}");
            step = TapItem("PLAY");
            while (step.MoveNext()) yield return null;
            step = TapItem("ARCADE");
            while (step.MoveNext()) yield return null;
            Check("tapping ARCADE starts the game", game.Menu.Current == GameMenu.Page.None && !game.cameraRig.showcase &&
                game.Mode == GameMode.Arcade, $"{game.Menu.Current}, {game.Mode.name}");
            InputSystem.RemoveDevice(screen);
            yield return "playing";

            screen = InputSystem.AddDevice<Touchscreen>();
            step = Tap(pauseButton);
            while (step.MoveNext()) yield return null;
            Check("pause button pauses", game.Paused, $"{game.Menu.Current}");
            step = TapItem("RESUME");
            while (step.MoveNext()) yield return null;
            Check("tapping RESUME drives on", game.Menu.Current == GameMenu.Page.None, $"{game.Menu.Current}");
            step = Tap(pauseButton);
            while (step.MoveNext()) yield return null;
            step = TapItem("MAIN MENU");
            while (step.MoveNext()) yield return null;
            Check("MAIN MENU returns to the start screen", game.Menu.Current == GameMenu.Page.Title && game.cameraRig.showcase,
                $"{game.Menu.Current}");
            step = TapItem("PLAY");
            while (step.MoveNext()) yield return null;
            step = TapItem("ARCADE");
            while (step.MoveNext()) yield return null;
            var s = game.World.player.s;
            var settle = Wait(2);
            while (settle.MoveNext()) yield return null;
            Check("playing again", game.Menu.Current == GameMenu.Page.None && game.World.player.s > s, $"{game.Menu.Current}");
            Shot(game, "play_again");
            InputSystem.RemoveDevice(screen);
        }

        static IEnumerator Keys(DrivingGame game)
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var player = game.World.player;
            player.v = 20;
            player.x = player.previousX = 0;

            IEnumerator Hold(float seconds, params Key[] keys)
            {
                var wait = Wait(seconds, () =>
                {
                    ClearRoad(game);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                });
                while (wait.MoveNext()) yield return null;
            }

            var v = player.v;
            var step = Hold(2, Key.W);
            while (step.MoveNext()) yield return null;
            Check("W accelerates", player.v > v + 6, $"{v * 3.6f:F0} to {player.v * 3.6f:F0} km/h");
            Check("brake lights off under throttle", !game.BrakeLightsOn, $"on {game.BrakeLightsOn}");
            Shot(game, "tail_running");
            v = player.v;
            step = Hold(1, Key.S);
            while (step.MoveNext()) yield return null;
            Check("S brakes", player.v < v - 5, $"{v * 3.6f:F0} to {player.v * 3.6f:F0} km/h");
            Check("S lights the brake lights", game.BrakeLightsOn, $"on {game.BrakeLightsOn}");
            Shot(game, "tail_braking");
            var x = player.x;
            step = Hold(0.5f, Key.D, Key.W);
            while (step.MoveNext()) yield return null;
            Check("D steers right", player.x > x + 1, $"x {x:F1} to {player.x:F1}");
            Check("brake lights go out again", !game.BrakeLightsOn, $"on {game.BrakeLightsOn}");
            x = player.x;
            step = Hold(0.5f, Key.LeftArrow, Key.UpArrow);
            while (step.MoveNext()) yield return null;
            Check("left arrow steers left", player.x < x - 1, $"x {x:F1} to {player.x:F1}");

            var mode = game.cameraRig.mode;
            step = Hold(0.2f, Key.C);
            while (step.MoveNext()) yield return null;
            Check("C changes camera", game.cameraRig.mode != mode, $"{mode} to {game.cameraRig.mode}");
            step = Hold(0.2f);
            while (step.MoveNext()) yield return null;
            step = Hold(0.2f, Key.C);
            while (step.MoveNext()) yield return null;
            var look = game.looks.selected;
            step = Hold(0.2f, Key.G);
            while (step.MoveNext()) yield return null;
            Check("G changes look", game.looks.selected != look, $"{look} to {game.looks.selected}");
            game.looks.Apply(look);

            step = Hold(0.2f, Key.Space);
            while (step.MoveNext()) yield return null;
            var at = player.s;
            step = Hold(0.5f, Key.W);
            while (step.MoveNext()) yield return null;
            Check("Space pauses", game.Paused && Math.Abs(player.s - at) < 0.01, $"moved {player.s - at:F2} m while paused");
            step = Hold(0.2f, Key.Escape);
            while (step.MoveNext()) yield return null;
            Check("Escape resumes", !game.Paused && player.s > at, $"moved {player.s - at:F1} m");

            InputSystem.RemoveDevice(keyboard);
        }

        static IEnumerator Touches(DrivingGame game)
        {
            var screen = InputSystem.AddDevice<Touchscreen>();
            var player = game.World.player;
            player.v = 20;
            player.x = player.previousX = 0;
            lines.Add($"INFO  screen {Screen.width}x{Screen.height}");

            // A thumb put down at one point and slid to the side, along with any buttons held.
            var zone = DriveHud.SteerZone(Screen.safeArea);
            var reach = DriveHud.Reach(Screen.safeArea);
            var corner = new Vector2(zone.x + zone.width * 0.5f, zone.y + zone.height * 0.4f);
            Vector2? thumb = null;
            var slide = 0f;
            var steered = 0f;
            var lit = false;
            var fingers = 0;
            IEnumerator Hold(float seconds, params DriveHud.Button[] buttons)
            {
                var first = true;
                var frames = 0;
                var id = ++fingers * 10;
                var started = player.v;
                lit = false;
                void Send(UnityEngine.InputSystem.TouchPhase phase)
                {
                    var down = phase == UnityEngine.InputSystem.TouchPhase.Began;
                    for (var i = 0; i < buttons.Length; i++)
                        InputSystem.QueueStateEvent(screen, new TouchState
                        {
                            touchId = id + i + 1, phase = phase,
                            position = DriveHud.Place(buttons[i], Screen.safeArea).centre,
                        });
                    if (thumb != null)
                        InputSystem.QueueStateEvent(screen, new TouchState
                        {
                            touchId = id + 9, phase = phase, position = thumb.Value + new Vector2(down ? 0 : slide, 0),
                        });
                }
                var wait = Wait(seconds, () =>
                {
                    ClearRoad(game);
                    // The controls read from the touches sent a few frames ago.
                    if (++frames > 4)
                    {
                        steered = game.LastControls.steer;
                        if (!lit && game.BrakeLightsOn && player.v < started - 3)
                        {
                            lit = true;
                            Shot(game, "tail_braking");
                        }
                    }
                    Send(first ? UnityEngine.InputSystem.TouchPhase.Began : UnityEngine.InputSystem.TouchPhase.Moved);
                    first = false;
                });
                while (wait.MoveNext()) yield return null;
                Send(UnityEngine.InputSystem.TouchPhase.Ended);
                for (var i = 0; i < 3; i++) yield return null;
            }
            IEnumerator Thumb(Vector2 at, float by, float seconds, params DriveHud.Button[] buttons)
            {
                thumb = at;
                slide = by;
                var held = Hold(seconds, buttons);
                while (held.MoveNext()) yield return null;
                thumb = null;
            }

            // Straight and still across the road before a thumb goes down.
            player.vx = 0;
            var x = player.x;
            IEnumerator step;
            foreach (var across in new[] { 0.1f, 0.9f })
            {
                steered = float.NaN;
                step = Thumb(new Vector2(zone.x + zone.width * across, corner.y), 0, 0.4f);
                while (step.MoveNext()) yield return null;
                Check($"a thumb put down {across:P0} across the corner steers straight",
                    steered == 0 && Mathf.Abs(player.x - x) < 0.05f, $"steer {steered:F2}, x {player.x:F2}");
            }
            step = Thumb(corner, reach * 0.5f, 0.4f);
            while (step.MoveNext()) yield return null;
            Check("half a slide steers about half", steered > 0.35f && steered < 0.6f && player.x > x + 0.3f,
                $"steer {steered:F2}, x {x:F1} to {player.x:F1}");
            Check("lifting the thumb straightens", game.LastControls.steer == 0, $"steer {game.LastControls.steer:F2}");
            player.x = player.previousX = 0;
            step = Thumb(corner, reach * 2, 0.3f);
            while (step.MoveNext()) yield return null;
            Check("a long slide is full lock and no more", Mathf.Approximately(steered, 1), $"steer {steered:F2}");
            player.x = player.previousX = 0;
            steered = float.NaN;
            step = Thumb(new Vector2(Screen.safeArea.center.x, corner.y), -Screen.safeArea.width * 0.3f, 0.4f);
            while (step.MoveNext()) yield return null;
            Check("a finger sliding into the corner from outside does not steer", steered == 0, $"steer {steered:F2}");

            player.x = player.previousX = 0;
            var v = player.v;
            x = player.x;
            step = Thumb(corner, reach, 1.0f, DriveHud.Button.Gas);
            while (step.MoveNext()) yield return null;
            Check("gas and slide right together", player.v > v + 3 && player.x > x + 2,
                $"{v * 3.6f:F0} to {player.v * 3.6f:F0} km/h, x {x:F1} to {player.x:F1}");
            Check("brake lights off under touch gas", !game.BrakeLightsOn, $"on {game.BrakeLightsOn}");
            Shot(game, "tail_running");
            v = player.v;
            x = player.x;
            step = Thumb(corner, -reach, 0.7f, DriveHud.Button.Brake);
            while (step.MoveNext()) yield return null;
            Check("touch brake lights the brake lights", lit, $"lit {lit}");
            Check("brake and slide left together", player.v < v - 4 && player.x < x - 1,
                $"{v * 3.6f:F0} to {player.v * 3.6f:F0} km/h, x {x:F1} to {player.x:F1}");
            Check("touch brake lights go out on release", !game.BrakeLightsOn, $"on {game.BrakeLightsOn}");
            var mode = game.cameraRig.mode;
            step = Hold(0.3f, DriveHud.Button.Camera);
            while (step.MoveNext()) yield return null;
            Check("camera button", game.cameraRig.mode != mode, $"{mode} to {game.cameraRig.mode}");
            Shot(game, "touch_cockpit");
            var look = game.looks.selected;
            step = Hold(0.3f, DriveHud.Button.Look);
            while (step.MoveNext()) yield return null;
            Check("look button", game.looks.selected != look, $"{look} to {game.looks.selected}");
            game.looks.Apply(look);
            InputSystem.RemoveDevice(screen);
        }

        static void Finish(string how)
        {
            if (done) return;
            done = true;
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            var ok = how == "completed" && errors.Count == 0 && !failed;
            File.WriteAllText(Path.Combine(output, "drive.txt"),
                $"{(ok ? "PASS" : "FAIL")} {how}{(phoneRun ? " (phone tier)" : "")}\n{string.Join("\n", lines)}\n" +
                $"errors {errors.Count}\n{string.Join("\n", errors.Take(10))}\n");
            foreach (var best in bestsBefore)
                if (best.Value > 0) PlayerPrefs.SetFloat(best.Key, best.Value);
                else PlayerPrefs.DeleteKey(best.Key);
            PlayerPrefs.Save();
            EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
            EditorSettings.enterPlayModeOptions = options;
            InputSystem.settings.editorInputBehaviorInPlayMode = inputBehaviour;
            InputSystem.settings.backgroundBehavior = background;
            EditorApplication.isPlaying = false;
            AssetDatabase.SaveAssets();
            EditorApplication.delayCall += () => EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
