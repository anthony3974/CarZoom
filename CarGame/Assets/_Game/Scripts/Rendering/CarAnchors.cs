using UnityEngine;

namespace CarGame.Rendering
{
    /// <summary>Points and renderer groups on a generated car, filled in by the prefab builder.</summary>
    public class CarAnchors : MonoBehaviour
    {
        public Vector3 eye;
        public Renderer[] interiorHigh = new Renderer[0];
        public Renderer[] interiorLow = new Renderer[0];
        public Renderer mirrorRear, mirrorLeft, mirrorRight;
        public Vector3 mirrorLeftPosition, mirrorRightPosition;
        /// <summary>The right-hand indicator lamps; the left ones are mirrored in x.</summary>
        public Vector3 indicatorRear, indicatorFront;

        /// <summary>Shows one cockpit detail level, or none (traffic and chase view).</summary>
        public void ShowInterior(bool visible, bool lowDetail = false)
        {
            // Screens and the rear mirror belong to both lists, so switch everything off first.
            foreach (var r in interiorHigh) r.enabled = false;
            foreach (var r in interiorLow) r.enabled = false;
            if (visible)
                foreach (var r in lowDetail ? interiorLow : interiorHigh) r.enabled = true;
        }
    }
}
