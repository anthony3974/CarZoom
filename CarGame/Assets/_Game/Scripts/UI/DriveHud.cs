using CarGame.Core;
using CarGame.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CarGame.UI
{
    /// <summary>
    /// The driving controls and the little that is written on screen. Keyboard and gamepad on PC; on a
    /// touch screen, a sideways stick under the left thumb, pedals under the right, and camera, look
    /// and pause buttons at the top. Switched off while a menu is open.
    ///
    /// The stick has no fixed place: a thumb put down anywhere in the bottom left corner is straight
    /// ahead, and sliding sideways from there steers, further for more.
    /// </summary>
    public class DriveHud : MonoBehaviour
    {
        public enum Button { Gas, Brake, Camera, Look, Pause }
        const float HintTime = 9;
        // The slide for full lock, in tenths of the screen's height: about a centimetre on a phone.
        const float SteerReach = 1.4f;
        // The share of that slide which does nothing, so that a resting thumb steers straight.
        const float SteerSlack = 0.06f;

        /// <summary>Show touch buttons even without a phone, to try them.</summary>
        [System.NonSerialized] public bool touchControls;
        [System.NonSerialized] public int speed;
        [System.NonSerialized] public bool showSpeed = true;
        /// <summary>The scored run whose figures are shown, if any.</summary>
        [System.NonSerialized] public Run run;

        readonly bool[] held = new bool[5];
        // The finger on the stick: where it came down and where it is now, y up.
        bool steering;
        int steerFinger;
        Vector2 steerFrom, steerAt;
        Texture2D disc, arrow;
        GUIStyle big, small;
        float shown;

        /// <summary>Centre and radius in screen pixels, origin at the bottom left.</summary>
        public static (Vector2 centre, float radius) Place(Button button, Rect area)
        {
            var u = area.height * 0.1f;
            return button switch
            {
                Button.Gas => (new Vector2(area.xMax - 1.8f * u, area.yMin + 2.0f * u), 1.4f * u),
                Button.Brake => (new Vector2(area.xMax - 4.8f * u, area.yMin + 1.55f * u), 1.15f * u),
                Button.Camera => (new Vector2(area.xMin + 1.1f * u, area.yMax - 1.0f * u), 0.7f * u),
                Button.Look => (new Vector2(area.xMax - 1.1f * u, area.yMax - 1.0f * u), 0.7f * u),
                _ => (new Vector2(area.xMax - 2.9f * u, area.yMax - 1.0f * u), 0.7f * u),
            };
        }

        /// <summary>The corner where a thumb takes hold of the stick, in screen pixels, y up.</summary>
        public static Rect SteerZone(Rect area) => new Rect(area.xMin, area.yMin, area.width * 0.4f, area.height * 0.6f);

        /// <summary>The slide in pixels that gives full lock.</summary>
        public static float Reach(Rect area) => area.height * 0.1f * SteerReach;

        /// <summary>The steering, -1 to 1, for a thumb this many pixels to the side of where it came down.</summary>
        static float Steer(float slid, Rect area) =>
            Mathf.Sign(slid) * Mathf.Clamp01((Mathf.Abs(slid) / Reach(area) - SteerSlack) / (1 - SteerSlack));

        bool Touching => touchControls || Application.isMobilePlatform;

        /// <summary>Reads every input once a frame.</summary>
        public DriveControls Read(out bool camera, out bool look, out bool pause)
        {
            var controls = new DriveControls();
            camera = look = pause = false;
            System.Array.Clear(held, 0, held.Length);
            var before = steering ? steerFinger : -1;
            steering = false;

            var keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.aKey.isPressed || keys.leftArrowKey.isPressed) controls.steer -= 1;
                if (keys.dKey.isPressed || keys.rightArrowKey.isPressed) controls.steer += 1;
                if (keys.wKey.isPressed || keys.upArrowKey.isPressed) controls.throttle = 1;
                if (keys.sKey.isPressed || keys.downArrowKey.isPressed) controls.brake = 1;
                pause = keys.escapeKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame;
                // C and G are read by the camera and look scripts themselves.
            }
            var pad = Gamepad.current;
            if (pad != null)
            {
                var stick = pad.leftStick.x.ReadValue() + pad.dpad.x.ReadValue();
                controls.steer += Mathf.Abs(stick) > 0.08f ? stick : 0;
                controls.throttle = Mathf.Max(controls.throttle, pad.rightTrigger.ReadValue());
                controls.brake = Mathf.Max(controls.brake, pad.leftTrigger.ReadValue());
                camera |= pad.buttonNorth.wasPressedThisFrame;
                look |= pad.buttonWest.wasPressedThisFrame;
                pause |= pad.startButton.wasPressedThisFrame;
            }
            var screen = Touchscreen.current;
            if (screen != null && Touching)
            {
                var area = Screen.safeArea;
                foreach (var touch in screen.touches)
                {
                    var tapped = touch.press.wasPressedThisFrame;
                    if (!touch.press.isPressed && !tapped) continue;
                    var at = touch.position.ReadValue();
                    var from = touch.startPosition.ReadValue();
                    // A finger that came down in the corner steers, wherever it goes from there.
                    if (SteerZone(area).Contains(from))
                    {
                        var id = touch.touchId.ReadValue();
                        // The finger already steering keeps the stick if another joins it.
                        if (touch.press.isPressed && (!steering || id == before))
                        {
                            steering = true;
                            steerFinger = id;
                            steerFrom = from;
                            steerAt = at;
                        }
                        continue;
                    }
                    for (var i = 0; i < held.Length; i++)
                    {
                        var (centre, radius) = Place((Button)i, area);
                        // A little forgiving: thumbs are not precise.
                        if ((at - centre).magnitude > radius * 1.2f) continue;
                        held[i] = true;
                        camera |= tapped && (Button)i == Button.Camera;
                        look |= tapped && (Button)i == Button.Look;
                        pause |= tapped && (Button)i == Button.Pause;
                    }
                }
                if (steering) controls.steer += Steer(steerAt.x - steerFrom.x, area);
                if (held[(int)Button.Gas]) controls.throttle = 1;
                if (held[(int)Button.Brake]) controls.brake = 1;
            }
            controls.steer = Mathf.Clamp(controls.steer, -1, 1);
            return controls;
        }

        void Update() => shown += Time.unscaledDeltaTime;

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            Prepare();
            var area = Screen.safeArea;
            var u = area.height * 0.1f;
            big.fontSize = (int)(u * 0.95f);
            small.fontSize = Mathf.Max(11, (int)(u * 0.30f));

            if (showSpeed)
            {
                var top = Screen.height - area.yMin - 1.75f * u;
                Write(new Rect(0, top, Screen.width, u), speed.ToString(), big, 0.85f);
                Write(new Rect(0, top + 0.95f * u, Screen.width, 0.45f * u), "km/h", small, 0.6f);
            }
            if (Touching)
            {
                Stick(area, u);
                Draw(Button.Gas, area, "GAS");
                Draw(Button.Brake, area, "BRAKE");
                Draw(Button.Camera, area, "CAM");
                Draw(Button.Look, area, "LOOK");
                Draw(Button.Pause, area, "II");
            }
            if (run != null) Score(area, u);
            if (!Touching && shown < HintTime)
                // Below the run's figures when there are some.
                Write(new Rect(0, Screen.height - area.yMax + (run != null ? 1.55f : 0.3f) * u, Screen.width, 0.6f * u),
                    "W gas    S brake    A D steer    C camera    G look    Esc pause", small,
                    Mathf.Clamp01((HintTime - shown) / 2) * 0.8f);
        }

        /// <summary>A run's figures at the top, then the countdown and its news.</summary>
        void Score(Rect area, float u)
        {
            var top = Screen.height - area.yMax + 0.15f * u;
            var size = big.fontSize;
            big.fontSize = (int)(u * 0.65f);
            Write(new Rect(0, top, Screen.width, 0.8f * u), run.Headline, big, 0.9f);
            Write(new Rect(0, top + 0.75f * u, Screen.width, 0.45f * u), run.Detail, small, 0.75f);
            // The numbers, then GO for the first second.
            var word = run.Waiting > 0 ? Mathf.CeilToInt(run.Waiting - 0.001f).ToString() : run.Time < 1 ? "GO" : run.News;
            if (word != null)
            {
                // A number or a short word fills the middle; a longer line stays small, clear of the road.
                var brief = word.Length <= 4;
                big.fontSize = (int)(u * (brief ? 1.8f : 0.7f));
                Write(brief ? new Rect(0, Screen.height * 0.25f, Screen.width, 2.2f * u)
                    : new Rect(0, top + 2 * u, Screen.width, 0.9f * u), word, big, 0.95f);
            }
            big.fontSize = size;
        }

        /// <summary>
        /// The track the thumb slides along, with a knob on it: faint at its resting place until
        /// touched, then centred where the thumb came down.
        /// </summary>
        void Stick(Rect area, float u)
        {
            var reach = Reach(area);
            var from = steering ? steerFrom : new Vector2(area.xMin + 3.6f * u, area.yMin + 1.8f * u);
            var slid = steering ? Mathf.Clamp(steerAt.x - steerFrom.x, -reach, reach) : 0;
            var centre = new Vector2(from.x, Screen.height - from.y);
            var knob = 0.8f * u;
            HudDraw.Box(new Rect(centre.x - reach - knob, centre.y - 0.22f * u, 2 * (reach + knob), 0.44f * u),
                new Color(1, 1, 1, steering ? 0.16f : 0.09f));
            Arrow(centre + new Vector2(-reach - knob - 0.5f * u, 0), u, 180);
            Arrow(centre + new Vector2(reach + knob + 0.5f * u, 0), u, 0);
            GUI.color = new Color(1, 1, 1, steering ? 0.45f : 0.2f);
            GUI.DrawTexture(new Rect(centre.x + slid - knob, centre.y - knob, knob * 2, knob * 2), disc);
            GUI.color = Color.white;
        }

        void Arrow(Vector2 centre, float u, float turn)
        {
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(turn, centre);
            GUI.color = new Color(1, 1, 1, 0.55f);
            GUI.DrawTexture(new Rect(centre.x - 0.3f * u, centre.y - 0.35f * u, 0.7f * u, 0.7f * u), arrow);
            GUI.matrix = matrix;
            GUI.color = Color.white;
        }

        void Draw(Button button, Rect area, string label)
        {
            var (centre, radius) = Place(button, area);
            var box = new Rect(centre.x - radius, Screen.height - centre.y - radius, radius * 2, radius * 2);
            GUI.color = new Color(1, 1, 1, held[(int)button] ? 0.34f : 0.13f);
            GUI.DrawTexture(box, disc);
            Write(box, label, small, 0.75f);
            GUI.color = Color.white;
        }

        static void Write(Rect box, string text, GUIStyle style, float alpha)
        {
            // A dark copy behind keeps the writing readable over lamps.
            GUI.color = new Color(0, 0, 0, alpha * 0.7f);
            GUI.Label(new Rect(box.x + 2, box.y + 2, box.width, box.height), text, style);
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.Label(box, text, style);
            GUI.color = Color.white;
        }

        void Prepare()
        {
            if (disc) return;
            // A soft-edged disc with a brighter rim, and a triangle pointing right.
            disc = Shape(128, (x, y) =>
            {
                var r = Mathf.Sqrt(x * x + y * y);
                return Mathf.Clamp01((1 - r) * 40) * (r > 0.92f ? 1 : 0.65f);
            });
            arrow = Shape(96, (x, y) => Mathf.Clamp01((0.72f * (0.8f - x) / 1.5f - Mathf.Abs(y)) * 30) * Mathf.Clamp01((x + 0.7f) * 30));
            GUIStyle Style() => new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = Color.white },
            };
            big = Style();
            small = Style();
        }

        /// <summary>A white texture whose opacity is given over the square from -1 to 1.</summary>
        static Texture2D Shape(int size, System.Func<float, float, float> alpha)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                pixels[y * size + x] = new Color(1, 1, 1, alpha((x + 0.5f) / size * 2 - 1, (y + 0.5f) / size * 2 - 1));
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}
