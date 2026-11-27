// Mirror glass: shows its render texture flipped left to right.
Shader "CarZoom/Mirror"
{
    Properties
    {
        [PerRendererData] _MirrorTex ("Mirror view", 2D) = "black" {}
        _Dim ("Reflectivity", Range(0, 1)) = 0.9
    }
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
                float _Dim;
            CBUFFER_END
            TEXTURE2D(_MirrorTex);
            SAMPLER(sampler_MirrorTex);
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float4 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.uv = uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 q = abs(i.uv * 2 - 1);
                float edge = 1 - smoothstep(0.86, 1.0, pow(pow(q.x, 8) + pow(q.y, 8), 0.125));
                half3 c = SAMPLE_TEXTURE2D(_MirrorTex, sampler_MirrorTex, float2(1 - i.uv.x, i.uv.y)).rgb;
                return half4(c * _Dim * lerp(0.15, 1.0, edge), 1);
            }
            ENDHLSL
        }
    }
}
