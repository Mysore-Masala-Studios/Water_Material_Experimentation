Shader "Hidden/Water/UnderwaterComposite"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Underwater"
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Fragment
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Texture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "../Includes/WaterSystem.hlsl"

            TEXTURE2D_X(_WaterEntry);
            TEXTURE2D_X(_WaterExit);
            TEXTURE2D(_Caustics_Atlas);
            SAMPLER(sampler_Caustics_Atlas);
            TEXTURE2D(_Water_Normal);
            SAMPLER(sampler_Water_Normal);
            TEXTURE2D(_Water_Map);
            SAMPLER(sampler_Water_Map);
            float4x4 _WaterWorldToLocal;
            float4 _WaterMin, _WaterMax;
            float4 _WaterScattering; // rgb and density
            float4 _WaterOptics;     // visibility limit, sunlight, shafts, index of refraction
            float4 _WaterCaustic;    // strength, scale, speed, fade depth
            float4 _WaterSettings;   // kind, estimated camera depth, swell height, style
            float4 _WaterWave;       // swell length, swell speed, refraction strength, debug mode
            float4 _WaterSurfaceDetail, _WaterFoam, _WaterFoamColor, _WaterFoamShape, _Surface_Foam_Direction;
            float4 _WaterCrest;
            float _WaterDetailScale, _Wave_1_Height, _Wave_2_Height;
            float4 _Wave_1_Direction, _Wave_2_Direction;
            float _Wave_1_Scale, _Wave_2_Scale, _Wave_1_Speed, _Wave_2_Speed;

            struct Output
            {
                float4 color : SV_Target0;
                float4 segment : SV_Target1;
                float4 medium : SV_Target2;
            };

            float DeviceDepth(float raw)
            {
                #if UNITY_REVERSED_Z
                return raw;
                #else
                return lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
            }

            float SunShadow(float3 world, float2 uv)
            {
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                return MainLightRealtimeShadow(float4(uv, 0, 1));
                #else
                return MainLightRealtimeShadow(TransformWorldToShadowCoord(world));
                #endif
            }

            float3 GetUndersideNormal(float3 normal, float3 positionOS, float3 positionWS, float time, out float foam)
            {
                float3 up = normalize(mul(float3(0, 1, 0), (float3x3)_WaterWorldToLocal));
                float upward = saturate(dot(normal, up));
                float2 position = positionOS.xz;
                if (_WaterSettings.x < .5)
                    position = (position - _WaterMin.xz) / max(_WaterMax.xz - _WaterMin.xz, .001);
                else if (_WaterSettings.x < 1.5) position *= _WaterSurfaceDetail.z;
                else
                {
                    float3 normalOS = normalize(mul((float3x3)_WaterWorldToLocal, normal));
                    if (abs(normalOS.y) < .5)
                        position = abs(normalOS.x) > abs(normalOS.z) ? positionOS.zy : positionOS.xy;
                    position *= max(.01, _WaterSurfaceDetail.y);
                }

                float2 p1 = position * _Wave_1_Scale + time * _Wave_1_Speed * _Wave_1_Direction.xy;
                float2 p2 = position * _Wave_2_Scale + time * _Wave_2_Speed * _Wave_2_Direction.xy;
                float3 one = UnpackNormal(SAMPLE_TEXTURE2D(_Water_Normal, sampler_Water_Normal, p1));
                float3 two = UnpackNormal(SAMPLE_TEXTURE2D(_Water_Normal, sampler_Water_Normal, p2));
                float3 axis = abs(normal.y) < .95 ? float3(0, 1, 0) : float3(0, 0, 1);
                float3 tangent = normalize(cross(axis, normal));
                float3 bitangent = cross(normal, tangent);
                float upFacing = smoothstep(.05, .6, upward);
                WaterSurfaceFoam_float(positionWS, time, _WaterFoam.z, _WaterFoam.w, _Surface_Foam_Direction.xy,
                    _WaterFoam.x, _WaterFoamShape.x, _WaterFoam.y, _WaterFoamShape.y, _WaterSettings.w, 1,
                    upFacing, foam);
                if (_WaterCrest.w > 0 && upFacing > 0 && _WaterSettings.x < 1.5)
                {
                    float height = SAMPLE_TEXTURE2D(_Water_Map, sampler_Water_Map, p1).r * _Wave_1_Height *
                        SAMPLE_TEXTURE2D(_Water_Map, sampler_Water_Map, p2).r * _Wave_2_Height;
                    float crest = smoothstep(_WaterCrest.x, max(_WaterCrest.y, _WaterCrest.x + .00001), height);
                    float crestFoam;
                    WaterCrestDetail_float(crest, position, time, _WaterDetailScale, _WaterCrest.z,
                        _WaterSettings.w, 1, upFacing, _WaterCrest.w, crestFoam);
                    foam = max(foam, crestFoam);
                }
                float3 layered = normalize(float3(one.xy + two.xy, max(.15, one.z * two.z)));
                float3 detailNormal;
                float unusedSmoothness;
                WaterSurfaceDetail_float(layered, position, time, foam, _WaterSettings.w, _WaterSurfaceDetail.x * 2,
                    .8, _WaterSurfaceDetail.w, _WaterFoamShape.w, detailNormal, unusedSmoothness);
                return normalize(normal * detailNormal.z + tangent * detailNormal.x + bitangent * detailNormal.y);
            }

            float3 UnderwaterLighting(float3 scene, float3 receiver, float2 uv, float3 ray,
                float hasReceiver, float distanceInWater, float3 cameraPosition)
            {
                Light sun = GetMainLight();
                float3 p = mul(_WaterWorldToLocal, float4(receiver, 1)).xyz;
                float3 sunLocal = normalize(mul((float3x3)_WaterWorldToLocal, sun.direction));
                float sunDepth = max(0, _WaterMax.y - p.y) / max(sunLocal.y, .12);
                float shadow = SunShadow(receiver, uv);
                float lightFade = exp(-sunDepth * _WaterScattering.a * .5) * saturate(sunLocal.y * 4);
                scene *= 1 + sun.color * (_WaterOptics.y * lightFade * shadow * hasReceiver);
                UNITY_BRANCH if (_WaterCaustic.x > 0 && hasReceiver > .5)
                {
                    float3 normal = normalize(cross(ddy(receiver), ddx(receiver)) + float3(0, .00001, 0));
                    float2 projected = p.xz + sunLocal.xz * sunDepth;
                    float ripple = WaterRippleHeight(projected, _Time.y);
                    float2 slope = float2(WaterRippleHeight(projected + float2(.035, 0), _Time.y),
                        WaterRippleHeight(projected + float2(0, .035), _Time.y)) - ripple;
                    projected = (projected + slope * 6) * _WaterCaustic.y;
                    float frame = frac(WaterTime(_Time.y) * _WaterCaustic.z / 8) * 32;
                    UnityTexture2D atlas = UnityBuildTexture2DStructNoScaleNoTexelSize(_Caustics_Atlas);
                    float focus = lerp(WaterCausticFrame(atlas, projected, floor(frame)),
                        WaterCausticFrame(atlas, projected, fmod(floor(frame) + 1, 32)), frac(frame));
                    float strength = focus * _WaterCaustic.x * saturate(abs(dot(normal, sun.direction)) * .85 + .15) *
                        shadow * lightFade * exp(-sunDepth / max(.05, _WaterCaustic.w));
                    scene *= 1 + sun.color * strength * 4;
                }
                UNITY_BRANCH if (_WaterOptics.z > 0)
                {
                    float shafts = 0;
                    [unroll] for (int i = 0; i < 6; i++)
                    {
                        float t = ((float)i + .5) / 6;
                        float3 s = cameraPosition + ray * distanceInWater * t;
                        float3 q = mul(_WaterWorldToLocal, float4(s, 1)).xyz;
                        float2 origin = q.xz + sunLocal.xz * max(0, _WaterMax.y - q.y) / max(.12, sunLocal.y);
                        float pattern = smoothstep(.46, .74, WaterFbm(origin * .42 + WaterTime(_Time.y) * .12));
                        shafts += pattern * SunShadow(s, uv) * exp(-distanceInWater * t * _WaterScattering.a);
                    }
                    scene += sun.color * shafts * (_WaterOptics.z / 6) *
                        saturate(dot(ray, sun.direction) * .75 + .25) * saturate(distanceInWater * .5) * saturate(sunLocal.y);
                }
                return scene;
            }

            float DryNeighbour(float2 uv)
            {
                float front = SAMPLE_TEXTURE2D_X(_WaterEntry, sampler_PointClamp, uv).a;
                float back = SAMPLE_TEXTURE2D_X(_WaterExit, sampler_PointClamp, uv).a;
                return front > 0 && (back <= 0 || front < back) ? 1 : 0;
            }

            Output Fragment(Varyings input)
            {
                float2 uv = input.texcoord;
                float4 entry = SAMPLE_TEXTURE2D_X(_WaterEntry, sampler_PointClamp, uv);
                float4 exit = SAMPLE_TEXTURE2D_X(_WaterExit, sampler_PointClamp, uv);
                float3 cameraPosition = GetCameraPositionWS();
                float3 nearWS = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                float3 ray = normalize(nearWS - cameraPosition);
                float rayCos = max(.0001, -TransformWorldToViewDir(ray).z);
                float nearEye = _ProjectionParams.y;
                float3 localNear = mul(_WaterWorldToLocal, float4(nearWS, 1)).xyz;
                float3 localRay = mul((float3x3)_WaterWorldToLocal, ray);
                bool hasExit = exit.a > 0;
                bool hasEntry = entry.a > 0;
                bool inside = hasExit && (!hasEntry || exit.a < entry.a);
                float limit = _ProjectionParams.z;
                if (_WaterSettings.x < 1.5)
                {
                    float3 unusedPosition, unusedNormal;
                    WaterPlaneSwell_float(float3(localNear.x, _WaterMax.y, localNear.z), _Time.y,
                        _WaterSettings.z, _WaterWave.x, _WaterWave.y, unusedPosition, unusedNormal);
                    if (!hasExit && !hasEntry) inside = localNear.y < unusedPosition.y;
                    if (_WaterSettings.x < .5)
                    {
                        bool within = localNear.x >= _WaterMin.x && localNear.x <= _WaterMax.x &&
                            localNear.z >= _WaterMin.z && localNear.z <= _WaterMax.z && localNear.y >= _WaterMin.y;
                        inside = inside && within;
                        float x = abs(localRay.x) < .00001 ? 1e8 :
                            ((localRay.x > 0 ? _WaterMax.x : _WaterMin.x) - localNear.x) / localRay.x;
                        float z = abs(localRay.z) < .00001 ? 1e8 :
                            ((localRay.z > 0 ? _WaterMax.z : _WaterMin.z) - localNear.z) / localRay.z;
                        float y = localRay.y < -.00001 ? (_WaterMin.y - localNear.y) / localRay.y : 1e8;
                        limit = min(limit, nearEye + min(x, min(y, z)) * rayCos);
                    }
                }
                else if (!hasExit && !hasEntry) inside = _WaterSettings.y > 0;
                clip(inside ? 1 : -1);

                bool visibleWaterSurface = hasExit && exit.a <= limit;
                if (visibleWaterSurface) limit = exit.a;
                float rawDepth = SampleSceneDepth(uv);
                bool opaque = abs(rawDepth - (1 - UNITY_NEAR_CLIP_VALUE)) > .000001;
                #if !UNITY_REVERSED_Z
                opaque = rawDepth < .999999;
                #endif
                float3 receiver = ComputeWorldSpacePosition(uv, DeviceDepth(rawDepth), UNITY_MATRIX_I_VP);
                float sceneEye = opaque ? -TransformWorldToView(receiver).z : _ProjectionParams.z;
                float distanceInWater = min(min(sceneEye, limit) / rayCos, _WaterOptics.x);
                bool showsInterface = visibleWaterSurface && limit < sceneEye;
                float3 exterior = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                float3 scene = exterior;

                if (showsInterface)
                {
                    float3 normal = normalize(exit.rgb);
                    float3 surfaceWS = cameraPosition + ray * (limit / rayCos);
                    float3 surfaceLocal = mul(_WaterWorldToLocal, float4(surfaceWS, 1)).xyz;
                    float swellTime = WaterTime(_Time.y);
                    float foam;
                    normal = GetUndersideNormal(normal, surfaceLocal, surfaceWS, swellTime, foam);
                    float cosTheta = saturate(dot(ray, normal));
                    float eta = _WaterOptics.w;
                    float sin2 = eta * eta * (1 - cosTheta * cosTheta);
                    float f0 = (eta - 1) / (eta + 1);
                    float fresnel = f0 * f0 + (1 - f0 * f0) * pow(1 - cosTheta, 5);
                    float reflectance = lerp(fresnel, 1, smoothstep(.96, 1.02, sin2));
                    float2 offset = TransformWorldToViewDir(normal).xy * _WaterWave.z;
                    float2 refractedUV = uv + offset;
                    float validUV = all(refractedUV > 0) && all(refractedUV < 1);
                    float refractionDepth = LinearEyeDepth(SampleSceneDepth(saturate(refractedUV)), _ZBufferParams);
                    validUV *= step(limit, refractionDepth);
                    float3 refracted = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp,
                        lerp(uv, saturate(refractedUV), validUV)).rgb;
                    float3 reflected = GlossyEnvironmentReflection(reflect(ray, normal), .22, 1);
                    reflected = max(reflected, _WaterScattering.rgb * (.45 + .25 * saturate(normal.y)));
                    reflectance = lerp(reflectance, smoothstep(.36, .68, reflectance), _WaterSettings.w);
                    Light sun = GetMainLight();
                    float glint = pow(saturate(dot(reflect(ray, normal), sun.direction)), 24) * .18;
                    scene = lerp(refracted, reflected, reflectance) + sun.color * glint;
                    float foamLight = .5 + .25 * saturate(dot(normal, sun.direction));
                    scene = lerp(scene, _WaterFoamColor.rgb * (foamLight + .16 * sun.color),
                        saturate(foam * _WaterFoamShape.z * 2.3));
                }

                bool submergedReceiver = opaque && sceneEye <= limit;
                scene = UnderwaterLighting(scene, receiver, uv, ray, submergedReceiver, distanceInWater, cameraPosition);
                float density = _WaterScattering.a;
                float3 color = WaterAttenuate(scene, _WaterScattering.rgb, density, distanceInWater);
                if (_WaterSettings.w > .55)
                {
                    float opticalDepth = distanceInWater * density;
                    float band = smoothstep(.16, .24, opticalDepth) * .35 +
                        smoothstep(.51, .65, opticalDepth) * .55 + smoothstep(1.05, 1.2, opticalDepth) * .6;
                    color = lerp(color, WaterAttenuate(scene, _WaterScattering.rgb, 1, band), _WaterSettings.w * .7);
                }
                if (_WaterWave.w > .5 && _WaterWave.w < 1.5) color = float3(hasEntry, hasExit, showsInterface);
                if (_WaterWave.w > 1.5 && _WaterWave.w < 2.5) color = 1 - exp(-distanceInWater * .2);
                if (_WaterWave.w > 2.5) color = normalize(exit.rgb) * .5 + .5;
                if (_WaterWave.w < .5 && showsInterface && limit < nearEye * 4)
                {
                    float2 texel = rcp(_ScaledScreenParams.xy);
                    float dry = DryNeighbour(uv + float2(texel.x, 0)) + DryNeighbour(uv - float2(texel.x, 0)) +
                        DryNeighbour(uv + float2(0, texel.y)) + DryNeighbour(uv - float2(0, texel.y));
                    color = lerp(color, exterior, dry * .125);
                }
                Output output;
                output.color = float4(color, 1);
                output.segment = float4(limit, _WaterBodyId, _WaterOptics.x, showsInterface);
                output.medium = _WaterScattering;
                return output;
            }
            ENDHLSL
        }
    }
}
