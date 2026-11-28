using UnityEngine;

namespace CarGame.Rendering
{
    /// <summary>Digital instrument cluster drawn on the CPU into a small texture, redrawn only on change.</summary>
    public class ClusterDisplay : MonoBehaviour
    {
        public Renderer screen;
        public int speed = 128;
        public int gear = 4;
        [Range(0, 1)] public float revs = 0.68f;

        const int W = 512, H = 192;
        Texture2D texture;
        Color32[] pixels;
        Vector3Int drawn = new Vector3Int(-1, -1, -1);
        /// <summary>Pixels of the rev arc and how far along it each one is; found once.</summary>
        (int pixel, float along)[] arc;
        float nextDraw;

        // Seven segment masks for 0-9: a, b, c, d, e, f, g from bit 0.
        static readonly int[] Segments = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };

        void Start() => Redraw();

        void LateUpdate()
        {
            // Twenty updates a second at most: the texture is drawn by the processor.
            if (Time.unscaledTime < nextDraw || drawn == new Vector3Int(speed, gear, Mathf.RoundToInt(revs * 60))) return;
            nextDraw = Time.unscaledTime + 0.05f;
            Redraw();
        }

        public void Redraw()
        {
            if (!screen) return;
            if (!texture)
            {
                texture = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "Cluster", wrapMode = TextureWrapMode.Clamp };
                pixels = new Color32[W * H];
            }
            for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color32(3, 4, 6, 255);

            // Rev arc: white running into red.
            arc ??= Arc();
            foreach (var (pixel, along) in arc)
            {
                var tint = along > 0.78f ? new Color32(255, 40, 30, 255) : new Color32(225, 232, 240, 255);
                pixels[pixel] = along <= revs ? tint : Color32.Lerp(new Color32(3, 4, 6, 255), tint, 0.16f);
            }
            Digit(gear, 228, 40, 56, 96, 11, new Color32(255, 45, 35, 255));
            var shown = Mathf.Clamp(speed, 0, 999);
            if (shown >= 100) Digit(shown / 100, 366, 30, 34, 60, 7, new Color32(225, 232, 240, 255));
            if (shown >= 10) Digit(shown / 10 % 10, 411, 30, 34, 60, 7, new Color32(225, 232, 240, 255));
            Digit(shown % 10, 456, 30, 34, 60, 7, new Color32(225, 232, 240, 255));
            for (var i = 0; i < 6; i++) Fill(28 + i * 22, 34, 14, 10 + i * 5, new Color32(90, 110, 130, 255));

            texture.SetPixels32(pixels);
            texture.Apply();
            var block = new MaterialPropertyBlock();
            block.SetTexture("_BaseMap", texture);
            screen.SetPropertyBlock(block);
            drawn = new Vector3Int(speed, gear, Mathf.RoundToInt(revs * 60));
        }

        static (int, float)[] Arc()
        {
            var found = new System.Collections.Generic.List<(int, float)>();
            var centre = new Vector2(W / 2f, -62);
            for (var y = 0; y < H; y++)
            for (var x = 0; x < W; x++)
            {
                var d = new Vector2(x, y) - centre;
                var r = d.magnitude;
                if (r < 212 || r > 236) continue;
                var t = Mathf.InverseLerp(148, 32, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                if (t <= 0 || t >= 1 || Mathf.Repeat(t * 40, 1) > 0.8f) continue;
                found.Add((y * W + x, t));
            }
            return found.ToArray();
        }

        void Digit(int value, int x, int y, int w, int h, int t, Color32 colour)
        {
            var mask = Segments[Mathf.Clamp(value, 0, 9)];
            var half = h / 2;
            if ((mask & 1) != 0) Fill(x + t, y + h - t, w - 2 * t, t, colour);
            if ((mask & 2) != 0) Fill(x + w - t, y + half, t, half - t / 2, colour);
            if ((mask & 4) != 0) Fill(x + w - t, y + t / 2, t, half - t / 2, colour);
            if ((mask & 8) != 0) Fill(x + t, y, w - 2 * t, t, colour);
            if ((mask & 16) != 0) Fill(x, y + t / 2, t, half - t / 2, colour);
            if ((mask & 32) != 0) Fill(x, y + half, t, half - t / 2, colour);
            if ((mask & 64) != 0) Fill(x + t, y + half - t / 2, w - 2 * t, t, colour);
        }

        void Fill(int x, int y, int w, int h, Color32 colour)
        {
            for (var j = Mathf.Max(y, 0); j < Mathf.Min(y + h, H); j++)
            for (var i = Mathf.Max(x, 0); i < Mathf.Min(x + w, W); i++)
                pixels[j * W + i] = colour;
        }
    }
}
