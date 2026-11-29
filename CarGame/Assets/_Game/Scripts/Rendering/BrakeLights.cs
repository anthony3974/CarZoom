using System.Collections.Generic;
using UnityEngine;

namespace CarGame.Rendering
{
    /// <summary>
    /// The tail lamps of one car: low while it drives, bright while it brakes. The lamps, their halos
    /// and their light on the road change together. The car gets its own copies of those materials,
    /// so no other car changes with it.
    /// </summary>
    public class BrakeLights
    {
        // Brightness of each material as a share of the one it was built with: driving, then braking.
        static readonly Dictionary<string, (string colour, float running, float braking)> Levels =
            new Dictionary<string, (string, float, float)>
            {
                { "LampRedGlow", ("_EmissionColor", 0.3f, 2.4f) },
                { "Glow_Tail", ("_Color", 0.3f, 2.5f) },
                { "Glow_TailBar", ("_Color", 0.5f, 1.5f) },
                { "Streak_Tail", ("_Color", 0.5f, 1.8f) },
                { "Pool_Tail", ("_Color", 0.5f, 3f) },
            };

        readonly List<(Material material, int colour, Color running, Color braking)> lamps =
            new List<(Material, int, Color, Color)>();

        public bool On { get; private set; }

        public BrakeLights(Transform car)
        {
            var copies = new Dictionary<Material, Material>();
            foreach (var renderer in car.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                var changed = false;
                for (var i = 0; i < materials.Length; i++)
                {
                    var source = materials[i];
                    if (!source || !Levels.TryGetValue(source.name, out var level)) continue;
                    if (!copies.TryGetValue(source, out var copy))
                    {
                        copy = copies[source] = new Material(source);
                        var id = Shader.PropertyToID(level.colour);
                        var built = source.GetColor(id);
                        lamps.Add((copy, id, built * level.running, built * level.braking));
                    }
                    materials[i] = copy;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
            Apply();
        }

        public void Set(bool braking)
        {
            if (braking == On) return;
            On = braking;
            Apply();
        }

        void Apply()
        {
            foreach (var lamp in lamps) lamp.material.SetColor(lamp.colour, On ? lamp.braking : lamp.running);
        }
    }
}
