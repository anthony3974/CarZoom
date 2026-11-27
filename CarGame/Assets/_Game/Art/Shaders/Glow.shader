// Additive glow: camera-facing halos, and flat pools of light lying on the road.
// Replaces real-time lights.
Shader "CarZoom/Glow"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1, 1, 1, 1)
        [Toggle] _Billboard ("Face the camera", Float) = 1
        [Enum(Halo,0,Pool,1,Headlight,2)] _Shape ("Shape", Float) = 0
        _Pull ("Pull toward camera (m)", Float) = 0
        _Directional ("Only visible from the front (+Z)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Billboard, _Shape, _Pull, _Directional;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fade : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.uv = v.uv;
                o.fade = 1;
                if (_Billboard > 0.5)
                {
                    float3 centre = TransformObjectToWorld(float3(0, 0, 0));
                    float3 toCamera = normalize(GetCameraPositionWS() - centre);
                    float3 forward = normalize(TransformObjectToWorldDir(float3(0, 0, 1)));
                    o.fade = lerp(1, smoothstep(0.0, 0.55, dot(toCamera, forward)), _Directional);
                    float2 size = float2(length(TransformObjectToWorldDir(float3(1, 0, 0), false)),
                                         length(TransformObjectToWorldDir(float3(0, 1, 0), false)));
                    float3 view = TransformWorldToView(centre + toCamera * _Pull);
                    view.xy += v.positionOS.xy * size;
                    o.positionCS = TransformWViewToHClip(view);
                }
                else
                    o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 q = i.uv * 2 - 1;
                float a;
                if (_Shape < 0.5)
                {
                    // Tight core plus a soft wide skirt that reaches zero at the quad edge.
                    float r = length(q);
                    a = (0.65 * exp(-r * r * 18) + 0.35 * exp(-r * r * 3.5)) * saturate(1 - r);
                }
                else if (_Shape < 1.5)
                {
                    float r = length(q);
                    a = pow(saturate(1 - r * r), 2.0);
                }
                else
                {
                    // v runs away from the car: two merging lobes that spread and fade with distance.
                    float d = i.uv.y;
                    float spread = lerp(0.30, 0.95, d);
                    float across = exp(-pow((q.x - 0.22) / spread, 2) * 2.5) + exp(-pow((q.x + 0.22) / spread, 2) * 2.5);
                    a = across * 0.6 * smoothstep(0.0, 0.16, d) * pow(saturate(1 - d), 1.6) * saturate(1.15 - abs(q.x));
                }
                return half4(_Color.rgb * a * i.fade, 0);
            }
            ENDHLSL
        }
    }
}
