using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CarGame.Rendering
{
    /// <summary>
    /// Live mirrors rendered into textures. On phones: small textures, one mirror per frame at
    /// most, each refreshed at a capped rate. On PC: larger textures every frame.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class MirrorRig : MonoBehaviour
    {
        public CarAnchors car;
        public CameraRig cameraRig;
        public bool renderEveryFrame = true;
        [Tooltip("Use the phone settings even on PC, to preview them.")]
        public bool forceMobile;
        [Range(15, 30)] public float mobileRate = 20;

        static readonly Vector2Int PcRear = new Vector2Int(768, 192), PcSide = new Vector2Int(512, 256);
        static readonly Vector2Int PhoneRear = new Vector2Int(256, 72), PhoneSide = new Vector2Int(192, 96);
        static readonly int TextureId = Shader.PropertyToID("_MirrorTex");
        static readonly int PlanarValidId = Shader.PropertyToID("_PlanarValid");

        class Mirror { public Camera view; public RenderTexture texture; public Renderer glass; public float due; }

        Mirror[] mirrors;
        int next;

        public bool Mobile => forceMobile || Application.isMobilePlatform;
        public RenderTexture Texture(int index) => mirrors?[index].texture;

        void LateUpdate()
        {
            if (!renderEveryFrame || !car || (cameraRig && cameraRig.mode != CameraMode.Cockpit)) return;
            Prepare();
            if (!Mobile) { RenderAll(); return; }
            for (var n = 0; n < mirrors.Length; n++)
            {
                var m = mirrors[(next + n) % mirrors.Length];
                if (Time.unscaledTime < m.due) continue;
                m.due = Time.unscaledTime + 1f / mobileRate;
                next = (next + n + 1) % mirrors.Length;
                Render(m);
                break;
            }
        }

        public void RenderAll()
        {
            Prepare();
            foreach (var m in mirrors) Render(m);
        }

        void Prepare()
        {
            var rear = Mobile ? PhoneRear : PcRear;
            var side = Mobile ? PhoneSide : PcSide;
            if (mirrors != null && mirrors[0].texture && mirrors[0].texture.width == rear.x) return;
            Release();
            var root = car.transform;
            const int hero = (1 << 9) | (1 << 10);
            // The rear view looks out from behind the rear window; side views see the car's own flank.
            mirrors = new[]
            {
                Build("Rear", car.mirrorRear, rear, root.TransformPoint(new Vector3(0, 1.16f, -2.35f)),
                    root.rotation * Quaternion.Euler(3.0f, 180, 0), 14f, ~hero),
                Build("Left", car.mirrorLeft, side, root.TransformPoint(car.mirrorLeftPosition + new Vector3(-0.03f, 0, -0.03f)),
                    root.rotation * Quaternion.Euler(4.0f, 180 + 13, 0), 17f, ~(1 << 10)),
                Build("Right", car.mirrorRight, side, root.TransformPoint(car.mirrorRightPosition + new Vector3(0.03f, 0, -0.03f)),
                    root.rotation * Quaternion.Euler(4.0f, 180 - 13, 0), 17f, ~(1 << 10)),
            };
        }

        Mirror Build(string name, Renderer glass, Vector2Int size, Vector3 position, Quaternion rotation, float fov, int mask)
        {
            var go = new GameObject("Mirror" + name) { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetPositionAndRotation(position, rotation);
            // Fixed to the car, not to the viewer's camera, which moves about inside it.
            go.transform.SetParent(car.transform, true);
            var view = go.AddComponent<Camera>();
            view.enabled = false;
            view.fieldOfView = fov;
            view.aspect = (float)size.x / size.y;
            view.nearClipPlane = 0.05f;
            view.farClipPlane = Mobile ? 180 : 500;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Camera.main ? Camera.main.backgroundColor : Color.black;
            view.cullingMask = mask;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            var texture = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.DefaultHDR) { name = "Mirror" + name };
            texture.Create();
            var block = new MaterialPropertyBlock();
            block.SetTexture(TextureId, texture);
            glass.SetPropertyBlock(block);
            return new Mirror { view = view, texture = texture, glass = glass };
        }

        void Render(Mirror m)
        {
            // The planar reflection belongs to the main camera, so mirrors use the road's fallback.
            Shader.SetGlobalFloat(PlanarValidId, 0);
            RenderPipeline.SubmitRenderRequest(m.view, new UniversalRenderPipeline.SingleCameraRequest { destination = m.texture });
        }

        void Release()
        {
            if (mirrors == null) return;
            foreach (var m in mirrors)
            {
                if (m.glass) m.glass.SetPropertyBlock(null);
                if (m.texture) m.texture.Release();
                if (m.view) DestroyImmediate(m.view.gameObject);
            }
            mirrors = null;
        }

        void OnDisable() => Release();
    }
}
