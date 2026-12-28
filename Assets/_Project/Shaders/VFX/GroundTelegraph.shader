Shader "EncoreOfShadows/GroundTelegraph"
{
    // 바닥에 눕힌 네모 판에 공격 범위를 그립니다. 테두리는 실제 판정 크기이고, 안쪽은 타격까지 남은 시간만큼 차오릅니다.
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.42, 1.45, 0.07, 1)
        _RingWidth ("Ring Width", Range(0.005, 0.2)) = 0.028
        _InnerOpacity ("Inner Opacity", Range(0, 1)) = 0.05
        _FillOpacity ("Fill Opacity", Range(0, 1)) = 0.2
        [HideInInspector] _Fill ("Fill", Range(0, 1)) = 0
        [HideInInspector] _Burst ("Burst", Range(0, 1)) = 0
        [HideInInspector] _Strength ("Strength", Range(0, 1)) = 1
        [HideInInspector] _Reach ("Quad Size / Strike Size", Float) = 1.15
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-20" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _RingWidth;
                half _InnerOpacity;
                half _FillOpacity;
                float _Fill;
                float _Burst;
                half _Strength;
                float _Reach;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = (input.uv * 2 - 1) * _Reach;
                return output;
            }

            half Ring(float radius, float center, float width, float pixel)
            {
                return smoothstep(width + pixel, width, abs(radius - center));
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                // 1이 판정의 가장자리입니다.
                float radius = length(input.uv);
                float pixel = fwidth(radius);
                float angle = atan2(input.uv.y, input.uv.x) / TWO_PI;

                half inside = smoothstep(1 + pixel, 1, radius);
                half filled = smoothstep(_Fill + pixel, _Fill, radius) * inside;
                half ticks = smoothstep(0.30, 0.22, abs(frac(angle * 24) - 0.5)) * step(0.86, radius) * inside;
                half windup = max(Ring(radius, 1 - _RingWidth, _RingWidth, pixel), ticks * 0.55);
                windup = max(windup, Ring(radius, _Fill, _RingWidth * 0.5, pixel) * inside * 0.8);
                windup = max(windup, lerp(_InnerOpacity * inside, _FillOpacity * (0.45 + 0.55 * radius), filled));

                // 타격 순간에는 가운데가 번쩍이고 고리가 바깥으로 퍼집니다.
                float front = lerp(0.55, _Reach * 0.94, 1 - pow(1 - _Burst, 3));
                half shock = Ring(radius, front, 0.05 * (1 - _Burst) + 0.012, 0.06) + 0.24 * smoothstep(front - 0.7, front, radius) * step(radius, front);
                half flash = exp(-radius * radius * 3) * pow(1 - _Burst, 3) * 2.4;

                half isBurst = step(0.0001, _Burst);
                half energy = lerp(windup, shock + flash, isBurst) * _Strength;
                return half4(_Color.rgb * energy, saturate(energy * 0.55));
            }
            ENDHLSL
        }
    }
}
