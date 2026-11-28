using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarGame.Core;
using CarGame.Rendering;
using CarGame.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Plays the driving scene in the windowed editor. A scripted driver weaves through traffic in
    /// both cameras, then the real controls are pressed through the input system. Writes a report
    /// and screenshots, then quits.
    /// Unity -projectPath P -executeMethod CarGame.EditorTools.DriveCheck.Run -checkOut DIR [-phone]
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
            EditorSceneManager.OpenScene(DriveScene.ScenePath);
            if (phoneRun)
            {
                // Not saved: the phone tier and touch controls, at the S23 Ultra's shape.
                Object.FindFirstObjectByType<PhoneMode>().forcePhone = true;
                PlayModeWindow.SetCustomRenderingResolution(2470, 1152, "S23 Ultra");
            }
            else PlayModeWindow.SetCustomRenderingResolution(2560, 1440, "1440p");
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
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            EditorApplication.EnterPlaymode();
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message + "\n" + stack);
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup - started > Timeout) { Finish("timed out"); return; }
            if (!EditorApplication.isPlaying) return;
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

        static void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));

        static IEnumerator Script()
        {
            var game = Object.FindFirstObjectByType<DrivingGame>();
            var rig = game.cameraRig;
            game.autopilot = SimCheck.Weaver;
            var begin = game.World.player.s;

            foreach (var mode in new[] { CameraMode.Chase, CameraMode.Cockpit })
            {
                rig.mode = mode;
                var label = mode.ToString().ToLowerInvariant();
                var times = new List<float>();
                int shots = 0, draws = 0, triangles = 0;
                var signalled = false;
                var bumped = false;
                var hits = game.World.hits;
                var from = Time.time;
                var wrapped = RoadPeriod(game);
                var w = Wait(30);
                while (w.MoveNext())
                {
                    var t = Time.time - from;
                    if (t > 2) times.Add(Time.unscaledDeltaTime);
                    draws = Mathf.Max(draws, UnityStats.drawCalls);
                    triangles = Mathf.Max(triangles, UnityStats.triangles);
                    if (t > 3 + shots * 6 && shots < 5) Shot($"{label}_{shots++}");
                    if (!signalled && game.World.traffic.Any(c => c.Indicator != 0 && c.s - game.World.player.s > 6 && c.s - game.World.player.s < 35))
                    {
                        signalled = true;
                        Shot(label + "_indicator");
                    }
                    else if (!bumped && game.World.hits > hits)
                    {
                        bumped = true;
                        Shot(label + "_bump");
                    }
                    // Frames either side of the point where the scenery repeats.
                    var period = RoadPeriod(game);
                    if (period != wrapped && t > 4) Shot($"{label}_wrap");
                    wrapped = period;
                    yield return null;
                }
                times.Sort();
                var slowest = times.Skip(times.Count * 99 / 100).Average();
                lines.Add($"INFO  {label}: {times.Count / times.Sum():F0} fps in the editor, 1% low {1 / slowest:F0}, " +
                          $"most draw calls {draws}, most triangles {triangles:N0}, bumps {game.World.hits - hits}");
            }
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
            Shot("end");
            for (var i = 0; i < 20; i++) yield return null;
        }

        static long RoadPeriod(DrivingGame game) => (long)(game.World.player.s / Road.RoadLoop.Period);

        /// <summary>Clears the road around the player so that pedals can be measured without bumps.</summary>
        static void ClearRoad(DrivingGame game)
        {
            var player = game.World.player;
            for (var i = 0; i < game.World.traffic.Length; i++)
            {
                var car = game.World.traffic[i];
                if (Math.Abs(car.s - player.s) < 120) car.s = car.previousS = player.s + 200 + i * 12;
            }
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
            v = player.v;
            step = Hold(1, Key.S);
            while (step.MoveNext()) yield return null;
            Check("S brakes", player.v < v - 5, $"{v * 3.6f:F0} to {player.v * 3.6f:F0} km/h");
            var x = player.x;
            step = Hold(0.5f, Key.D, Key.W);
            while (step.MoveNext()) yield return null;
            Check("D steers right", player.x > x + 1, $"x {x:F1} to {player.x:F1}");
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
            Shot("paused");
            step = Hold(0.2f, Key.Space);
            while (step.MoveNext()) yield return null;
            Check("Space resumes", !game.Paused && player.s > at, $"moved {player.s - at:F1} m");

            // Drive slowly over the point where the scenery repeats.
            player.s = player.previousS = (Math.Floor(player.s / 420) + 1) * 420 - 1.2;
            player.v = 3;
            step = Hold(0.1f);
            while (step.MoveNext()) yield return null;
            Shot("slow_before_wrap");
            step = Hold(0.8f);
            while (step.MoveNext()) yield return null;
            Shot("slow_after_wrap");
            InputSystem.RemoveDevice(keyboard);
        }

        static IEnumerator Touches(DrivingGame game)
        {
            var screen = InputSystem.AddDevice<Touchscreen>();
            var player = game.World.player;
            player.v = 20;
            player.x = player.previousX = 0;
            lines.Add($"INFO  screen {Screen.width}x{Screen.height}");

            IEnumerator Hold(float seconds, params DriveHud.Button[] buttons)
            {
                var first = true;
                void Send(UnityEngine.InputSystem.TouchPhase phase)
                {
                    for (var i = 0; i < buttons.Length; i++)
                        InputSystem.QueueStateEvent(screen, new TouchState
                        {
                            touchId = 100 * (int)buttons[i] + 1 + i, phase = phase,
                            position = DriveHud.Place(buttons[i], Screen.safeArea).centre,
                        });
                }
                var wait = Wait(seconds, () =>
                {
                    ClearRoad(game);
                    Send(first ? UnityEngine.InputSystem.TouchPhase.Began : UnityEngine.InputSystem.TouchPhase.Stationary);
                    first = false;
                });
                while (wait.MoveNext()) yield return null;
                Send(UnityEngine.InputSystem.TouchPhase.Ended);
                for (var i = 0; i < 3; i++) yield return null;
            }

            var v = player.v;
            var x = player.x;
            var step = Hold(1.0f, DriveHud.Button.Gas, DriveHud.Button.Right);
            while (step.MoveNext()) yield return null;
            Check("touch gas and right together", player.v > v + 3 && player.x > x + 2,
                $"{v * 3.6f:F0} to {player.v * 3.6f:F0} km/h, x {x:F1} to {player.x:F1}");
            v = player.v;
            x = player.x;
            step = Hold(0.7f, DriveHud.Button.Brake, DriveHud.Button.Left);
            while (step.MoveNext()) yield return null;
            Check("touch brake and left together", player.v < v - 4 && player.x < x - 1,
                $"{v * 3.6f:F0} to {player.v * 3.6f:F0} km/h, x {x:F1} to {player.x:F1}");
            var mode = game.cameraRig.mode;
            step = Hold(0.3f, DriveHud.Button.Camera);
            while (step.MoveNext()) yield return null;
            Check("camera button", game.cameraRig.mode != mode, $"{mode} to {game.cameraRig.mode}");
            Shot("touch_cockpit");
            for (var i = 0; i < 3; i++) yield return null;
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
