Shader "EncoreOfShadows/AbyssVortex"
{
    // 떠 있는 무대 아래에서 천천히 감기는 시간의 소용돌이입니다. 큰 판 하나에 그립니다.
    Properties
    {
        [HDR] _DeepColor ("Deep", Color) = (0.006, 0.008, 0.022, 1)
        [HDR] _MistColor ("Mist", Color) = (0.03, 0.055, 0.16, 1)
        [HDR] _GlowColor ("Glow", Color) = (0.14, 0.06, 0.34, 1)
        _Scale ("Noise Scale", Range(0.01, 1)) = 0.085
        _Twist ("Twist", Range(0, 1)) = 0.11
        _Speed ("Speed", Range(-1, 1)) = 0.05
        _Radius ("Fade Radius", Range(5, 200)) = 62
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+400" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _MistColor;
                half4 _GlowColor;
                float _Scale;
                float _Twist;
                float _Speed;
                float _Radius;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 planePosition : TEXCOORD0;
            };

            Varyings Vertex(float4 positionOS : POSITION)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.planePosition = positionWS.xz - GetObjectToWorldMatrix()._m03_m23;
                return output;
            }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float ValueNoise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(
                    lerp(Hash(cell), Hash(cell + float2(1, 0)), f.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + float2(1, 1)), f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float value = 0;
                float weight = 0.5;
                for (int i = 0; i < 4; i++)
                {
                    value += ValueNoise(p) * weight;
                    p = p * 2.03 + 17.1;
                    weight *= 0.5;
                }

                return value;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float distanceFromCenter = length(input.planePosition);
                float angle = distanceFromCenter * _Twist - _Time.y * _Speed;
                float2 spun = float2(
                    input.planePosition.x * cos(angle) - input.planePosition.y * sin(angle),
                    input.planePosition.x * sin(angle) + input.planePosition.y * cos(angle)) * _Scale;
                float warp = Fbm(spun * 1.7 + 4.2);
                float mist = Fbm(spun + warp * 1.6);
                half band = smoothstep(0.38, 0.78, mist);
                half3 color = lerp(_DeepColor.rgb, _MistColor.rgb, band);
                color += _GlowColor.rgb * pow(saturate(warp * 1.25), 5) * band;
                color = lerp(color, _DeepColor.rgb, smoothstep(_Radius * 0.35, _Radius, distanceFromCenter));
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
