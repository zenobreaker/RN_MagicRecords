// URP Lit 모델이 불타듯 사라지는 셰이더. URP Lit과 속성 이름이 같아 재질의 셰이더만 바꿔 끼울 수 있다.
Shader "TheWheeler/CharacterDissolve"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
        _SmoothnessTextureChannel("Smoothness texture channel", Float) = 0
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _MetallicGlossMap("Metallic", 2D) = "white" {}
        _SpecColor("Specular", Color) = (0.2, 0.2, 0.2)
        _SpecGlossMap("Specular", 2D) = "white" {}
        _BumpScale("Scale", Float) = 1.0
        _BumpMap("Normal Map", 2D) = "bump" {}
        _OcclusionStrength("Strength", Range(0.0, 1.0)) = 1.0
        _OcclusionMap("Occlusion", 2D) = "white" {}
        [HDR] _EmissionColor("Color", Color) = (0,0,0)
        _EmissionMap("Emission", 2D) = "white" {}
        _Surface("__surface", Float) = 0.0
        _Cull("__cull", Float) = 2.0

        [Header(Dissolve)]
        _DissolveAmount("Amount", Range(0.0, 1.0)) = 0.0
        _DissolveScale("Noise Scale", Float) = 2.5
        _DissolveEdgeWidth("Edge Width", Range(0.0, 0.3)) = 0.08
        [HDR] _DissolveEdgeColor("Edge Color", Color) = (4.0, 1.6, 0.4, 1.0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"

        float _DissolveAmount;
        float _DissolveScale;
        float _DissolveEdgeWidth;
        half4 _DissolveEdgeColor;

        float DissolveHash(float3 cell)
        {
            cell = frac(cell * 0.3183099 + 0.1);
            cell *= 17.0;
            return frac(cell.x * cell.y * cell.z * (cell.x + cell.y + cell.z));
        }

        float DissolveValueNoise(float3 position)
        {
            float3 cell = floor(position);
            float3 local = frac(position);
            local = local * local * (3.0 - 2.0 * local);

            float4 lower = float4(DissolveHash(cell), DissolveHash(cell + float3(1, 0, 0)),
                DissolveHash(cell + float3(0, 1, 0)), DissolveHash(cell + float3(1, 1, 0)));
            float4 upper = float4(DissolveHash(cell + float3(0, 0, 1)), DissolveHash(cell + float3(1, 0, 1)),
                DissolveHash(cell + float3(0, 1, 1)), DissolveHash(cell + float3(1, 1, 1)));
            float4 depth = lerp(lower, upper, local.z);
            float2 height = lerp(depth.xy, depth.zw, local.y);
            return lerp(height.x, height.y, local.x);
        }

        // 남은 정도를 반환한다. 0보다 작으면 이미 사라진 부분이다.
        float DissolveRemain(float3 positionWS)
        {
            float3 position = positionWS * _DissolveScale;
            float noise = DissolveValueNoise(position) * 0.65 + DissolveValueNoise(position * 2.7) * 0.35;
            // 진행도 0에서는 테두리까지 보이지 않고 1에서는 전부 사라지도록 범위를 넓힌다.
            return noise - lerp(-_DissolveEdgeWidth - 0.001, 1.001, _DissolveAmount);
        }

        void DissolveClip(float3 positionWS)
        {
            clip(DissolveRemain(positionWS));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma editor_sync_compilation
            #pragma vertex LitPassVertex
            #pragma fragment DissolveLitFragment

            // 실행 중 셰이더를 교체하므로 빌드에서 빠지지 않게 multi_compile로 둔다.
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile_local_fragment _ _METALLICSPECGLOSSMAP
            #pragma multi_compile_local_fragment _ _EMISSION

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            half4 DissolveLitFragment(Varyings input) : SV_Target
            {
                float remain = DissolveRemain(input.positionWS);
                clip(remain);

                half4 color;
                LitPassFragment(input, color);
                float edge = saturate(1.0 - remain / max(_DissolveEdgeWidth, 0.0001));
                color.rgb = lerp(color.rgb, _DissolveEdgeColor.rgb, edge * edge);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma editor_sync_compilation
            #pragma vertex DissolveShadowVertex
            #pragma fragment DissolveShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"

            struct DissolveVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            DissolveVaryings DissolveShadowVertex(Attributes input)
            {
                DissolveVaryings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = GetShadowPositionHClip(input);
                return output;
            }

            half4 DissolveShadowFragment(DissolveVaryings input) : SV_Target
            {
                DissolveClip(input.positionWS);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags
            {
                "LightMode" = "DepthOnly"
            }

            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma editor_sync_compilation
            #pragma vertex DissolveDepthVertex
            #pragma fragment DissolveDepthFragment

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings DissolveDepthVertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half DissolveDepthFragment(Varyings input) : SV_Target
            {
                DissolveClip(input.positionWS);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags
            {
                "LightMode" = "DepthNormals"
            }

            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma editor_sync_compilation
            #pragma vertex DissolveNormalsVertex
            #pragma fragment DissolveNormalsFragment

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings DissolveNormalsVertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 DissolveNormalsFragment(Varyings input) : SV_Target
            {
                DissolveClip(input.positionWS);
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
