// 탄환 스킬 공용 머즐 플래시 셰이더 (URP Unlit, 가산 합성, 텍스처 없이 절차적으로 그림)
// _Mode 0: 불꽃 꽃잎 (UV.x = 폭, UV.y = 0 총구 ~ 1 끝)
// _Mode 1: 정면 별 모양 섬광 (UV 중심 0.5)
// _Mode 2: 카메라를 향한 글로우 (UV 중심 0.5)
// _Mode 3: 불티 (UV.x = 폭, UV.y = 0 꼬리 ~ 1 머리)
// _Mode 4: 충격파 고리 (UV 중심 0.5, 크기는 스크립트가 키움)
Shader "TheWheeler/Effects/MuzzleFlash"
{
    Properties
    {
        [HDR] _CoreColor("Core Color", Color) = (1.6, 1.55, 1.45, 1)
        [HDR] _TintColor("Tint Color", Color) = (1.7, 0.9, 0.35, 1)
        _Mode("Mode", Float) = 0
        _Alpha("Alpha", Range(0, 1)) = 1
        _Seed("Seed", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+30"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "MuzzleFlash"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _TintColor;
                float _Mode;
                float _Alpha;
                float _Seed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            float Noise1D(float x)
            {
                float i = floor(x);
                float f = frac(x);
                float u = f * f * (3.0 - 2.0 * f);
                return lerp(Hash11(i), Hash11(i + 1.0), u);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half3 FragPetal(float2 uv)
            {
                float across = abs(uv.x * 2.0 - 1.0);
                float along = uv.y;

                // 가장자리가 들쭉날쭉한 불꽃
                float jag = Noise1D(along * 9.0 + _Seed * 7.0) * 0.35;
                float body = 1.0 - smoothstep(0.25 - jag * 0.3, 1.0 - jag, across);
                float tip = 1.0 - smoothstep(0.45, 1.0, along);
                float baseFade = smoothstep(0.0, 0.04, along);

                float hot = 1.0 - smoothstep(0.05, 0.55, along + across * 0.4);
                half3 color = lerp(_TintColor.rgb, _CoreColor.rgb, hot);
                return color * body * tip * baseFade;
            }

            half3 FragStar(float2 uv)
            {
                float r = length(uv * 2.0 - 1.0);
                float intensity = pow(saturate(1.0 - r), 1.4);
                half3 color = lerp(_TintColor.rgb, _CoreColor.rgb, saturate(1.0 - r * 1.6));
                return color * intensity;
            }

            half3 FragGlow(float2 uv)
            {
                float r = length(uv * 2.0 - 1.0);
                float glow = pow(saturate(1.0 - r), 3.0);
                float core = 1.0 - smoothstep(0.04, 0.18, r);
                return _TintColor.rgb * glow * 0.6 + _CoreColor.rgb * core * 0.8;
            }

            half3 FragSpark(float2 uv)
            {
                float across = abs(uv.x * 2.0 - 1.0);
                float body = 1.0 - smoothstep(0.2, 1.0, across);
                float head = pow(saturate(uv.y), 1.5);
                return lerp(_TintColor.rgb, _CoreColor.rgb, head * 0.6) * body * head;
            }

            half3 FragRing(float2 uv)
            {
                float r = length(uv * 2.0 - 1.0);
                // 바깥 가장자리가 밝고 안쪽으로 부드럽게 번지는 얇은 고리
                float outer = 1.0 - smoothstep(0.93, 1.0, r);
                float inner = smoothstep(0.8, 0.95, r);
                float ring = outer * inner;
                // 원 둘레를 따라 끊김 없이 이어지는 노이즈 (각도 경계에서 이음새가 생기지 않도록 구간 수로 감싼다)
                const float segments = 12.0;
                float t = (atan2(uv.y - 0.5, uv.x - 0.5) / 6.2831853 + 0.5) * segments;
                float cell = floor(t);
                float f = frac(t);
                float a = Hash11(fmod(cell, segments) + _Seed * 13.0);
                float b = Hash11(fmod(cell + 1.0, segments) + _Seed * 13.0);
                float jag = 0.75 + lerp(a, b, f * f * (3.0 - 2.0 * f)) * 0.5;
                return lerp(_TintColor.rgb, _CoreColor.rgb, inner * 0.3) * ring * jag * 0.6;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half3 color;
                if (_Mode < 0.5)
                {
                    color = FragPetal(input.uv);
                }
                else if (_Mode < 1.5)
                {
                    color = FragStar(input.uv);
                }
                else if (_Mode < 2.5)
                {
                    color = FragGlow(input.uv);
                }
                else if (_Mode < 3.5)
                {
                    color = FragSpark(input.uv);
                }
                else
                {
                    color = FragRing(input.uv);
                }

                return half4(color * _Alpha, 0.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
