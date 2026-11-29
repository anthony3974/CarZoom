using UnityEngine;

namespace CarGame.UI
{
    /// <summary>Rounded boxes and shadowed text for the menus, drawn with IMGUI (the style of My City's).</summary>
    public static class HudDraw
    {
        const int Radius = 14;
        static Texture2D rounded;
        static GUIStyle box, label;
        static readonly GUIContent content = new GUIContent();

        /// <summary>A filled rounded rectangle of any size: nine-sliced, so the corners keep their shape.</summary>
        public static void Box(Rect area, Color colour)
        {
            if (!rounded)
            {
                const int size = Radius * 2 + 4;
                rounded = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
                };
                var pixels = new Color32[size * size];
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    const float half = size / 2f, inner = half - Radius;
                    var dx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - inner, 0);
                    var dy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - inner, 0);
                    var alpha = Mathf.Clamp01(Radius - Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
                }
                rounded.SetPixels32(pixels);
                rounded.Apply(false, true);
                box = new GUIStyle
                {
                    normal = { background = rounded },
                    border = new RectOffset(Radius + 1, Radius + 1, Radius + 1, Radius + 1),
                };
            }
            var before = GUI.color;
            GUI.color = colour;
            box.Draw(area, false, false, false, false);
            GUI.color = before;
        }

        public static void Fill(Rect area, Color colour)
        {
            var before = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = before;
        }

        /// <summary>Text centred on a point, with a soft drop shadow.</summary>
        public static void Text(Vector2 centre, string text, int size, Color colour)
        {
            label ??= new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false,
                clipping = TextClipping.Overflow,
            };
            var area = new Rect(centre.x - Screen.width, centre.y - size, Screen.width * 2, size * 2);
            label.fontSize = size;
            content.text = text;
            var offset = Mathf.Max(1, size / 14f);
            label.normal.textColor = new Color(0, 0, 0, 0.6f * colour.a);
            label.Draw(new Rect(area.x + offset, area.y + offset, area.width, area.height), content, false, false, false, false);
            label.normal.textColor = colour;
            label.Draw(area, content, false, false, false, false);
        }
    }
}
