Shader "EncoreOfShadows/ShadowEchoGhost"
{
    Properties
    {
        [Header(Color)]
        _BodyColor ("Body Tint Newest (A = Opacity)", Color) = (0.08, 0.26, 0.75, 0.38)
        _BodyColorOld ("Body Tint Oldest (A = Opacity)", Color) = (0.34, 0.12, 0.72, 0.38)
        [HDR] _RimColor ("Rim (Newest Echo)", Color) = (0.25, 1.35, 3.2, 1)
        [HDR] _RimColorOld ("Rim (Oldest Echo)", Color) = (1.9, 0.45, 3.4, 1)
        _HueShift ("Hue Shift Newest to Oldest", Range(0, 1)) = 0

        [Header(Fresnel)]
        _FresnelPower ("Fresnel Power", Range(0.5, 8)) = 2.4
        _FresnelBoost ("Fresnel Boost", Range(0, 4)) = 1.2

        [Header(Scanline)]
        _ScanlineDensity ("Lines Per Meter", Range(1, 120)) = 26
        _ScanlineSpeed ("Scroll Speed", Range(-10, 10)) = 1.4
        _ScanlineStrength ("Strength", Range(0, 1)) = 0.5

        [Header(Noise)]
        _NoiseScale ("Scale", Range(0.5, 30)) = 6
        _NoiseSpeed ("Speed", Range(0, 10)) = 1.8
        _NoiseStrength ("Strength", Range(0, 1)) = 0.35

        [Header(Glitch)]
        _GlitchAmplitude ("Amplitude (m)", Range(0, 0.2)) = 0.03
        _GlitchRate ("Steps Per Second", Range(1, 60)) = 14

        [Header(Lifetime)]
        _Life ("Remaining Life (10s = 1, 0s = 0)", Range(0, 1)) = 1
        _FadeExponent ("Fade Curve", Range(0.25, 4)) = 0.75
        _DissolveStart ("Dissolve Below Life", Range(0, 1)) = 0.18
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        // BodyAccent가 본체 자리에 8을 적어 둡니다. 그 위에는 그리지 않아 본체가 늘 앞에 보입니다.
        Stencil { Ref 8 ReadMask 8 Comp NotEqual }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BodyColor;
            half4 _BodyColorOld;
            half4 _RimColor;
            half4 _RimColorOld;
            half _HueShift;
            half _FresnelPower;
            half _FresnelBoost;
            float _ScanlineDensity;
            float _ScanlineSpeed;
            half _ScanlineStrength;
            float _NoiseScale;
            float _NoiseSpeed;
            half _NoiseStrength;
            float _GlitchAmplitude;
            float _GlitchRate;
            half _Life;
            half _FadeExponent;
            half _DissolveStart;
        CBUFFER_END

        // BodyPresence가 매 프레임 넣는 본체 위치(xyz)와 비켜 주는 거리(w)입니다. w가 0이면 쓰지 않습니다.
        float4 _EncoreBodyPresence;

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            half fogFactor : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        float Hash31(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return frac((p.x + p.y) * p.z);
        }

        // 텍스처 없이 쓰는 3D 값 노이즈
        float ValueNoise(float3 p)
        {
            float3 cell = floor(p);
            float3 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);

            float x00 = lerp(Hash31(cell), Hash31(cell + float3(1, 0, 0)), f.x);
            float x10 = lerp(Hash31(cell + float3(0, 1, 0)), Hash31(cell + float3(1, 1, 0)), f.x);
            float x01 = lerp(Hash31(cell + float3(0, 0, 1)), Hash31(cell + float3(1, 0, 1)), f.x);
            float x11 = lerp(Hash31(cell + float3(0, 1, 1)), Hash31(cell + float3(1, 1, 1)), f.x);
            return lerp(lerp(x00, x10, f.y), lerp(x01, x11, f.y), f.z);
        }

        // 가로띠 단위로 가끔 옆으로 밀리는 전파 간섭. 수명이 줄수록 심해집니다.
        float3 ApplyGlitch(float3 positionWS)
        {
            float band = floor(positionWS.y * 9.0);
            float step = floor(_Time.y * _GlitchRate);
            float trigger = Hash31(float3(band, step, 7.0));
            float amount = (Hash31(float3(band, step, 23.0)) * 2.0 - 1.0) * smoothstep(0.86, 1.0, trigger);
            float3 rightWS = UNITY_MATRIX_V[0].xyz;
            return positionWS + rightWS * (amount * _GlitchAmplitude * lerp(3.0, 1.0, _Life));
        }

        // 끝나기 직전에는 노이즈 모양으로 부스러집니다.
        void ApplyDissolve(float noise)
        {
            float threshold = 1.0 - saturate(_Life / max(_DissolveStart, 0.001));
            clip(noise - threshold * 1.02 + 0.001);
        }

        float SampleBodyNoise(float3 positionWS)
        {
            return ValueNoise(positionWS * _NoiseScale + float3(0.0, -_Time.y * _NoiseSpeed, _Time.y * _NoiseSpeed * 0.37));
        }

        Varyings GhostVertex(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

            output.positionWS = ApplyGlitch(TransformObjectToWorld(input.positionOS.xyz));
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.fogFactor = ComputeFogFactor(output.positionCS.z);
            return output;
        }
        ENDHLSL

        // 1) 깊이만 먼저 써서 팔이나 검이 몸통 뒤로 비쳐 겹쳐 보이지 않게 합니다.
        //    렌더러 하나 안에서만 통하므로, 분신 모델은 스킨드 메시 하나로 합쳐 두어야 합니다.
        Pass
        {
            Name "GhostDepth"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            ZWrite On
            ZTest LEqual
            Cull Back
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GhostVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing

            half4 DepthFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ApplyDissolve(SampleBodyNoise(input.positionWS));
                return 0;
            }
            ENDHLSL
        }

        // 2) 프레넬 외곽선, 스캔라인, 노이즈를 미리 곱한 알파로 합성합니다.
        Pass
        {
            Name "GhostForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GhostVertex
            #pragma fragment GhostFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            half4 GhostFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float noise = SampleBodyNoise(input.positionWS);
                ApplyDissolve(noise);

                half3 normalWS = normalize(input.normalWS);
                half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half fresnel = pow(1.0h - saturate(dot(normalWS, viewWS)), _FresnelPower) * _FresnelBoost;

                // 멀어서 줄무늬가 한 픽셀보다 가늘어지면 평균값으로 바꿔 자글거림을 막습니다.
                float lineCoord = input.positionWS.y * _ScanlineDensity - _Time.y * _ScanlineSpeed;
                float wave = 0.5 + 0.5 * sin(lineCoord * TWO_PI);
                half scanline = lerp(wave, 0.5, saturate(fwidth(lineCoord) * 1.5));
                half scanlineMask = lerp(1.0h, scanline, _ScanlineStrength);
                half noiseMask = lerp(1.0h, (half)noise * 1.6h, _NoiseStrength);

                half lifeFade = pow(saturate(_Life), _FadeExponent);
                half3 rimColor = lerp(_RimColor.rgb, _RimColorOld.rgb, _HueShift);
                half4 bodyColor = lerp(_BodyColor, _BodyColorOld, _HueShift);

                half bodyAlpha = bodyColor.a * scanlineMask * noiseMask;
                half alpha = saturate(bodyAlpha + fresnel * 0.55h) * lifeFade;
                half3 emission = rimColor * (fresnel * noiseMask + 0.10h * scanline) * lifeFade;
                half3 color = bodyColor.rgb * bodyAlpha * lifeFade + emission;

                // 본체와 겹친 분신은 옅어져서 조작하는 인물을 가리지 않습니다.
                float bodyDistance = distance(input.positionWS.xz, _EncoreBodyPresence.xz) / max(_EncoreBodyPresence.w, 0.001);
                half presence = lerp(0.3h, 1.0h, (half)smoothstep(0.2, 1.0, bodyDistance));
                alpha *= presence;
                color *= presence;

                color = MixFogColor(color, unity_FogColor.rgb * alpha, input.fogFactor);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
