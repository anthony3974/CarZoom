// Soft contact shadow under a car, multiplied onto the road.
Shader "CarZoom/BlobShadow"
{
    Properties { _Strength ("Strength", Range(0, 1)) = 0.82 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" "RenderType" = "Transparent" }
        Blend DstColor Zero
        ZWrite Off
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Strength;
            CBUFFER_END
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
                float r = pow(pow(q.x, 4) + pow(q.y, 4), 0.25);
                float shade = (1 - smoothstep(0.45, 1.0, r)) * _Strength;
                return half4((1 - shade).xxx, 1);
            }
            ENDHLSL
        }
    }
}
