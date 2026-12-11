#ifndef WATER_UNDERWATER_SAMPLING_INCLUDED
#define WATER_UNDERWATER_SAMPLING_INCLUDED

#if !defined(SHADERGRAPH_PREVIEW)
TEXTURE2D_X(_WaterUnderwaterSegment);
TEXTURE2D_X(_WaterUnderwaterMedium);
SAMPLER(sampler_WaterUnderwaterSegment);
SAMPLER(sampler_WaterUnderwaterMedium);
float _WaterUnderwaterActive;
float _WaterBodyId;
float _WaterRippleCount;
float4 _WaterRipples[8];
float4 _WaterRippleTiming[8];
float4 _WaterCaptureClock;
#endif

float WaterTime(float time)
{
    #if !defined(SHADERGRAPH_PREVIEW)
    return _WaterCaptureClock.x > 0.5 ? _WaterCaptureClock.y : time;
    #else
    return time;
    #endif
}

float WaterRippleHeight(float2 position, float time)
{
    float height = 0;
    #if !defined(SHADERGRAPH_PREVIEW)
    time = WaterTime(time);
    for (int i = 0; i < (int)_WaterRippleCount; i++)
    {
        float4 ripple = _WaterRipples[i];
        float age = (time - _WaterRippleTiming[i].x) / _WaterRippleTiming[i].y;
        if (age < 0 || age >= 1) continue;
        float phase = distance(position, ripple.xy) / ripple.w - age;
        float envelope = saturate(1 - abs(phase) * 4) * (1 - age);
        height += ripple.z * envelope * sin(phase * 24);
    }
    #endif
    return height;
}

float3 WaterAttenuate(float3 color, float3 scattering, float density, float distanceInWater)
{
    float3 transmittance = exp(-max(0, distanceInWater) * density * float3(1.35, 0.85, 0.65));
    return color * transmittance + scattering * (1 - transmittance);
}

// Run at fragment stage with an absolute world position and normalized screen UV.
// Apply to straight-alpha RGB before premultiplication.
void WaterTransparentFog_float(float3 PositionWS, float2 ScreenUV, float3 ColorIn, out float3 Color)
{
    Color = ColorIn;
    #if !defined(SHADERGRAPH_PREVIEW)
    if (_WaterUnderwaterActive < 0.5) return;
    float4 segment = SAMPLE_TEXTURE2D_X(_WaterUnderwaterSegment, sampler_WaterUnderwaterSegment, ScreenUV);
    if (segment.y < 0.5) return;
    float4 medium = SAMPLE_TEXTURE2D_X(_WaterUnderwaterMedium, sampler_WaterUnderwaterMedium, ScreenUV);
    float3 ray = PositionWS - GetCameraPositionWS();
    float eyeDepth = max(0.0001, -TransformWorldToView(PositionWS).z);
    float distanceInWater = min(eyeDepth, segment.x) * length(ray) / eyeDepth;
    Color = WaterAttenuate(ColorIn, medium.rgb, medium.a, min(distanceInWater, segment.z));
    #endif
}

void WaterClipCoveredSurface(float3 positionWS)
{
    #if !defined(SHADERGRAPH_PREVIEW)
    if (_WaterUnderwaterActive < 0.5 || _WaterBodyId < 0.5) return;
    float4 screen = ComputeScreenPos(TransformWorldToHClip(positionWS));
    float4 segment = SAMPLE_TEXTURE2D_X(_WaterUnderwaterSegment, sampler_WaterUnderwaterSegment, screen.xy / screen.w);
    float eye = -TransformWorldToView(positionWS).z;
    if (abs(segment.y - _WaterBodyId) < 0.25 && segment.w > 0.5 &&
        eye >= segment.x - max(0.015, eye * 0.001))
        clip(-1);
    #endif
}
#endif
