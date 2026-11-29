// Wet-road reflection of one lamp, for devices without the planar reflection (phones).
// The object sits at the light; the quad is laid on the road where a viewer sees its reflection
// and stretched toward them. Hidden unless _StreakStrength is above zero.
Shader "CarZoom/Streak"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1, 0.7, 0.3, 1)
        _Width ("Width (m)", Float) = 0.5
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
                float _Width;
            CBUFFER_END
            float _StreakStrength;
            float _RoadTravel; // metres the viewer moves along the road in one frame
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float strength : TEXCOORD2;
            };

            // Where along the quad the true mirror point sits.
            static const float Peak = 0.37;

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float3 lamp = TransformObjectToWorld(float3(0, 0, 0));
                float3 eye = GetCameraPositionWS();
                if (_StreakStrength <= 0 || lamp.y <= 0 || eye.y <= 0)
                    return o; // all corners at one point: nothing is drawn
                // Share of the way from the viewer to the lamp at which the mirror image meets the road.
                float t = eye.y / (eye.y + lamp.y);
                float2 toLamp = lamp.xz - eye.xz;
                float along = t * lerp(0.55, 1.75, v.uv.y);
                float2 side = normalize(float2(toLamp.y, -toLamp.x) + 1e-5);
                float2 ground = eye.xz + toLamp * min(along, 0.98) + side * v.positionOS.x * _Width;
                o.positionWS = float3(ground.x, 0.011, ground.y);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                float reach = length(toLamp) * t;
                float ndv = eye.y / sqrt(eye.y * eye.y + reach * reach);
                // Street lamps hand over to the road shader's steady ribbon at speed; tail lamps stay.
                float steady = lamp.y > 3 ? 1 - saturate(_RoadTravel / 0.12) : 1;
                // Tail lamps face backward: their reflection fades out for a viewer beside or ahead.
                float2 back = TransformObjectToWorldDir(float3(0, 0, -1)).xz;
                float facing = lamp.y > 3 ? 1 : smoothstep(0.0, 0.35, dot(normalize(-toLamp + 1e-5), back));
                o.strength = facing * steady * _StreakStrength * (0.035 + 0.965 * pow(1 - ndv, 4.0)) * saturate(1 - reach / 120);
                return o;
            }

            float Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            // The same noise repeating every `cells` steps along the road, for the looping drive.
            float LoopNoise(float2 p, float cells)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float row0 = i.y - cells * floor(i.y / cells);
                float row1 = (i.y + 1) - cells * floor((i.y + 1) / cells);
                return lerp(lerp(Hash(float2(i.x, row0)), Hash(float2(i.x + 1, row0)), f.x),
                            lerp(Hash(float2(i.x, row1)), Hash(float2(i.x + 1, row1)), f.x), f.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float x = i.uv.x * 2 - 1;
                float y = i.uv.y;
                float lengthwise = y < Peak ? smoothstep(0, Peak, y) : 1 - smoothstep(Peak, 1, y);
                float across = exp(-x * x * 4) * saturate(1 - x * x);
                // Broken up by the uneven surface.
                // Drawn out along the road at speed, so it does not flicker.
                float2 at = i.positionWS.xz;
                float noise = lerp(Noise(at * float2(3.0, 0.9)), LoopNoise(at * float2(3.0, 8.0 / 420), 8), saturate(_RoadTravel / 0.12));
                float broken = 0.45 + 1.1 * noise;
                // The road is only 14.5 m wide.
                float onRoad = saturate((7.2 - abs(i.positionWS.x)) * 4);
                return half4(_Color.rgb * (lengthwise * across * broken * onRoad * i.strength), 0);
            }
            ENDHLSL
        }
    }
}
