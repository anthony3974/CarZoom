using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CarGame.Rendering
{
    /// <summary>Applies one of the look presets. G cycles through them.</summary>
    [ExecuteAlways]
    public class LookSelector : MonoBehaviour
    {
        /// <summary>Index of the chosen grade, A: warm yellow + magenta.</summary>
        public const int DefaultLook = 1;

        public Volume volume;
        public LookPreset[] presets = new LookPreset[0];
        public int selected = DefaultLook;

        static readonly int AccentId = Shader.PropertyToID("_AccentColor");

        // Also runs outside Play mode, so the editor shows the chosen grade.
        void Start() => Apply(selected);

        void Update()
        {
            if (!Application.isPlaying) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.gKey.wasPressedThisFrame && presets.Length > 0)
                Apply((selected + 1) % presets.Length);
        }

        public void Apply(int index)
        {
            if (presets.Length == 0 || !volume) return;
            selected = index;
            var preset = presets[index];
            // Play mode edits a copy of the profile; the editor renderer edits the shared one in memory.
            var profile = Application.isPlaying ? volume.profile : volume.sharedProfile;
            if (profile.TryGet(out ColorLookup lookup))
            {
                lookup.texture.Override(preset.lookup);
                lookup.contribution.Override(preset.lookup ? 1 : 0);
            }
            if (profile.TryGet(out Vignette vignette)) vignette.intensity.Override(preset.vignette);
            Shader.SetGlobalColor(AccentId, preset.accent);
        }
    }
}
