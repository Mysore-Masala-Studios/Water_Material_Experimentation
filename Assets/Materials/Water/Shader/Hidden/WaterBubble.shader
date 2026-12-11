Shader "Water System/Underwater Bubble"
{
    Properties
    {
        _Tint("Bubble Colour", Color) = (0.55, 0.84, 0.9, 0.85)
        _Highlight("Highlight", Range(0, 2)) = 0.9
        _Distortion("Refraction", Range(0, 1)) = 0.65
    }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "../Includes/WaterUnderwaterSampling.hlsl"

            TEXTURE2D_X(_WaterUnderwaterSceneColor);

            CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            float _Highlight;
            float _Distortion;
            CBUFFER_END
            float4 _BubbleShape;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                float time = WaterTime(_Time.y);
                float bend = .5 * sin(_BubbleShape.x + time * 4);
                float twist = .38 * cos(_BubbleShape.x * 1.6 + time * 3.1);
                float originalX = positionOS.x;
                float y = positionOS.y;
                positionOS.x += bend * (y * y - .08);
                positionOS.z += twist * originalX * y;
                normalOS.x -= twist * y * normalOS.z;
                normalOS.y -= 2 * bend * y * normalOS.x + twist * originalX * normalOS.z;
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            float4 Frag(Varyings input) : SV_TARGET
            {
                float3 normal = normalize(input.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float facing = saturate(dot(normal, view));
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float3 normalVS = TransformWorldToViewDir(normal);
                float eye = max(.01, -TransformWorldToView(input.positionWS).z);
                float diameter = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                float2 offset = normalVS.xy * (_Distortion * diameter * .6 * facing / eye);
                offset.x *= _ScaledScreenParams.y / _ScaledScreenParams.x;
                float2 refractedUV = uv + offset;
                float screenSafe = all(refractedUV > 0) && all(refractedUV < 1);
                float backgroundEye = LinearEyeDepth(SampleSceneDepth(saturate(refractedUV)), _ZBufferParams);
                refractedUV = lerp(uv, saturate(refractedUV), screenSafe * smoothstep(eye, eye + diameter, backgroundEye));

                float3 through = _WaterUnderwaterActive > .5
                    ? SAMPLE_TEXTURE2D_X(_WaterUnderwaterSceneColor, sampler_LinearClamp, refractedUV).rgb
                    : SampleSceneColor(refractedUV);
                Light sun = GetMainLight();
                float skySide = smoothstep(-.1, .72, normal.y);
                float reflectionWeight = .06 + (.14 + .42 * skySide) * smoothstep(.39, .9, 1 - facing);
                float3 reflection = GlossyEnvironmentReflection(reflect(-view, normal), .12, 1);
                reflection = max(reflection, _Tint.rgb * (.09 + .33 * skySide));
                float3 key = normalize(view + sun.direction);
                float highlight = pow(saturate(dot(normal, key)), lerp(60, 110, _BubbleShape.y));
                float glint = pow(skySide, 3) * pow(saturate(dot(normal, normalize(key + float3(.3, .22, 0)))), 26);
                float3 reflected;
                WaterTransparentFog_float(input.positionWS, uv, reflection + sun.color * highlight * _Highlight, reflected);
                through *= lerp(.78, 1.07, smoothstep(-.8, .7, normal.y));
                float3 color = lerp(through, reflected, reflectionWeight) + reflected * (highlight * .27 + glint * .36);
                float softEdge = smoothstep(.035, .34, facing);
                float alpha = saturate((softEdge * (.32 + .28 * skySide) + highlight * .54 + glint * .2) * _Tint.a);
                return float4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
