Shader "Water System/Examples/Underwater Glass"
{
    Properties { _Tint("Tint", Color) = (0.32, 0.8, 0.84, 0.42) }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Materials/Water/Shader/Includes/WaterUnderwaterSampling.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            float4 Frag(Varyings input) : SV_TARGET
            {
                float3 color;
                WaterTransparentFog_float(input.positionWS, GetNormalizedScreenSpaceUV(input.positionCS), _Tint.rgb, color);
                float rim = 1 - saturate(dot(normalize(input.normalWS), GetWorldSpaceNormalizeViewDir(input.positionWS)));
                return float4(color, _Tint.a * lerp(.4, 1, rim));
            }
            ENDHLSL
        }
    }
}
