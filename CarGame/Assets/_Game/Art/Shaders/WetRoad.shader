// Flat wet asphalt: procedural lane paint and puddles, baked lamp light, fresnel gloss.
// With a planar reflection (PC) the gloss shows the scene, stretched into vertical streaks;
// without one (phones, mirrors) it falls back to the reflection probe.
Shader "CarZoom/WetRoad"
{
    Properties
    {
        _BaseColor ("Asphalt", Color) = (0.018, 0.017, 0.016, 1)
        _PaintColor ("Lane paint", Color) = (0.50, 0.50, 0.47, 1)
        _Ambient ("Ambient", Color) = (0.10, 0.10, 0.12, 1)
        _Wetness ("Wetness", Range(0, 1)) = 0.75
        _Reflection ("Reflection strength", Range(0, 4)) = 1.5
        _Streak ("Vertical streak", Range(0, 0.12)) = 0.050
        _Ripple ("Surface ripple", Range(0, 0.05)) = 0.010
        _Fallback ("Probe reflection when there is no planar", Range(0, 1)) = 0.18
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor, _PaintColor, _Ambient;
            float _Wetness, _Reflection, _Streak, _Ripple, _Fallback;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "BakedLight.hlsl"

            TEXTURE2D(_PlanarReflectionTex);
            SAMPLER(sampler_PlanarReflectionTex);
            float _PlanarValid;
            float4 _LampRow;   // x: distance of each lamp row from the centre line, y: lamp height

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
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

            // Noise that repeats along the road every `cells` lattice steps, so that a looping drive
            // has no seam.
            float LoopNoise(float2 p, float cells)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float row0 = i.y - cells * floor(i.y / cells);
                float row1 = (i.y + 1) - cells * floor((i.y + 1) / cells);
                return lerp(lerp(Hash(float2(i.x, row0)), Hash(float2(i.x + 1, row0)), f.x),
                            lerp(Hash(float2(i.x, row1)), Hash(float2(i.x + 1, row1)), f.x), f.y);
            }

            // Anti-aliased stripe of half width w centred at distance d. The filter width is passed
            // in, taken from a continuous coordinate: the derivative of a repeating one jumps where
            // it wraps and draws a stray line there.
            float Stripe(float d, float w, float aa)
            {
                return 1 - smoothstep(w - aa, w + aa, abs(d));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.positionWS.xz;
                float pixel = max(length(fwidth(p)), 1e-4);

                float2 aa = max(fwidth(p), 1e-4);
                float dashed = max(Stripe(p.x - 1.8, 0.075, aa.x), Stripe(p.x + 1.8, 0.075, aa.x));
                dashed *= Stripe(frac(p.y / 12.0) * 12.0 - 2.0, 1.5, aa.y);   // short dashes, long gaps
                float solid = max(Stripe(p.x - 5.5, 0.09, aa.x), Stripe(p.x + 5.5, 0.09, aa.x));
                float paint = max(dashed, solid);

                // Anything that changes along the road within a few frames of travel boils on screen.
                // At speed the surface detail is swapped for the same detail drawn far out along the road.
                float moving = saturate(_RoadTravel / 0.12);

                float broad = lerp(Noise(p * float2(0.55, 0.18)), LoopNoise(p * float2(0.55, 5.0 / 420), 5), moving);
                float fine = lerp(Noise(p * 1.7), LoopNoise(p * float2(1.7, 8.0 / 420), 8), moving);
                float puddle = smoothstep(0.46, 0.72, broad * 0.7 + fine * 0.3);
                float wet = saturate(lerp(_Wetness * 0.55, 1.0, puddle * _Wetness));

                // Grain fades out with distance to avoid sparkling.
                float grain = (Noise(p * 38) - 0.5) * saturate(1 - pixel * 18) * (1 - moving);
                float2 slope = float2(Noise(p * 9 + 11.3), Noise(p * 9 + 47.1)) - 0.5;
                float2 along = p * float2(9, 6.0 / 420);
                float2 drawn = float2(LoopNoise(along + 11.3, 6), LoopNoise(along + 47.1, 6)) - 0.5;
                slope = lerp(slope, drawn, moving);
                slope *= saturate(1 - pixel * 5) * (1 - 0.8 * puddle);
                float3 normalWS = normalize(float3(slope.x * 0.16, 1, slope.y * 0.16));
                float smoothness = lerp(0.40, 0.88, wet) - grain * 0.15;
                float rough = 1 - smoothness;

                float3 lamps = LampLight(i.positionWS);
                float3 albedo = _BaseColor.rgb * (1 + grain * 0.9) * lerp(1.0, 0.65, wet);
                albedo = lerp(albedo, _PaintColor.rgb * lerp(1.0, 0.8, wet), paint);
                // Paint is retroreflective, so it reads brighter than the asphalt even between lamps.
                float3 colour = albedo * (_Ambient.rgb * (1 + 1.4 * paint) + lamps);

                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float ndv = saturate(dot(float3(0, 1, 0), view));
                float fresnel = 0.035 + 0.965 * pow(1 - ndv, 4.0);
                float3 reflected;
                if (_PlanarValid > 0.5)
                {
                    float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                    uv += slope * _Ripple * (0.4 + rough);
                    float3 sum = 0;
                    float total = 0;
                    float jitter = Hash(i.positionCS.xy) - 0.5;
                    // At speed, read a mip level at least as coarse as the gap between samples (up
                    // to 0.0121 of the screen height), or a small tail lamp slips between them and
                    // strobes as it moves.
                    float width, height;
                    _PlanarReflectionTex.GetDimensions(width, height);
                    float floorMip = moving * max(2.5, log2(height * 0.014));
                    for (int s = -9; s <= 9; s++)
                    {
                        float o = (s + jitter * 0.8) / 9.0;
                        float weight = exp(-o * o * 2.5);
                        // At speed the streak is longer and softer: small bright reflections that
                        // cross many pixels a frame would otherwise blink.
                        float2 tap = uv + float2(o * rough * 0.012, o * _Streak * (0.25 + rough * 1.6) * (1 + 0.8 * moving));
                        sum += SAMPLE_TEXTURE2D_LOD(_PlanarReflectionTex, sampler_PlanarReflectionTex,
                                                    saturate(tap), max(rough * 5.0, floorMip)).rgb * weight;
                        total += weight;
                    }
                    reflected = sum / total;
                }
                else
                {
                    reflected = _Fallback * GlossyEnvironmentReflection(reflect(-view, normalWS), i.positionWS, rough,
                                                                        1.0h, GetNormalizedScreenSpaceUV(i.positionCS));
                }
                if (moving > 0 && _LampRow.y > 0)
                {
                    // At speed the lamps of a row smear into one steady ribbon of reflection. Follow
                    // the reflected view ray up to lamp height and see how close it passes to a row.
                    float3 ray = float3(-view.x, max(view.y, 0.02), -view.z);
                    float2 hit = p + ray.xz * (_LampRow.y / ray.y);
                    float miss = abs(hit.x) - _LampRow.x + slope.x * 3.5;
                    float spread = 0.7 + 0.012 * length(hit - p);
                    float far = saturate(1 - (length(hit - p) - 150) / 150);
                    reflected += float3(1.0, 0.62, 0.27) * (0.5 * moving * far * exp(-miss * miss / (spread * spread)));
                }
                colour += reflected * fresnel * _Reflection * lerp(0.35, 1.0, wet) * (1 - 0.6 * paint);
                return half4(colour, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half Frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag(float4 positionCS : SV_POSITION) : SV_Target { return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
