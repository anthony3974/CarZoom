using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CarGame.UI
{
    /// <summary>
    /// Start screen and pause menu, in the style of My City's: a dark rounded panel, a green main
    /// button and a gold bar beside the chosen row. Mouse, touch, keyboard and gamepad.
    /// The game opens on the start screen, with the car driving itself behind it.
    /// </summary>
    public class GameMenu : MonoBehaviour
    {
        public enum Page { None, Title, Pause }

        struct Item { public string label; public System.Action act; public Rect rect; public bool accent; }

        static readonly Color Gold = new Color(1, 0.82f, 0.2f);

        public Page Current { get; private set; }
        public bool Open => Current != Page.None;

        readonly List<Item> items = new List<Item>();
        Rect panel;
        float u;
        int selected;
        Vector2 lastMouse;

        public void Show(Page page)
        {
            Current = page;
            selected = 0;
            Build();
        }

        /// <summary>The middle of a button in screen pixels, origin at the bottom left; for the checks.</summary>
        public Vector2? Centre(string label)
        {
            Build();
            foreach (var item in items)
                if (item.label == label) return new Vector2(item.rect.center.x, Screen.height - item.rect.center.y);
            return null;
        }

        void Build()
        {
            items.Clear();
            if (Current == Page.Title)
            {
                Add("PLAY", () => Show(Page.None), true);
                Add("QUIT", Quit);
            }
            else if (Current == Page.Pause)
            {
                Add("RESUME", () => Show(Page.None), true);
                Add("MAIN MENU", () => Show(Page.Title));
                if (!Application.isMobilePlatform) Add("QUIT GAME", Quit);
            }
            Layout();
        }

        void Add(string label, System.Action act, bool accent = false) =>
            items.Add(new Item { label = label, act = act, accent = accent });

        void Layout()
        {
            var safe = Screen.safeArea;             // y up; GUI is y down
            var top = Screen.height - safe.yMax;
            var small = Mathf.Min(Screen.width, Screen.height);
            const float row = 1.15f, gap = 0.28f;
            // The start screen has room above the buttons for the name.
            var header = Current == Page.Title ? 3.2f : 1.6f;
            var rows = header + items.Count * (row + gap) + 0.5f;
            u = Mathf.Min(small * 0.075f, (safe.height - small * 0.06f) / rows, (safe.width - small * 0.06f) / 9);
            var width = u * 9;
            // The start screen's panel stands to the left, leaving the car in view.
            var x = Current == Page.Title ? safe.xMin + Mathf.Min(safe.width * 0.06f, safe.width - width) : safe.center.x - width / 2;
            panel = new Rect(x, top + (safe.height - rows * u) / 2, width, rows * u);
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                item.rect = new Rect(panel.x + u * 0.6f, panel.y + (header + i * (row + gap)) * u, width - u * 1.2f, row * u);
                items[i] = item;
            }
        }

        /// <summary>Acts on this frame's input. Called by the game while a menu is open.</summary>
        public void Read()
        {
            Build();
            if (items.Count == 0) return;
            selected = Mathf.Clamp(selected, 0, items.Count - 1);
            var keys = Keyboard.current;
            var pad = Gamepad.current;

            // Escape is also the back button on Android.
            if ((keys != null && keys.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame))
            {
                if (Current == Page.Pause) Show(Page.None);
                // Back on the start screen leaves the app, as phone users expect.
                else if (Application.platform == RuntimePlatform.Android) Quit();
                return;
            }
            if (Current == Page.Pause && ((keys != null && keys.pKey.wasPressedThisFrame) ||
                                          (pad != null && pad.startButton.wasPressedThisFrame)))
            {
                Show(Page.None);
                return;
            }

            // The mouse picks a row only when it moves, so that the keys still work.
            var mouse = Mouse.current;
            if (mouse != null)
            {
                var at = mouse.position.ReadValue();
                if ((at - lastMouse).sqrMagnitude > 1)
                {
                    var over = Under(at);
                    if (over >= 0) selected = over;
                }
                lastMouse = at;
                if (mouse.leftButton.wasPressedThisFrame && Press(at)) return;
            }
            var screen = Touchscreen.current;
            if (screen != null)
                foreach (var touch in screen.touches)
                    if (touch.press.wasPressedThisFrame && Press(touch.position.ReadValue())) return;

            var move = 0;
            var choose = false;
            if (keys != null)
            {
                if (keys.upArrowKey.wasPressedThisFrame || keys.wKey.wasPressedThisFrame) move--;
                if (keys.downArrowKey.wasPressedThisFrame || keys.sKey.wasPressedThisFrame) move++;
                choose = keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame ||
                         keys.spaceKey.wasPressedThisFrame;
            }
            if (pad != null)
            {
                if (pad.dpad.up.wasPressedThisFrame || pad.leftStick.up.wasPressedThisFrame) move--;
                if (pad.dpad.down.wasPressedThisFrame || pad.leftStick.down.wasPressedThisFrame) move++;
                choose |= pad.buttonSouth.wasPressedThisFrame ||
                          (Current == Page.Title && pad.startButton.wasPressedThisFrame);
            }
            selected = (selected + move + items.Count) % items.Count;
            if (choose) items[selected].act();
        }

        int Under(Vector2 screen) =>
            items.FindIndex(item => item.rect.Contains(new Vector2(screen.x, Screen.height - screen.y)));

        bool Press(Vector2 screen)
        {
            var at = Under(screen);
            if (at < 0) return false;
            selected = at;
            items[at].act();
            return true;
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnGUI()
        {
            if (!Open || Event.current.type != EventType.Repaint) return;
            GUI.depth = -20;
            Build();
            var title = Current == Page.Title;
            HudDraw.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, title ? 0.12f : 0.5f));
            HudDraw.Box(panel, new Color(0.08f, 0.09f, 0.12f, 0.9f));

            var middle = panel.center.x;
            if (title)
            {
                HudDraw.Text(new Vector2(middle, panel.y + u * 1.05f), "CARZOOM", Mathf.RoundToInt(u * 1.1f), Gold);
                HudDraw.Text(new Vector2(middle, panel.y + u * 2.25f), "Night traffic. Find a way through.",
                    Mathf.RoundToInt(u * 0.36f), new Color(1, 1, 1, 0.75f));
            }
            else
                HudDraw.Text(new Vector2(middle, panel.y + u * 0.8f), "PAUSED", Mathf.RoundToInt(u * 0.55f), Color.white);

            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var chosen = i == selected;
                HudDraw.Box(item.rect, item.accent
                    ? new Color(0.2f, 0.7f, 0.32f, chosen ? 1 : 0.8f)
                    : new Color(1, 1, 1, chosen ? 0.24f : 0.1f));
                if (chosen) HudDraw.Box(new Rect(item.rect.x, item.rect.y, u * 0.12f, item.rect.height), Gold);
                HudDraw.Text(item.rect.center, item.label, Mathf.RoundToInt(u * 0.42f), Color.white);
            }

            if (title && !Application.isMobilePlatform)
                HudDraw.Text(new Vector2(middle, panel.yMax + u * 0.5f), "Enter / A to choose    ·    Esc / Start pauses in game",
                    Mathf.RoundToInt(u * 0.28f), new Color(1, 1, 1, 0.6f));
        }
    }
}
