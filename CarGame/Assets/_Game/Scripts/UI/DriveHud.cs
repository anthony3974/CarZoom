using CarGame.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CarGame.UI
{
    /// <summary>
    /// The controls and the little that is written on screen. Keyboard and gamepad on PC; on a
    /// touch screen, steering buttons under the left thumb, pedals under the right, and camera and
    /// look buttons in the top corners.
    /// </summary>
    public class DriveHud : MonoBehaviour
    {
        public enum Button { Left, Right, Gas, Brake, Camera, Look }
        const float HintTime = 9;

        /// <summary>Show touch buttons even without a phone, to try them.</summary>
        [System.NonSerialized] public bool touchControls;
        [System.NonSerialized] public int speed;
        [System.NonSerialized] public bool showSpeed = true, paused;

        readonly bool[] held = new bool[6];
        Texture2D disc, arrow;
        GUIStyle big, small, middle;
        float shown;

        /// <summary>Centre and radius in screen pixels, origin at the bottom left.</summary>
        public static (Vector2 centre, float radius) Place(Button button, Rect area)
        {
            var u = area.height * 0.1f;
            return button switch
            {
                Button.Left => (new Vector2(area.xMin + 1.7f * u, area.yMin + 1.8f * u), 1.25f * u),
                Button.Right => (new Vector2(area.xMin + 4.6f * u, area.yMin + 1.8f * u), 1.25f * u),
                Button.Gas => (new Vector2(area.xMax - 1.8f * u, area.yMin + 2.0f * u), 1.4f * u),
                Button.Brake => (new Vector2(area.xMax - 4.8f * u, area.yMin + 1.55f * u), 1.15f * u),
                Button.Camera => (new Vector2(area.xMin + 1.1f * u, area.yMax - 1.0f * u), 0.7f * u),
                _ => (new Vector2(area.xMax - 1.1f * u, area.yMax - 1.0f * u), 0.7f * u),
            };
        }

        bool Touching => touchControls || Application.isMobilePlatform;

        /// <summary>Reads every input once a frame.</summary>
        public DriveControls Read(out bool camera, out bool look, out bool pause)
        {
            var controls = new DriveControls();
            camera = look = pause = false;
            System.Array.Clear(held, 0, held.Length);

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
                    if (paused) { pause |= tapped; continue; }
                    var at = touch.position.ReadValue();
                    for (var i = 0; i < held.Length; i++)
                    {
                        var (centre, radius) = Place((Button)i, area);
                        // A little forgiving: thumbs are not precise.
                        if ((at - centre).magnitude > radius * 1.2f) continue;
                        held[i] = true;
                        camera |= tapped && (Button)i == Button.Camera;
                        look |= tapped && (Button)i == Button.Look;
                    }
                }
                if (held[(int)Button.Left]) controls.steer -= 1;
                if (held[(int)Button.Right]) controls.steer += 1;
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
            middle.fontSize = (int)(u * 0.75f);

            if (showSpeed)
            {
                var top = Screen.height - area.yMin - 1.75f * u;
                Write(new Rect(0, top, Screen.width, u), speed.ToString(), big, 0.85f);
                Write(new Rect(0, top + 0.95f * u, Screen.width, 0.45f * u), "km/h", small, 0.6f);
            }
            if (Touching)
            {
                Draw(Button.Left, area, null, 180);
                Draw(Button.Right, area, null, 0);
                Draw(Button.Gas, area, "GAS", 0);
                Draw(Button.Brake, area, "BRAKE", 0);
                Draw(Button.Camera, area, "CAM", 0);
                Draw(Button.Look, area, "LOOK", 0);
            }
            else if (shown < HintTime)
                Write(new Rect(0, Screen.height - area.yMax + 0.3f * u, Screen.width, 0.6f * u),
                    "W gas    S brake    A D steer    C camera    G look    Space pause", small,
                    Mathf.Clamp01((HintTime - shown) / 2) * 0.8f);
            if (paused)
                Write(new Rect(0, Screen.height * 0.4f, Screen.width, u), Touching ? "Paused - tap to drive on" : "Paused", middle, 0.9f);
        }

        void Draw(Button button, Rect area, string label, float turn)
        {
            var (centre, radius) = Place(button, area);
            var box = new Rect(centre.x - radius, Screen.height - centre.y - radius, radius * 2, radius * 2);
            GUI.color = new Color(1, 1, 1, held[(int)button] ? 0.34f : 0.13f);
            GUI.DrawTexture(box, disc);
            if (label != null) Write(box, label, small, 0.75f);
            else
            {
                var matrix = GUI.matrix;
                GUIUtility.RotateAroundPivot(turn, box.center);
                GUI.color = new Color(1, 1, 1, 0.75f);
                GUI.DrawTexture(new Rect(box.center.x - radius * 0.4f, box.center.y - radius * 0.45f, radius * 0.9f, radius * 0.9f), arrow);
                GUI.matrix = matrix;
            }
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
            middle = Style();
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
