Shader "EncoreOfShadows/EnergyLine"
{
    // LineRenderer용 가산 셰이더입니다. 가운데가 밝은 광선(연결선, 마법진)과 바깥 날이 밝은 검기를 함께 그립니다.
    Properties
    {
        [HDR] _Intensity ("Intensity", Color) = (3, 3, 3, 1)
        _EdgeBias ("Core Position (0 Center, 1 Outer Edge)", Range(-1, 1)) = 0
        _CoreWidth ("Core Width", Range(0.01, 1)) = 0.16
        _CoreWhiteness ("Core Whiteness", Range(0, 1)) = 0.55
        _Glow ("Glow Around Core", Range(0, 1)) = 0.35
        _StreakStrength ("Streak Strength", Range(0, 1)) = 0
        _StreakDensity ("Streak Density", Range(1, 60)) = 18
        _FlowSpeed ("Flow Speed", Range(-10, 10)) = 2
        _DashCount ("Dashes Along Line (0 = Solid)", Range(0, 200)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+20" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Intensity;
                half _EdgeBias;
                half _CoreWidth;
                half _CoreWhiteness;
                half _Glow;
                half _StreakStrength;
                float _StreakDensity;
                float _FlowSpeed;
                float _DashCount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            float Hash(float n) { return frac(sin(n) * 43758.5453); }

            float LineNoise(float x)
            {
                float cell = floor(x);
                float f = frac(x);
                return lerp(Hash(cell), Hash(cell + 1), f * f * (3 - 2 * f));
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half across = input.uv.y * 2 - 1;
                half distanceToCore = abs(across - _EdgeBias) / (1 + abs(_EdgeBias));
                half border = saturate((1 - abs(across)) * 7);
                half core = exp(-pow(distanceToCore / _CoreWidth, 2));
                half glow = _Glow * pow(saturate(1 - distanceToCore), 2);

                // 검기 안쪽의 결입니다. 꼬리로 갈수록 성기게 끊어집니다.
                float streak = LineNoise(input.uv.y * _StreakDensity + 3.1)
                    * (0.55 + 0.45 * LineNoise(input.uv.x * 9 - _Time.y * _FlowSpeed + input.uv.y * 23));
                half cutoff = smoothstep(input.uv.x * 0.85 - 0.12, input.uv.x * 0.85 + 0.12, streak);
                half texture01 = lerp(1, cutoff, _StreakStrength);

                half energy = (core + glow * texture01) * border * lerp(1, saturate(texture01 + 0.25), _StreakStrength);

                // 마법진의 눈금입니다. 다섯 칸마다 하나씩 길게 남겨 시계 눈금처럼 보이게 합니다.
                if (_DashCount > 0)
                {
                    float dash = input.uv.x * _DashCount;
                    half isLong = step(fmod(floor(dash), 5), 0.5);
                    half reach = lerp(0.45, 1, isLong);
                    energy *= smoothstep(0.34, 0.24, abs(frac(dash) - 0.5)) * step(abs(across), reach);
                }

                half3 tint = lerp(input.color.rgb, half3(1, 1, 1), core * _CoreWhiteness);
                return half4(tint * _Intensity.rgb * energy * input.color.a, 1);
            }
            ENDHLSL
        }
    }
}
