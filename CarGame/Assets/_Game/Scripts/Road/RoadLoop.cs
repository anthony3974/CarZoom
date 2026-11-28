using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarGame.Road
{
    /// <summary>
    /// An endless road from one stretch of scenery: one period is kept and copied behind and ahead,
    /// so that jumping back by a period looks the same. Cars are drawn within the first period.
    /// </summary>
    public static class RoadLoop
    {
        public const float Period = 420;      // three lamp patterns and a whole number of lane dashes
        const float TileStart = -170;         // the stretch of scenery that is repeated
        const float RoadCentre = 250, RoadLength = 1680; // covers one copy behind and two ahead

        /// <summary>Where a distance along the road is drawn.</summary>
        public static float Wrap(double s) => (float)(s - System.Math.Floor(s / Period) * Period);

        const float Chunk = Period / 4;

        /// <param name="streaks">Whether the road streaks that stand in for reflections are drawn.</param>
        public static void Build(Transform environment, bool streaks)
        {
            var solid = new List<MeshRenderer>();
            var separate = new List<Transform>();
            foreach (var item in environment.Cast<Transform>().ToArray())
            {
                var position = item.position;
                // The road and barriers are simply made long enough.
                if (item.name == "Road" || item.name.StartsWith("Parapet") || item.name == "Verge")
                {
                    item.position = new Vector3(position.x, position.y, RoadCentre);
                    // The road is a quad laid flat, so its length is the local y axis.
                    var scale = item.localScale;
                    if (item.name == "Road") scale.y = RoadLength; else scale.z = RoadLength;
                    item.localScale = scale;
                    continue;
                }
                // Distant dots stood in for lamps beyond the end of the road; real copies replace them.
                if (item.name == "FarDot" || position.z < TileStart || position.z >= TileStart + Period ||
                    (item.name == "Streak" && !streaks))
                {
                    item.gameObject.SetActive(false);
                    continue;
                }
                // Halos turn to the camera and streaks lie below their lamp: both need their own place.
                if (item.name == "Halo" || item.name == "Streak") separate.Add(item);
                else if (item.TryGetComponent(out MeshRenderer renderer)) solid.Add(renderer);
                else separate.Add(item);
            }
            separate.AddRange(Merge(environment, solid));
            foreach (var item in separate)
            foreach (var copies in new[] { -1, 1, 2 })
            {
                var copy = Object.Instantiate(item.gameObject, environment);
                copy.name = item.name;
                copy.transform.position = item.position + Vector3.forward * (copies * Period);
            }
        }

        /// <summary>
        /// Joins the solid scenery into one mesh for each material in each quarter of the period, so
        /// that hundreds of boxes cost a few dozen draw calls.
        /// </summary>
        static IEnumerable<Transform> Merge(Transform environment, List<MeshRenderer> pieces)
        {
            var groups = pieces.GroupBy(r => (material: r.sharedMaterial, layer: r.gameObject.layer,
                chunk: Mathf.FloorToInt((r.transform.position.z - TileStart) / Chunk)));
            foreach (var group in groups)
            {
                var origin = new Vector3(0, 0, TileStart + (group.Key.chunk + 0.5f) * Chunk);
                var toChunk = Matrix4x4.Translate(-origin);
                var parts = group.Select(r => new CombineInstance
                {
                    mesh = r.GetComponent<MeshFilter>().sharedMesh,
                    transform = toChunk * r.transform.localToWorldMatrix,
                }).ToArray();
                var mesh = new Mesh { name = "Scenery", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(parts, true, true);
                var go = new GameObject("Scenery") { layer = group.Key.layer };
                go.transform.SetParent(environment, false);
                go.transform.position = origin;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = group.Key.material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                foreach (var piece in group) piece.gameObject.SetActive(false);
                yield return go.transform;
            }
        }
    }
}
