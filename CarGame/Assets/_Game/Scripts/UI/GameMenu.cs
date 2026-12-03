using System.Collections.Generic;
using CarGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CarGame.UI
{
    /// <summary>
    /// Start screen, mode screen, pause menu and results, in the style of My City's: a dark rounded panel, a green main
    /// button and a gold bar beside the chosen row. Mouse, touch, keyboard and gamepad.
    /// The game opens on the start screen, with the car driving itself behind it. PLAY leads to the
    /// mode screen, where picking a mode starts the game.
    /// </summary>
    public class GameMenu : MonoBehaviour
    {
        public enum Page { None, Title, Modes, Pause, Results }
        /// <summary>Time before the results take input, so that driving keys still going do not press a button.</summary>
        const float ResultsDelay = 0.6f;

        struct Item { public string label, note; public System.Action act; public Rect rect; public bool accent; }

        static readonly Color Gold = new Color(1, 0.82f, 0.2f);

        public Page Current { get; private set; }
        public bool Open => Current != Page.None;
        /// <summary>On the start screen or the mode screen reached from it.</summary>
        public bool OnStartScreen => Current == Page.Title || Current == Page.Modes;
        /// <summary>The mode picked last.</summary>
        public GameMode Mode { get; private set; } = GameMode.Arcade;
        /// <summary>Told when a mode is picked or retried, and when the player goes back to the main menu.</summary>
        public System.Action<GameMode> played;
        public System.Action left;
        /// <summary>A row was moved to, and a row was chosen; for the sound.</summary>
        public System.Action moved, chosen;

        readonly List<Item> items = new List<Item>();
        Rect panel;
        float u;
        int selected;
        Vector2 lastMouse;
        string headline, result, remark;
        float shownAt;

        /// <summary>What the results page says.</summary>
        public string Report => $"{headline} {result} {remark}";

        public void ShowResults(string title, string score, string line)
        {
            headline = title;
            result = score;
            remark = line;
            Show(Page.Results);
        }

        public void Show(Page page)
        {
            Current = page;
            shownAt = Time.unscaledTime;
            Build();
            // The mode screen opens on the mode played last.
            selected = page == Page.Modes ? System.Array.IndexOf(GameMode.All, Mode) : 0;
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
                Add("PLAY", () => Show(Page.Modes), true);
                Add("QUIT", Quit);
            }
            else if (Current == Page.Modes)
            {
                foreach (var mode in GameMode.All) Add(mode.name, () => Play(mode), true, Note(mode));
                Add("BACK", () => Show(Page.Title));
            }
            else if (Current == Page.Pause)
            {
                Add("RESUME", () => Show(Page.None), true);
                if (Mode.record != null) Add("RETRY", () => Play(Mode));
                Add("MAIN MENU", MainMenu);
                if (!Application.isMobilePlatform) Add("QUIT GAME", Quit);
            }
            else if (Current == Page.Results)
            {
                Add("RETRY", () => Play(Mode), true);
                Add("MAIN MENU", MainMenu);
            }
            Layout();
        }

        void Add(string label, System.Action act, bool accent = false, string note = null) =>
            items.Add(new Item { label = label, note = note, act = act, accent = accent });

        static string Note(GameMode mode) => mode.record != null && mode.record.Best > 0
            ? $"{mode.summary}  Best {mode.record.format(mode.record.Best)}" : mode.summary;

        void Play(GameMode mode)
        {
            Mode = mode;
            Show(Page.None);
            played?.Invoke(mode);
        }

        void MainMenu()
        {
            left?.Invoke();
            Show(Page.Title);
        }

        void Layout()
        {
            var safe = Screen.safeArea;             // y up; GUI is y down
            var top = Screen.height - safe.yMax;
            var small = Mathf.Min(Screen.width, Screen.height);
            // A button with a line under its name is taller.
            const float row = 1.15f, noted = 1.55f, gap = 0.28f;
            // The start screen has room above the buttons for the name, the results for the score.
            var header = Current == Page.Title || Current == Page.Results ? 3.2f : 1.6f;
            var rows = header + 0.5f;
            foreach (var item in items) rows += (item.note == null ? row : noted) + gap;
            u = Mathf.Min(small * 0.075f, (safe.height - small * 0.06f) / rows, (safe.width - small * 0.06f) / 9);
            var width = u * 9;
            // The start screen's panel stands to the left, leaving the car in view.
            var x = OnStartScreen ? safe.xMin + Mathf.Min(safe.width * 0.06f, safe.width - width) : safe.center.x - width / 2;
            panel = new Rect(x, top + (safe.height - rows * u) / 2, width, rows * u);
            var y = panel.y + header * u;
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var height = (item.note == null ? row : noted) * u;
                item.rect = new Rect(panel.x + u * 0.6f, y, width - u * 1.2f, height);
                y += height + gap * u;
                items[i] = item;
            }
        }

        /// <summary>Acts on this frame's input. Called by the game while a menu is open.</summary>
        public void Read()
        {
            Build();
            if (items.Count == 0) return;
            selected = Mathf.Clamp(selected, 0, items.Count - 1);
            if (Current == Page.Results && Time.unscaledTime - shownAt < ResultsDelay) return;
            var keys = Keyboard.current;
            var pad = Gamepad.current;

            // Escape is also the back button on Android.
            if ((keys != null && keys.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame))
            {
                if (Current == Page.Pause) Show(Page.None);
                else if (Current == Page.Modes) Show(Page.Title);
                else if (Current == Page.Results) MainMenu();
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
                    if (over >= 0 && over != selected)
                    {
                        selected = over;
                        moved?.Invoke();
                    }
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
                          (OnStartScreen && pad.startButton.wasPressedThisFrame);
            }
            selected = (selected + move + items.Count) % items.Count;
            if (move != 0) moved?.Invoke();
            if (choose) Choose(selected);
        }

        void Choose(int at)
        {
            chosen?.Invoke();
            items[at].act();
        }

        int Under(Vector2 screen) =>
            items.FindIndex(item => item.rect.Contains(new Vector2(screen.x, Screen.height - screen.y)));

        bool Press(Vector2 screen)
        {
            var at = Under(screen);
            if (at < 0) return false;
            selected = at;
            Choose(at);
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
            HudDraw.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, OnStartScreen ? 0.12f : 0.5f));
            HudDraw.Box(panel, new Color(0.08f, 0.09f, 0.12f, 0.9f));

            var middle = panel.center.x;
            if (Current == Page.Title)
            {
                HudDraw.Text(new Vector2(middle, panel.y + u * 1.05f), "CARZOOM", Mathf.RoundToInt(u * 1.1f), Gold);
                HudDraw.Text(new Vector2(middle, panel.y + u * 2.25f), "Night traffic. Find a way through.",
                    Mathf.RoundToInt(u * 0.36f), new Color(1, 1, 1, 0.75f));
            }
            else if (Current == Page.Results)
            {
                HudDraw.Text(new Vector2(middle, panel.y + u * 0.65f), headline, Mathf.RoundToInt(u * 0.5f), Color.white);
                HudDraw.Text(new Vector2(middle, panel.y + u * 1.65f), result, Mathf.RoundToInt(u * 1.1f), Gold);
                HudDraw.Text(new Vector2(middle, panel.y + u * 2.6f), remark, Mathf.RoundToInt(u * 0.36f),
                    new Color(1, 1, 1, 0.85f));
            }
            else
                HudDraw.Text(new Vector2(middle, panel.y + u * 0.8f), Current == Page.Modes ? "CHOOSE A MODE" : "PAUSED",
                    Mathf.RoundToInt(u * 0.55f), Color.white);

            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var chosen = i == selected;
                HudDraw.Box(item.rect, item.accent
                    ? new Color(0.2f, 0.7f, 0.32f, chosen ? 1 : 0.8f)
                    : new Color(1, 1, 1, chosen ? 0.24f : 0.1f));
                if (chosen) HudDraw.Box(new Rect(item.rect.x, item.rect.y, u * 0.12f, item.rect.height), Gold);
                var centre = item.rect.center;
                if (item.note != null)
                {
                    HudDraw.Text(new Vector2(centre.x, centre.y + u * 0.35f), item.note, Mathf.RoundToInt(u * 0.3f),
                        new Color(1, 1, 1, 0.85f));
                    centre.y -= u * 0.25f;
                }
                HudDraw.Text(centre, item.label, Mathf.RoundToInt(u * 0.42f), Color.white);
            }

            if (OnStartScreen && !Application.isMobilePlatform)
                HudDraw.Text(new Vector2(middle, panel.yMax + u * 0.5f), Current == Page.Modes
                        ? "Enter / A to choose    ·    Esc / B goes back"
                        : "Enter / A to choose    ·    Esc / Start pauses in game",
                    Mathf.RoundToInt(u * 0.28f), new Color(1, 1, 1, 0.6f));
        }
    }
}
