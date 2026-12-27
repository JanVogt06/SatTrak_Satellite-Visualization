#ifndef SATTRAK_ATMOSPHERE_INCLUDED
#define SATTRAK_ATMOSPHERE_INCLUDED

#define AIR_SCALE_HEIGHT 8000.0
#define DAY_EXPOSURE 1.35

float4 _AtmosphereCenter;
float4 _AtmosphereSun;
float4 _AtmosphereHaze;
float4 _AtmosphereZenith;
float _AtmosphereCameraHeight;
float _AtmosphereDensity;

float3 _EarthAxisX;
float3 _EarthAxisY;
float3 _EarthAxisZ;
float _DayNightAmount;
half _CityLightAmount;
TEXTURE2D(_CityLights);
SAMPLER(sampler_CityLights);

float4 _CityLights_TexelSize;

half SoftLights(float2 uv)
{
    float2 texel = uv * _CityLights_TexelSize.zw - 0.5;
    float2 f = frac(texel);
    float2 base = texel - f;
    float2 g0 = (1.0 - f) * (1.0 - f) * (1.0 - f) / 6.0;
    float2 g1 = (4.0 - 6.0 * f * f + 3.0 * f * f * f) / 6.0;
    float2 g3 = f * f * f / 6.0;
    float2 g2 = 1.0 - g0 - g1 - g3;
    float2 low = g0 + g1;
    float2 high = g2 + g3;
    float2 a = (base + g1 / low - 0.5) * _CityLights_TexelSize.xy;
    float2 b = (base + g3 / high + 1.5) * _CityLights_TexelSize.xy;
    half4 taps = half4(SAMPLE_TEXTURE2D_LOD(_CityLights, sampler_CityLights, a, 0).r,
                       SAMPLE_TEXTURE2D_LOD(_CityLights, sampler_CityLights, float2(b.x, a.y), 0).r,
                       SAMPLE_TEXTURE2D_LOD(_CityLights, sampler_CityLights, float2(a.x, b.y), 0).r,
                       SAMPLE_TEXTURE2D_LOD(_CityLights, sampler_CityLights, b, 0).r);
    return dot(taps, half4(low.x * low.y, high.x * low.y, low.x * high.y, high.x * high.y));
}

half3 CityLights(float3 positionWS)
{
    float3 up = normalize(positionWS - _AtmosphereCenter.xyz);
    half night = smoothstep(0.02, -0.16, dot(up, _AtmosphereSun.xyz)) * _DayNightAmount * _CityLightAmount;
    if (night <= 0.0) return 0;

    float2 uv = float2(atan2(dot(up, _EarthAxisY), dot(up, _EarthAxisX)) * 0.15915494 + 0.5,
                       asin(clamp(dot(up, _EarthAxisZ), -1.0, 1.0)) * 0.31830989 + 0.5);
    float2 along = ddx(uv);
    float2 across = ddy(uv);
    along.x -= round(along.x);
    across.x -= round(across.x);
    half light = length(along * _CityLights_TexelSize.zw) < 0.6
        ? SoftLights(uv)
        : SAMPLE_TEXTURE2D_GRAD(_CityLights, sampler_CityLights, uv, along, across).r;
    return lerp(half3(1.0, 0.52, 0.18), half3(1.0, 0.86, 0.62), light) * (light * (0.55 + light)) * night;
}

half DayAmount()
{
    return _AtmosphereSun.w;
}

float3 SurfaceUp(float3 positionWS)
{
    return normalize(positionWS - _AtmosphereCenter.xyz);
}

half3 GroundLight(half3 normalWS, half3 up)
{
    half3 sun = normalize(_AtmosphereSun.xyz + up * 0.45);
    half facing = saturate(dot(normalWS, sun));
    half sky = 0.5 + 0.5 * dot(normalWS, up);
    half3 day = sky * half3(0.42, 0.46, 0.52) + facing * half3(0.98, 0.93, 0.84);
    half3 night = (0.35 + 0.65 * sky) * half3(0.045, 0.060, 0.105);
    return lerp(night, day, DayAmount());
}

half3 ApplyHaze(half3 color, float3 positionWS)
{
    float distance = length(positionWS - _WorldSpaceCameraPos);
    float height = max(length(positionWS - _AtmosphereCenter.xyz) - _AtmosphereCenter.w, 0.0);
    float a = exp(-height / AIR_SCALE_HEIGHT);
    float b = exp(-max(_AtmosphereCameraHeight, 0.0) / AIR_SCALE_HEIGHT);
    float span = _AtmosphereCameraHeight - height;
    float mean = abs(span) < 50.0 ? a : AIR_SCALE_HEIGHT * (a - b) / span;
    half amount = 1.0 - exp(-distance * mean * _AtmosphereDensity);
    return lerp(color, _AtmosphereHaze.rgb, amount) * lerp(1.0, DAY_EXPOSURE, DayAmount());
}

#endif
