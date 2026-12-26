// 마탄 : 극악무도(버스터샷) 이펙트 전용 셰이더 (URP Unlit, 텍스처 없이 절차적으로 그림)
// 프리멀티플라이드 합성(Blend One OneMinusSrcAlpha): 알파 0이면 가산(빛), 알파가 있으면 덮어 그림
// _Mode 0: 탄환 껍질 구체 - 실루엣이 밝은 프레넬 + 흐르는 난류 띠 (가산)
// _Mode 1: 탄환 내부 소용돌이 - 카메라를 향한 쿼드에 회전하는 나선 팔 (가산)
// _Mode 2: 폭발 반구 - 비틀려 도는 소용돌이 띠 + 밝은 테두리 (일부 알파)
// _Mode 3: 글로우 플레어 (Quad, 가산)
// _Mode 4: 바닥 충격파 링 (Quad, 가산)
// _Mode 5: 빛줄기/궤도 호 (LineRenderer, 가산, UV.x 0 = 꼬리, 1 = 머리)
Shader "TheWheeler/Effects/BusterShot"
{
    Properties
    {
        [HDR] _CoreColor("Core Color", Color) = (1.6, 1.9, 2.0, 1)
        [HDR] _MainColor("Main Color", Color) = (0.25, 0.9, 1.6, 1)
        [HDR] _DeepColor("Deep Color", Color) = (0.05, 0.25, 0.9, 1)

        _Mode("Mode", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0

        _SwirlBands("Swirl Bands", Float) = 4
        _SwirlTwist("Swirl Twist", Float) = 1.6
        _SwirlSpeed("Swirl Speed", Float) = 2.5
        _RimPower("Rim Power", Range(0.5, 8)) = 2.5
        _BandAlpha("Band Opacity", Range(0, 1)) = 0.35
        _RingInner("Ring Inner", Range(0, 1)) = 0.8

        _Alpha("Alpha", Range(0, 1)) = 1
        _Seed("Seed", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "BusterShot"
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
                half4 _DeepColor;
                float _Mode;
                float _Cull;
                float _SwirlBands;
                float _SwirlTwist;
                float _SwirlSpeed;
                float _RimPower;
                float _BandAlpha;
                float _RingInner;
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
            half4 FragShell(Varyings input)
            {
                float facing = Facing(input);
                float rim = pow(1.0 - facing, _RimPower);
                float time = _Time.y;

                // 구 표면을 비스듬히 휘감아 흐르는 난류 띠
                float2 uv = input.uv;
                float flow = Noise1D(uv.x * 18.0 + uv.y * 9.0 - time * _SwirlSpeed * 3.0 + _Seed);
                flow += 0.5 * Noise1D(uv.x * 37.0 - uv.y * 14.0 + time * _SwirlSpeed * 4.0 + _Seed * 2.1);
                float bands = smoothstep(0.35, 1.1, flow);

                half3 rgb = _MainColor.rgb * (0.12 + bands * 0.6) + _CoreColor.rgb * rim * 1.2 + _DeepColor.rgb * 0.15;
                return half4(rgb, 0.0);
            }

            half4 FragVortex(float2 uv)
            {
                float2 p = uv * 2.0 - 1.0;
                float r = length(p);
                float angle = atan2(p.y, p.x);
                float time = _Time.y;

                // 중심으로 말려 들어가는 나선 팔
                float arms = frac(angle / 6.2831 * _SwirlBands + log(max(r, 0.02)) * _SwirlTwist + time * _SwirlSpeed);
                float arm = smoothstep(0.0, 0.15, arms) * (1.0 - smoothstep(0.35, 0.6, arms));
                float jag = Noise1D(angle * 6.0 + r * 10.0 - time * 12.0 + _Seed) * 0.5 + 0.5;
                float body = 1.0 - smoothstep(0.7, 1.0, r);

                float core = 1.0 - smoothstep(0.08, 0.28, r);
                half3 rgb = _MainColor.rgb * arm * (0.5 + jag * 0.7) * body + _DeepColor.rgb * body * 0.35 + _CoreColor.rgb * core * 1.5;
                return half4(rgb, 0.0);
            }

            half4 FragDome(Varyings input)
            {
                float facing = Facing(input);
                float rim = pow(1.0 - facing, _RimPower);
                float2 uv = input.uv;
                float time = _Time.y;

                // UV.x = 둘레, UV.y = 0(바닥) ~ 1(꼭대기). 위로 갈수록 더 비틀려 도는 띠
                float x = uv.x * _SwirlBands + uv.y * _SwirlTwist - time * _SwirlSpeed + _Seed * 0.17;
                float spiral = frac(x);
                float bandIndex = floor(x);
                float jag = Noise1D(uv.y * 30.0 + bandIndex * 5.3 + time * 3.0) * 0.08;
                float blade = smoothstep(0.0, 0.05, spiral) * (1.0 - smoothstep(0.4 + jag, 0.55 + jag, spiral));

                // 띠 안쪽의 가늘고 빠른 빛 결
                float streak = smoothstep(0.6, 0.95, Noise1D(uv.x * 60.0 + uv.y * 20.0 - time * _SwirlSpeed * 6.0 + bandIndex * 11.0));

                // 띠 앞쪽 가장자리의 밝은 선
                float edge = smoothstep(0.0, 0.03, spiral) * (1.0 - smoothstep(0.03, 0.09, spiral));

                // 바닥과 꼭대기 쪽은 부드럽게
                float ground = smoothstep(0.0, 0.08, uv.y);

                half3 rgb = _DeepColor.rgb * blade * 0.8;
                rgb += _MainColor.rgb * (blade * (0.4 + streak * 1.2) + edge * 1.5);
                rgb += _CoreColor.rgb * (rim * 1.4 + edge * blade * 0.6);
                float a = blade * _BandAlpha;
                return half4(rgb * ground, a * ground);
            }

            half4 FragFlare(float2 uv)
            {
                float r = length(uv * 2.0 - 1.0);
                float falloff = saturate(1.0 - r);
                float core = 1.0 - smoothstep(0.1, 0.25, r);
                return half4(_MainColor.rgb * pow(falloff, 3.0) + _CoreColor.rgb * core, 0.0);
            }

            half4 FragRing(float2 uv)
            {
                float2 p = uv * 2.0 - 1.0;
                float r = length(p);
                float angle = atan2(p.y, p.x);
                float wobble = Noise1D(angle * 4.0 + _Seed + _Time.y * 6.0) * 0.04;
                float halfWidth = (1.0 - _RingInner) * 0.5;
                float center = 1.0 - halfWidth + wobble;
                float d = abs(r - center) / max(halfWidth, 0.0001);
                float glow = pow(saturate(1.0 - d), 2.0);
                float core = 1.0 - smoothstep(0.15, 0.35, d);
                return half4(_MainColor.rgb * glow + _CoreColor.rgb * core, 0.0);
            }

            half4 FragStreak(float2 uv)
            {
                float d = abs(uv.y * 2.0 - 1.0);
                float core = 1.0 - smoothstep(0.25, 0.4, d);
                float glow = pow(saturate(1.0 - d), 2.0);
                float trail = pow(saturate(uv.x), 1.3);
                return half4((_MainColor.rgb * glow + _CoreColor.rgb * core) * trail, 0.0);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half4 color;
                bool isMesh = false;
                if (_Mode < 0.5)
                {
                    color = FragShell(input);
                    isMesh = true;
                }
                else if (_Mode < 1.5)
                {
                    color = FragVortex(input.uv);
                }
                else if (_Mode < 2.5)
                {
                    color = FragDome(input);
                    isMesh = true;
                }
                else if (_Mode < 3.5)
                {
                    color = FragFlare(input.uv);
                }
                else if (_Mode < 4.5)
                {
                    color = FragRing(input.uv);
                }
                else
                {
                    color = FragStreak(input.uv);
                }

                // 프리멀티플라이드이므로 rgb와 a를 함께 줄인다
                // 절차 생성 구/반구 메시(모드 0, 2)는 버텍스 컬러를 쓰지 않는다
                float fade = _Alpha;
                if (isMesh == false)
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
