using System;
using System.IO;
using CarGame.Rendering;
using UnityEditor;
using UnityEngine;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Builds the grade presets. Lookup tables work on display (sRGB) values, which is where URP
    /// samples a user LUT. Edit the formulas here; the assets are regenerated on every render.
    /// </summary>
    public static class Looks
    {
        const string Folder = "Assets/_Game/Art/Looks";
        const int Size = 32;

        public static LookPreset[] Build()
        {
            Directory.CreateDirectory(Folder);
            return new[]
            {
                Preset("0_Neutral", "Neutral baseline", null, 0.22f, new Color(0.05f, 0.09f, 0.16f)),
                Preset("A_WarmMagenta", "A: warm yellow + magenta", Lut("LutA", WarmMagenta), 0.22f, new Color(0.53f, 0.019f, 0.65f)),
                Preset("B_WetBrown", "B: dark wet brown", Lut("LutB", WetBrown), 0.40f, new Color(0.05f, 0.025f, 0.008f)),
                Preset("C_TealRed", "C: teal-green, red only", Lut("LutC", TealRed), 0.40f, new Color(0.008f, 0.03f, 0.022f)),
            };
        }

        /// <summary>Passes colours through unchanged; used to verify the lookup path.</summary>
        public static LookPreset Identity() => Preset("Identity", "Identity check", Lut("LutIdentity", c => c), 0.22f, new Color(0.05f, 0.09f, 0.16f));

        static float Luma(Vector3 c) => 0.2126f * c.x + 0.7152f * c.y + 0.0722f * c.z;

        // Crushes the darkest values to black and steepens the midtones.
        static Vector3 Tone(Vector3 c, float black, float contrast)
        {
            float One(float v)
            {
                v = Mathf.Max(v - black * (1 - v), 0);
                var s = v * v * (3 - 2 * v);
                return Mathf.Clamp01(Mathf.Lerp(v, s, contrast));
            }
            return new Vector3(One(c.x), One(c.y), One(c.z));
        }

        static Vector3 Saturate(Vector3 c, float amount) => Vector3.LerpUnclamped(Vector3.one * Luma(c), c, amount);

        static Vector3 WarmMagenta(Vector3 c)
        {
            c = Tone(c, 0.018f, 0.30f);
            var l = Luma(c);
            var lit = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.12f, 0.70f, l));
            var dim = Mathf.Clamp01(l * 7) * (1 - lit);
            c = Vector3.Scale(c, Vector3.Lerp(Vector3.one, new Vector3(1.12f, 1.00f, 0.72f), lit));
            c += new Vector3(0.030f, -0.004f, 0.034f) * dim;
            return Saturate(c, 1.10f);
        }

        static Vector3 WetBrown(Vector3 c)
        {
            c = Tone(c, 0.030f, 0.28f);
            var red = Redness(c);
            c = Saturate(c, Mathf.Lerp(0.48f, 0.85f, red));
            c = Vector3.Scale(c, new Vector3(1.04f, 0.91f, 0.74f));
            return c * 0.94f;
        }

        static float Redness(Vector3 c) => Mathf.Clamp01((c.x - Mathf.Max(c.y, c.z) * 1.6f) / Mathf.Max(c.x, 0.08f) * 2.2f);

        static Vector3 TealRed(Vector3 c)
        {
            var red = Redness(c);
            c = Tone(c, 0.022f, 0.32f);
            var grey = Saturate(c, 0.20f);
            var highlight = Mathf.InverseLerp(0.55f, 1.0f, Luma(grey));
            var teal = Vector3.Scale(grey, Vector3.Lerp(new Vector3(0.74f, 1.07f, 0.97f), new Vector3(0.93f, 1.02f, 1.00f), highlight));
            teal += new Vector3(-0.004f, 0.012f, 0.008f) * Mathf.Clamp01(Luma(grey) * 6) * (1 - highlight);
            return Vector3.Lerp(teal, Saturate(c, 1.15f), red);
        }

        static Texture2D Lut(string name, Func<Vector3, Vector3> grade)
        {
            var path = $"{Folder}/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            var texture = new Texture2D(Size * Size, Size, TextureFormat.RGBA32, false, true)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 0
            };
            var pixels = new Color32[Size * Size * Size];
            for (var b = 0; b < Size; b++)
            for (var g = 0; g < Size; g++)
            for (var r = 0; r < Size; r++)
            {
                var o = grade(new Vector3(r, g, b) / (Size - 1f));
                pixels[g * Size * Size + b * Size + r] = new Color(Mathf.Clamp01(o.x), Mathf.Clamp01(o.y), Mathf.Clamp01(o.z), 1);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        static LookPreset Preset(string file, string title, Texture2D lut, float vignette, Color accent)
        {
            var path = $"{Folder}/{file}.asset";
            var preset = AssetDatabase.LoadAssetAtPath<LookPreset>(path);
            if (!preset)
            {
                preset = ScriptableObject.CreateInstance<LookPreset>();
                AssetDatabase.CreateAsset(preset, path);
            }
            preset.title = title;
            preset.lookup = lut;
            preset.vignette = vignette;
            preset.accent = accent;
            EditorUtility.SetDirty(preset);
            AssetDatabase.SaveAssets();
            return preset;
        }
    }
}
