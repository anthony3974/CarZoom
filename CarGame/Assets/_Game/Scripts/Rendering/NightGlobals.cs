using UnityEngine;

namespace CarGame.Rendering
{
    /// <summary>Shader values shared by the whole night scene.</summary>
    [ExecuteAlways]
    public class NightGlobals : MonoBehaviour
    {
        public Texture2D bakedLight;
        [Tooltip("Left edge, 1 / width, 1 / period, strength")]
        public Vector4 bakedLightMap;
        [Tooltip("The baked light averaged along the road, used at speed")]
        public Texture2D bakedLightAverage;
        [Tooltip("Lamp rows: distance from the centre line, height")]
        public Vector4 lampRow;
        [ColorUsage(false, true)] public Color cabinLight = new Color(0.5f, 0.42f, 0.32f);

        void OnEnable() => Apply();
        void OnValidate() => Apply();

        public void Apply()
        {
            Shader.SetGlobalTexture("_RoadLightTex", bakedLight ? bakedLight : Texture2D.blackTexture);
            Shader.SetGlobalVector("_RoadLightMap", bakedLightMap);
            Shader.SetGlobalTexture("_RoadLightAverageTex", bakedLightAverage ? bakedLightAverage : Texture2D.blackTexture);
            Shader.SetGlobalVector("_LampRow", lampRow);
            Shader.SetGlobalColor("_CabinLight", cabinLight);
        }
    }
}
