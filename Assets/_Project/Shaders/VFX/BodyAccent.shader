Shader "EncoreOfShadows/BodyAccent"
{
    // 인물 모델 위에 한 번 더 그려 윤곽을 밝히고, 그 자리를 스텐실에 표시합니다.
    // 본체는 8을 적어 분신과 잔상이 위에 덮이지 않게 하고, 적은 0을 적어 표시를 지웁니다.
    Properties
    {
        [HDR] _RimColor ("Rim Color", Color) = (1, 0.5, 0.18, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.6
        _Lift ("Base Lift", Range(0, 0.3)) = 0.03
        [IntRange] _StencilValue ("Stencil Value (8 = Keep Echoes Off)", Range(0, 8)) = 8
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1
            Stencil { Ref [_StencilValue] WriteMask 8 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColor;
                half _RimPower;
                half _Lift;
                float _StencilValue;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half3 normalWS = normalize(input.normalWS);
                half facing = saturate(dot(normalWS, GetWorldSpaceNormalizeViewDir(input.positionWS)));

                // 위를 향한 면이 더 밝아야 머리 위에서 비추는 무대 조명처럼 보입니다.
                half fromAbove = 0.45 + 0.55 * saturate(normalWS.y * 0.6 + 0.4);
                return half4(_RimColor.rgb * (pow(1 - facing, _RimPower) * fromAbove + _Lift), 0);
            }
            ENDHLSL
        }
    }
}
