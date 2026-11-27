using UnityEngine;

namespace CarGame.Rendering
{
    /// <summary>A selectable grade: colour lookup table, vignette and cockpit accent colour.</summary>
    [CreateAssetMenu(menuName = "CarZoom/Look Preset")]
    public class LookPreset : ScriptableObject
    {
        public string title;
        [Tooltip("1024x32 linear lookup table. Empty means no grade.")]
        public Texture2D lookup;
        [Range(0, 1)] public float vignette = 0.2f;
        [ColorUsage(false, true)] public Color accent = Color.black;
    }
}
