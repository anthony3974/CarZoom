// Static roadside surfaces: ambient plus the baked lamp light. No real-time lights.
Shader "CarZoom/LampLit"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (0.2, 0.2, 0.2, 1)
        _Ambient ("Ambient", Color) = (0.02, 0.02, 0.025, 1)
        _Response ("Lamp response", Range(0, 3)) = 1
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
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BakedLight.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _Ambient;
                float _Response;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                // Lamps hang over the road: tops and faces turned to the road catch the most.
                float toRoad = saturate(-sign(i.positionWS.x) * n.x);
                float facing = 0.25 + 0.75 * saturate(max(n.y, toRoad));
                float height = saturate(1 - i.positionWS.y / 9.0);
                half3 colour = _BaseColor.rgb * (_Ambient.rgb + LampLight(i.positionWS) * facing * height * _Response);
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
