// Surface check: stripes of a virtual striped room reflected in the paint. Kinks and ripples
// in the surface show up as kinks and ripples in the stripes.
Shader "CarZoom/Zebra"
{
    Properties { _Bands ("Bands", Float) = 11 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Bands;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 v = normalize(GetCameraPositionWS() - i.positionWS);
                float3 r = reflect(-v, normalize(i.normalWS));
                // Horizontal tubes running along the car.
                float angle = atan2(r.y, r.x) / PI;
                float x = angle * _Bands;
                // Width from the reflection vector, so the atan2 seam does not draw a dashed line.
                float aa = max(_Bands * length(fwidth(r.xy)) / (PI * max(length(r.xy), 0.05)), 1e-4);
                float stripe = smoothstep(-aa, aa, abs(frac(x) - 0.5) - 0.25);
                return half4(lerp(0.02, 0.85, stripe).xxx, 1);
            }
            ENDHLSL
        }
    }
}
