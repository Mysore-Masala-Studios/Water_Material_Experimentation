Shader "Hidden/Water/UnderwaterBoundary"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Texture.hlsl"
        #include "../Includes/WaterSystem.hlsl"

        TEXTURE2D(_Water_Map);
        SAMPLER(sampler_Water_Map);
        float _WaterBoundaryKind;
        float _Swell_Height, _Swell_Length, _Swell_Speed;
        float _Wave_1_Scale, _Wave_1_Height, _Wave_1_Speed;
        float _Wave_2_Scale, _Wave_2_Height, _Wave_2_Speed;
        float4 _Wave_1_Direction, _Wave_2_Direction;

        struct Attributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 normalWS : TEXCOORD0;
            float eyeDepth : TEXCOORD1;
        };

        Varyings BoundaryVertex(Attributes input)
        {
            float3 position = input.positionOS;
            float3 normal = input.normalOS;
            if (_WaterBoundaryKind > 1.5)
                WaterVolumeSwell_float(input.positionOS, input.normalOS, 0, _Time.y,
                    _Swell_Height, _Swell_Length, _Swell_Speed, position, normal);
            else
            {
                float2 uv1 = input.uv * _Wave_1_Scale + _Time.y * _Wave_1_Speed * _Wave_1_Direction.xy;
                float2 uv2 = input.uv * _Wave_2_Scale + _Time.y * _Wave_2_Speed * _Wave_2_Direction.xy;
                float wave1 = SAMPLE_TEXTURE2D_LOD(_Water_Map, sampler_Water_Map, uv1, 0).r;
                float wave2 = SAMPLE_TEXTURE2D_LOD(_Water_Map, sampler_Water_Map, uv2, 0).r;
                float3 legacy = input.positionOS + float3(0, wave1 * wave2 * _Wave_1_Height * _Wave_2_Height, 0);
                WaterPlaneSwell_float(legacy, _Time.y, _Swell_Height, _Swell_Length, _Swell_Speed, position, normal);
            }
            float3 world = TransformObjectToWorld(position);
            Varyings output;
            output.positionCS = TransformWorldToHClip(world);
            output.normalWS = TransformObjectToWorldNormal(normal);
            output.eyeDepth = -TransformWorldToView(world).z;
            return output;
        }

        float4 BoundaryFragment(Varyings input) : SV_Target
        {
            return float4(normalize(input.normalWS), input.eyeDepth);
        }
        ENDHLSL

        Pass
        {
            Name "Entry"
            Cull Back
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex BoundaryVertex
            #pragma fragment BoundaryFragment
            ENDHLSL
        }

        Pass
        {
            Name "Exit"
            Cull Front
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex BoundaryVertex
            #pragma fragment BoundaryFragment
            ENDHLSL
        }
    }
}
