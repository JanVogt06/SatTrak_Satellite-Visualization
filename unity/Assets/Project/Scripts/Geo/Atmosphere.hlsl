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
