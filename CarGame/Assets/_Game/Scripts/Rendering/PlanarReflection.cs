using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CarGame.Rendering
{
    /// <summary>
    /// Mirrors the view in a horizontal road plane and publishes it for the wet road shader.
    /// Exact for a flat road. The road layer is left out of the mirrored render.
    /// </summary>
    [RequireComponent(typeof(Camera)), DefaultExecutionOrder(200)]
    public class PlanarReflection : MonoBehaviour
    {
        public float planeHeight;
        [Range(0.1f, 1f)] public float resolutionScale = 0.5f;
        public LayerMask excluded = (1 << 8) | (1 << 10); // road and cockpit
        [Tooltip("Left out as well at speed, when the road shader draws the lamp reflections itself")]
        public LayerMask excludedMoving = 1 << 11; // street lamps and their halos
        /// <summary>Turn off to drive rendering by hand (command-line renders).</summary>
        public bool renderEveryFrame = true;

        static readonly int TextureId = Shader.PropertyToID("_PlanarReflectionTex");
        static readonly int ValidId = Shader.PropertyToID("_PlanarValid");

        Camera mirror;
        RenderTexture texture;
        // Drawn into with several samples per pixel, then resolved into the texture. Thin bright
        // shapes such as distant tail lamps otherwise flash as they cross pixel rows.
        RenderTexture samples;

        void LateUpdate()
        {
            if (renderEveryFrame) Render(GetComponent<Camera>(), Screen.width, Screen.height);
        }

        public void Render(Camera source, int width, int height)
        {
            EnsureResources(Mathf.Max(1, (int)(width * resolutionScale)), Mathf.Max(1, (int)(height * resolutionScale)));
            mirror.CopyFrom(source);
            mirror.enabled = false;
            mirror.targetTexture = null;
            mirror.cullingMask = source.cullingMask & ~excluded;
            if (Shader.GetGlobalFloat("_RoadTravel") > 0) mirror.cullingMask &= ~excludedMoving;
            mirror.aspect = (float)width / height;

            var reflect = Matrix4x4.identity;
            reflect.m11 = -1;
            reflect.m13 = 2 * planeHeight;
            mirror.transform.position = reflect.MultiplyPoint(source.transform.position);
            mirror.transform.rotation = Quaternion.LookRotation(
                Vector3.Reflect(source.transform.forward, Vector3.up),
                Vector3.Reflect(source.transform.up, Vector3.up));
            mirror.worldToCameraMatrix = source.worldToCameraMatrix * reflect;
            mirror.projectionMatrix = Matrix4x4.Perspective(source.fieldOfView, mirror.aspect,
                source.nearClipPlane, source.farClipPlane);

            Shader.SetGlobalFloat(ValidId, 0);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = samples };
            GL.invertCulling = true;
            RenderPipeline.SubmitRenderRequest(mirror, request);
            GL.invertCulling = false;
            samples.ResolveAntiAliasedSurface(texture);
            texture.GenerateMips();

            Shader.SetGlobalTexture(TextureId, texture);
            Shader.SetGlobalFloat(ValidId, 1);
        }

        void EnsureResources(int width, int height)
        {
            if (!mirror)
            {
                var go = new GameObject("PlanarReflectionCamera") { hideFlags = HideFlags.HideAndDontSave };
                mirror = go.AddComponent<Camera>();
                mirror.enabled = false;
                var data = go.AddComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = false;
                data.renderShadows = false;
            }
            if (texture && texture.width == width && texture.height == height) return;
            if (texture) texture.Release();
            if (samples) samples.Release();
            samples = new RenderTexture(width, height, 24, RenderTextureFormat.DefaultHDR)
            {
                name = "PlanarReflectionSamples",
                antiAliasing = 4
            };
            samples.Create();
            texture = new RenderTexture(width, height, 0, RenderTextureFormat.DefaultHDR)
            {
                name = "PlanarReflection",
                useMipMap = true,
                autoGenerateMips = false,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.Create();
        }

        void OnDisable()
        {
            Shader.SetGlobalFloat(ValidId, 0);
            if (texture) texture.Release();
            if (samples) samples.Release();
            if (mirror) DestroyImmediate(mirror.gameObject);
            texture = null;
            samples = null;
            mirror = null;
        }
    }
}
