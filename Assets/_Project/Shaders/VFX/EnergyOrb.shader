Shader "EncoreOfShadows/EnergyOrb"
{
    // 적이 던지는 기운 덩어리입니다. 안쪽은 어둡고 가장자리와 소용돌이 줄기만 빛나 둥근 부피가 보입니다.
    Properties
    {
        [HDR] _EmissionColor ("Energy Color", Color) = (0.42, 1.9, 0.04, 1)
        _RimPower ("Rim Power", Range(0.5, 6)) = 1.7
        _SwirlSpeed ("Swirl Speed", Range(0, 20)) = 9
        _SwirlDensity ("Swirl Density", Range(1, 20)) = 7
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+10" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _EmissionColor;
                half _RimPower;
                float _SwirlSpeed;
                float _SwirlDensity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float3 positionOS : TEXCOORD2; };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionOS = input.positionOS.xyz;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half facing = saturate(dot(normalize(input.normalWS), GetWorldSpaceNormalizeViewDir(input.positionWS)));
                float3 p = input.positionOS * _SwirlDensity;
                float swirl = sin(p.z * 2.2 + sin(p.x * 1.7 + _Time.y * _SwirlSpeed) * 1.4 + sin(p.y * 2.1 - _Time.y * _SwirlSpeed * 0.7) * 1.4);
                half streak = smoothstep(0.55, 1.0, swirl);
                half energy = 0.05 + pow(1 - facing, _RimPower) * 1.5 + streak * 0.85;
                return half4(_EmissionColor.rgb * energy, 1);
            }
            ENDHLSL
        }
    }
}
