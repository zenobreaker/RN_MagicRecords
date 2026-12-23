// 파괴광선 이펙트 전용 셰이더 (URP Unlit, 텍스처 없이 절차적으로 그림)
// 프리멀티플라이드 합성(Blend One OneMinusSrcAlpha): 알파 0이면 가산(빛), 알파 1이면 덮어 그림(어두운 요소)
// 원통 모드는 Beam.fbx 원통 메시용 (UV.x = 둘레, UV.y = 길이, 0 = 뾰족한 시작점)
// _Mode 0: 원통 코어 - 정면은 짙은 내부, 실루엣 쪽은 밝은 테두리 (프레넬)
// _Mode 1: 전기 아크 (LineRenderer, 가산)
// _Mode 2: 글로우 플레어 (Quad, 가산)
// _Mode 3: 총구 불꽃 링 (Quad, 빔 방향에 수직)
// _Mode 4: 빛줄기 스트릭 (LineRenderer, 가산, UV.x 0 = 꼬리, 1 = 머리)
// _Mode 5: 원통 소용돌이 - 비틀린 어두운 띠 (알파 합성)
// _Mode 6: 어두운 연기 (Quad, 알파 합성)
// _Mode 7: 원통 외곽 글로우 (가산)
Shader "TheWheeler/Effects/ToonElectricBeam"
{
    Properties
    {
        [HDR] _CoreColor("Rim / Highlight Color", Color) = (1.3, 0.85, 1.6, 1)
        [HDR] _MainColor("Inner Color", Color) = (0.6, 0.08, 1.1, 1)
        [HDR] _DarkColor("Glow Color", Color) = (0.35, 0.05, 0.7, 1)
        _ShadowColor("Shadow Color", Color) = (0.05, 0.0, 0.1, 1)

        _Mode("Mode", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0

        _InnerFacing("Inner Facing Threshold", Range(0, 1)) = 0.5
        _RimFacing("Rim Facing Threshold", Range(0, 1)) = 0.18
        _EdgeSoftness("Edge Softness", Range(0.001, 0.2)) = 0.04
        _InnerAlpha("Inner Opacity", Range(0, 1)) = 0.92
        _InnerHot("Inner Hot Boost", Range(0, 2)) = 0

        _ScrollSpeed("Scroll Speed", Float) = 1.2
        _LineLanes("Inner Line Lanes", Float) = 16
        _LineFrequency("Inner Line Frequency", Float) = 6
        _LineStrength("Inner Line Strength", Range(0, 1)) = 0.5
        _EndFade("Open End Fade", Range(0.001, 0.3)) = 0.04

        _SwirlBands("Swirl Bands", Float) = 3
        _SwirlTwist("Swirl Twist", Float) = 2.5
        _SwirlSpeed("Swirl Speed", Float) = 1.6
        _SwirlCoverage("Swirl Coverage", Range(0, 1)) = 0.55

        _Rotation("Flare Rotation", Float) = 0
        _RingInner("Ring Inner", Range(0, 1)) = 0.72
        _RingSpikes("Ring Spike Count", Float) = 14

        _ShadowAlpha("Shadow Opacity", Range(0, 1)) = 0.75
        _Alpha("Alpha", Range(0, 1)) = 1
        _Seed("Seed", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "HyperBeam"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _MainColor;
                half4 _DarkColor;
                half4 _ShadowColor;
                float _Mode;
                float _Cull;
                float _InnerFacing;
                float _RimFacing;
                float _EdgeSoftness;
                float _InnerAlpha;
                float _InnerHot;
                float _ScrollSpeed;
                float _LineLanes;
                float _LineFrequency;
                float _LineStrength;
                float _EndFade;
                float _SwirlBands;
                float _SwirlTwist;
                float _SwirlSpeed;
                float _SwirlCoverage;
                float _Rotation;
                float _RingInner;
                float _RingSpikes;
                float _ShadowAlpha;
                float _Alpha;
                float _Seed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            // 1D 값 노이즈 (-1 ~ 1)
            float Noise1D(float x)
            {
                float i = floor(x);
                float f = frac(x);
                float u = f * f * (3.0 - 2.0 * f);
                return lerp(Hash11(i), Hash11(i + 1.0), u) * 2.0 - 1.0;
            }

            // d < edge 이면 1, 경계는 _EdgeSoftness 만큼 부드럽게
            float Inside(float d, float edge)
            {
                return 1.0 - smoothstep(edge - _EdgeSoftness, edge, d);
            }

            // 카메라를 바라보는 정도 (1 = 정면, 0 = 실루엣)
            float Facing(Varyings input)
            {
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                return saturate(abs(dot(normalize(input.normalWS), viewDir)));
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            // 반환값은 프리멀티플라이드 (rgb, a)
            half4 FragCylinderCore(Varyings input)
            {
                float facing = Facing(input);
                float2 uv = input.uv;

                // 정면 = 짙은 내부, 실루엣 쪽 = 밝은 테두리, 그 바깥 = 옅은 글로우
                float inner = smoothstep(_InnerFacing - _EdgeSoftness, _InnerFacing, facing);
                float rim = smoothstep(_RimFacing - _EdgeSoftness, _RimFacing, facing) - inner;
                float glow = 1.0 - smoothstep(_RimFacing - _EdgeSoftness, _RimFacing, facing);

                // 내부를 따라 길게 흐르는 밝은 결 (둘레 방향 레인마다 다르게)
                float lane = floor(uv.x * _LineLanes);
                float flow = Noise1D(uv.y * _LineFrequency * 10.0 - _Time.y * _ScrollSpeed * 10.0 + lane * 17.13 + _Seed);
                float lines = smoothstep(0.55, 0.95, flow);
                // _InnerHot: 격렬한 연출용 추가 밝기 (내부를 코어 색 쪽으로 달구고 전체 밝기를 올림)
                float hotMix = saturate(lines * _LineStrength + _InnerHot * 0.35);
                half3 innerColor = lerp(_MainColor.rgb, _CoreColor.rgb, hotMix) * (1.0 + _InnerHot);

                half4 color = half4(0, 0, 0, 0);
                color.rgb += innerColor * inner;
                color.a += _InnerAlpha * inner;
                color.rgb += _CoreColor.rgb * rim * (1.0 + _InnerHot);
                color.a += rim;
                color.rgb += _DarkColor.rgb * glow * facing * 2.0 * (1.0 + _InnerHot);

                // 열린 끝(UV.y = 1)은 부드럽게 사라짐
                color *= 1.0 - smoothstep(1.0 - _EndFade, 1.0, uv.y);
                return color;
            }

            half4 FragCylinderSwirl(Varyings input)
            {
                float2 uv = input.uv;
                float time = _Time.y;

                // 길이를 따라 비틀린 띠
                float spiral = frac(uv.x * _SwirlBands + uv.y * _SwirlTwist - time * _SwirlSpeed + _Seed * 0.13);
                float bandIndex = floor(uv.x * _SwirlBands + uv.y * _SwirlTwist - time * _SwirlSpeed + _Seed * 0.13);
                float jag = Noise1D(uv.y * 40.0 + bandIndex * 7.7) * 0.06;
                float blade = smoothstep(0.0, 0.06, spiral) * (1.0 - smoothstep(0.22 + jag, 0.3 + jag, spiral));

                // 띠를 길이 방향으로 군데군데 끊어 조각난 칼날처럼
                float pieces = Noise1D(uv.y * 6.0 - time * _SwirlSpeed * 3.0 + bandIndex * 3.1 + _Seed);
                float mask = smoothstep(1.0 - _SwirlCoverage * 2.0, 1.0 - _SwirlCoverage * 2.0 + 0.3, pieces);

                // 칼날 앞쪽 가장자리에 얇은 밝은 선
                float edge = smoothstep(0.0, 0.03, spiral) * (1.0 - smoothstep(0.03, 0.07, spiral));

                float ends = smoothstep(0.02, 0.12, uv.y) * (1.0 - smoothstep(0.9, 1.0, uv.y));
                float a = blade * mask * ends * _ShadowAlpha;
                half3 rgb = _ShadowColor.rgb * a + _MainColor.rgb * edge * mask * ends * 0.6;
                return half4(rgb, a);
            }

            half4 FragCylinderGlow(Varyings input)
            {
                float facing = Facing(input);
                float ends = smoothstep(0.0, 0.1, input.uv.y) * (1.0 - smoothstep(0.9, 1.0, input.uv.y));
                return half4(_DarkColor.rgb * pow(facing, 2.5) * ends, 0.0);
            }

            half4 FragArc(float2 uv)
            {
                float d = abs(uv.y * 2.0 - 1.0);
                float core = Inside(d, 0.3);
                float glow = pow(saturate(1.0 - d), 2.0);
                return half4(_MainColor.rgb * glow + _CoreColor.rgb * core, 0.0);
            }

            half4 FragStreak(float2 uv)
            {
                float d = abs(uv.y * 2.0 - 1.0);
                float core = Inside(d, 0.35);
                float glow = pow(saturate(1.0 - d), 2.0);
                float trail = pow(saturate(uv.x), 1.5);
                return half4((_MainColor.rgb * glow + _CoreColor.rgb * core) * trail, 0.0);
            }

            half4 FragFlare(float2 uv)
            {
                float2 p = uv * 2.0 - 1.0;
                float r = length(p);
                float falloff = saturate(1.0 - r);
                float core = 1.0 - smoothstep(0.1, 0.2, r);
                return half4(_DarkColor.rgb * pow(falloff, 3.0) + _CoreColor.rgb * core, 0.0);
            }

            half4 FragRing(float2 uv)
            {
                float2 p = uv * 2.0 - 1.0;
                float r = length(p);
                float angle = atan2(p.y, p.x) + _Rotation;
                float time = _Time.y;

                // 불꽃처럼 들쭉날쭉한 안/바깥 경계
                float outerNoise = Noise1D(angle * _RingSpikes / 6.2831 * 4.0 + time * 9.0 + _Seed);
                float innerNoise = Noise1D(angle * _RingSpikes / 6.2831 * 3.0 - time * 7.0 + _Seed * 2.3);
                float outerEdge = 0.86 + outerNoise * 0.1;
                float innerEdge = _RingInner + innerNoise * 0.08;

                float band = smoothstep(innerEdge - 0.03, innerEdge, r) * (1.0 - smoothstep(outerEdge - 0.02, outerEdge, r));
                float center = (innerEdge + outerEdge) * 0.5;
                float hot = 1.0 - saturate(abs(r - center) / max((outerEdge - innerEdge) * 0.25, 0.001));

                // 링 안쪽은 아주 옅게 채움
                float fill = (1.0 - smoothstep(innerEdge - 0.05, innerEdge, r)) * 0.12;

                half3 rgb = lerp(_MainColor.rgb, _CoreColor.rgb, hot) * band + _MainColor.rgb * fill;
                float a = band * 0.9 + fill * 0.5;
                return half4(rgb, a);
            }

            half4 FragSmoke(float2 uv)
            {
                float2 p = uv * 2.0 - 1.0;
                float angle = atan2(p.y, p.x);
                float r = length(p) * (1.0 + Noise1D(angle * 2.0 + _Seed + _Time.y * 2.0) * 0.12);
                float a = pow(saturate(1.0 - r), 1.5) * _ShadowAlpha;
                return half4(_ShadowColor.rgb * a, a);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half4 color;
                if (_Mode < 0.5)
                {
                    color = FragCylinderCore(input);
                }
                else if (_Mode < 1.5)
                {
                    color = FragArc(input.uv);
                }
                else if (_Mode < 2.5)
                {
                    color = FragFlare(input.uv);
                }
                else if (_Mode < 3.5)
                {
                    color = FragRing(input.uv);
                }
                else if (_Mode < 4.5)
                {
                    color = FragStreak(input.uv);
                }
                else if (_Mode < 5.5)
                {
                    color = FragCylinderSwirl(input);
                }
                else if (_Mode < 6.5)
                {
                    color = FragSmoke(input.uv);
                }
                else
                {
                    color = FragCylinderGlow(input);
                }

                // 프리멀티플라이드이므로 rgb와 a를 함께 줄인다
                // 원통 메시(모드 0, 5, 7)는 버텍스 컬러가 없을 수 있어 버텍스 알파를 쓰지 않는다
                float fade = _Alpha;
                bool isCylinder = _Mode < 0.5 || (_Mode > 4.5 && _Mode < 5.5) || _Mode > 6.5;
                if (isCylinder == false)
                {
                    fade *= input.color.a;
                }
                color *= fade;
                return color;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
