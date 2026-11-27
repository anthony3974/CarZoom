// Street-lamp light baked once into a tiling top-down texture and shared by road and roadside.
#ifndef CARZOOM_BAKED_LIGHT
#define CARZOOM_BAKED_LIGHT

TEXTURE2D(_RoadLightTex);
SAMPLER(sampler_RoadLightTex);
float4 _RoadLightMap; // x: left edge, y: 1 / width, z: 1 / period, w: strength
TEXTURE2D(_RoadLightAverageTex); // the same light averaged along the road
float _RoadTravel;    // metres the viewer moves along the road in one frame

half3 LampLight(float3 positionWS)
{
    float2 uv = float2((positionWS.x - _RoadLightMap.x) * _RoadLightMap.y, positionWS.z * _RoadLightMap.z);
    uv.x = saturate(uv.x);
    half3 light = SAMPLE_TEXTURE2D(_RoadLightTex, sampler_RoadLightTex, uv).rgb;
    // At speed the pools would pass several times a second and read as blinking, so they are
    // mostly evened out.
    half3 average = SAMPLE_TEXTURE2D_LOD(_RoadLightAverageTex, sampler_RoadLightTex, float2(uv.x, 0.5), 0).rgb;
    light = lerp(light, average, 0.85 * saturate(_RoadTravel / 0.12));
    return light * _RoadLightMap.w;
}

#endif
