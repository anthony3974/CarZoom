using System.IO;
using UnityEditor;
using UnityEngine;

namespace CarGame.EditorTools
{
    /// <summary>Every material is defined here, so renders are reproducible from code.</summary>
    public static class Materials
    {
        const string Folder = "Assets/_Game/Art/Materials";

        public static Material Get(string name, string shader = "Universal Render Pipeline/Lit")
        {
            Directory.CreateDirectory(Folder);
            var path = $"{Folder}/{name}.mat";
            var found = Shader.Find(shader);
            if (!found) throw new System.InvalidOperationException("Missing shader " + shader);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(found);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = found;
            return material;
        }

        public static Material Lit(string name, Color color, float metallic, float smoothness, Color emission = default)
        {
            var m = Get(name);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            m.enableInstancing = true;
            if (emission.maxColorComponent > 0)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static Color Rgb(float r, float g, float b) => new Color(r, g, b, 1);
        // Base colours are authored in linear space and converted for the inspector's sRGB storage.
        static Color Lin(float r, float g, float b) => new Color(r, g, b, 1).gamma;

        static Material Paint(Color linear, string name = "Paint")
        {
            var m = Get(name, "Universal Render Pipeline/Complex Lit");
            m.SetColor("_BaseColor", linear.gamma);
            m.SetFloat("_Metallic", 0.62f);
            m.SetFloat("_Smoothness", 0.66f);
            m.SetFloat("_ClearCoat", 1);
            m.SetFloat("_ClearCoatMask", 1);
            m.SetFloat("_ClearCoatSmoothness", 0.91f);
            m.EnableKeyword("_CLEARCOAT");
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Car material for a slot name written by the generator.</summary>
        public static Material Car(string slot, Color paint, string paintName)
        {
            switch (slot)
            {
                case "Paint": return Paint(paint, paintName);
                case "Glass": return Lit(slot, Lin(0.060f, 0.075f, 0.095f), 0.55f, 0.95f);
                case "TrimBlack": return Lit(slot, Lin(0.012f, 0.012f, 0.013f), 0f, 0.55f);
                case "WellBlack": return NoReflection(Lit(slot, Lin(0.003f, 0.003f, 0.003f), 0f, 0.05f));
                case "Chrome": return Lit(slot, Lin(0.75f, 0.76f, 0.78f), 1f, 0.88f);
                case "LampRed": return Lit(slot, Lin(0.07f, 0.002f, 0.002f), 0f, 0.94f, Rgb(0.20f, 0.001f, 0.001f));
                case "LampRedGlow": return Lit(slot, Lin(0.3f, 0.005f, 0.003f), 0f, 0.6f, Rgb(5.5f, 0.05f, 0.025f));
                case "HeadLens": return Lit(slot, Lin(0.10f, 0.12f, 0.15f), 0.7f, 0.97f);
                case "LampWhiteGlow": return Lit(slot, Lin(0.8f, 0.85f, 0.9f), 0f, 0.6f, Rgb(7f, 8f, 9.5f));
                case "LampAmber": return Lit(slot, Lin(0.8f, 0.3f, 0.01f), 0f, 0.85f, Rgb(0.9f, 0.28f, 0.01f));
                case "Plate": return Lit(slot, Lin(0.40f, 0.41f, 0.40f), 0f, 0.5f, Rgb(0.16f, 0.18f, 0.19f));
                case "PlateInk": return Lit(slot, Lin(0.008f, 0.012f, 0.03f), 0f, 0.4f);
                case "PanelGap": return NoReflection(Lit(slot, Lin(0.002f, 0.002f, 0.003f), 0f, 0.05f));
                case "Tire": return Lit(slot, Lin(0.010f, 0.010f, 0.010f), 0f, 0.25f);
                case "Rim": return Lit(slot, Lin(0.30f, 0.31f, 0.34f), 1f, 0.72f);
                case "Brake": return Lit(slot, Lin(0.30f, 0.29f, 0.28f), 1f, 0.5f);
                case "Caliper": return Lit(slot, Lin(0.45f, 0.012f, 0.008f), 0.1f, 0.7f);
                case "MirrorGlass": return Get(slot, "CarZoom/Mirror");
                case "DashTop": return Cabin(slot, 0.018f, 0.018f, 0.020f, 0.30f, 0.12f);
                case "InteriorTrim": return Cabin(slot, 0.022f, 0.022f, 0.025f, 0.45f, 0.20f);
                case "InteriorGloss": return Cabin(slot, 0.006f, 0.006f, 0.007f, 0.92f, 0.60f);
                case "DoorTrim": return Cabin(slot, 0.022f, 0.021f, 0.022f, 0.35f, 0.12f);
                case "Headliner": return Cabin(slot, 0.030f, 0.028f, 0.028f, 0.10f, 0.02f);
                case "Leather": return Cabin(slot, 0.016f, 0.015f, 0.015f, 0.50f, 0.25f);
                case "Carpet": return Cabin(slot, 0.008f, 0.008f, 0.009f, 0.10f, 0.02f);
                case "Satin": return Cabin(slot, 0.30f, 0.30f, 0.32f, 0.65f, 0.55f);
                case "AccentLED": return Cabin(slot, 0, 0, 0, 0, 0, strip: true);
                case "ClusterScreen": return Screen(slot, null, 1.5f);
                case "CenterScreen": return Screen(slot, MapTexture(), 0.55f);
                default: throw new System.InvalidOperationException("Unknown car material slot " + slot);
            }
        }

        static Material Cabin(string name, float r, float g, float b, float smoothness, float gloss, bool strip = false)
        {
            var m = Get(name, "CarZoom/Interior");
            m.SetColor("_BaseColor", Lin(r, g, b));
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Gloss", gloss);
            m.SetFloat("_Strip", strip ? 1 : 0);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Screen(string name, Texture texture, float brightness)
        {
            var m = Get(name, "Universal Render Pipeline/Unlit");
            m.SetColor("_BaseColor", new Color(brightness, brightness, brightness, 1));
            m.SetTexture("_BaseMap", texture ? texture : Texture2D.blackTexture);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Abstract dim road map for the centre screen.</summary>
        static Texture2D MapTexture()
        {
            const string path = Folder + "/CenterMap.asset";
            var found = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (found) return found;
            var t = new Texture2D(256, 128, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            for (var y = 0; y < 128; y++)
            for (var x = 0; x < 256; x++)
            {
                var c = new Color(0.025f, 0.035f, 0.055f, 1);
                if ((x + (int)(14 * Mathf.Sin(y * 0.05f))) % 47 < 2 || (y + x / 5) % 37 < 2) c = new Color(0.10f, 0.15f, 0.22f, 1);
                if (Mathf.Abs(x - (96 + 40 * Mathf.Sin(y * 0.032f))) < 2.5f) c = new Color(0.15f, 0.55f, 0.95f, 1);
                if (y > 112) c = new Color(0.06f, 0.08f, 0.11f, 1);
                t.SetPixel(x, y, c);
            }
            t.Apply();
            AssetDatabase.CreateAsset(t, path);
            return t;
        }

        public static Material Glow(string name, Color hdr, bool billboard, int shape = 0, float pull = 0, float directional = 0)
        {
            var m = Get(name, "CarZoom/Glow");
            m.SetColor("_Color", hdr);
            m.SetFloat("_Billboard", billboard ? 1 : 0);
            m.SetFloat("_Shape", shape);
            m.SetFloat("_Pull", pull);
            m.SetFloat("_Directional", directional);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Material Streak(string name, Color hdr, float width)
        {
            var m = Get(name, "CarZoom/Streak");
            m.SetColor("_Color", hdr);
            m.SetFloat("_Width", width);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Material TrafficPaint(string name, Color linear) => Paint(linear, "Paint_" + name);

        static Material NoReflection(Material m)
        {
            m.SetFloat("_EnvironmentReflections", 0);
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.SetFloat("_SpecularHighlights", 0);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            return m;
        }
    }
}
