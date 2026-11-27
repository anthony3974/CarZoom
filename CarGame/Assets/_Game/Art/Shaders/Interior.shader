// Cockpit surfaces lit from baked vertex colours: red = ambient, green = accent LED spill.
Shader "CarZoom/Interior"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (0.02, 0.02, 0.022, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.4
        _Gloss ("Reflection amount", Range(0, 1)) = 0.2
        [Toggle] _Strip ("Is an accent LED strip", Float) = 0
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Smoothness, _Gloss, _Strip;
            CBUFFER_END
            float4 _AccentColor;   // set by the look preset
            float4 _CabinLight;    // street light reaching the cabin
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 colour : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 light : TEXCOORD2;
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.light = v.colour.rg;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                if (_Strip > 0.5) return half4(_AccentColor.rgb * 2.2, 1);
                float3 n = normalize(i.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                // Light falls in through the windscreen: from above and ahead.
                float sky = saturate(dot(n, normalize(float3(0, 0.85, 0.35))) * 0.5 + 0.5);
                half3 colour = _BaseColor.rgb * _CabinLight.rgb * i.light.r * (0.25 + 1.5 * sky * sky);
                colour += (_BaseColor.rgb + 0.012) * _AccentColor.rgb * i.light.g * 1.4;
                float fresnel = 0.03 + 0.97 * pow(1 - saturate(dot(n, view)), 5);
                half3 env = GlossyEnvironmentReflection(reflect(-view, n), i.positionWS, 1 - _Smoothness, 1.0h,
                                                        GetNormalizedScreenSpaceUV(i.positionCS));
                colour += env * fresnel * _Gloss * i.light.r;
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
