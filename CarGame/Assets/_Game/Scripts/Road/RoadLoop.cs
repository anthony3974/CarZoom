using System.Linq;
using UnityEngine;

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

        public static void Build(Transform environment)
        {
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
                if (item.name == "FarDot" || position.z < TileStart || position.z >= TileStart + Period)
                {
                    item.gameObject.SetActive(false);
                    continue;
                }
                foreach (var copies in new[] { -1, 1, 2 })
                {
                    var copy = Object.Instantiate(item.gameObject, environment);
                    copy.name = item.name;
                    copy.transform.position = position + Vector3.forward * (copies * Period);
                }
            }
        }
    }
}
