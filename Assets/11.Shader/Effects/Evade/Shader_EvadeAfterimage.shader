// 회피 잔상 셰이더 (URP Unlit). 가장자리가 밝고 안쪽은 옅은 실루엣을 그린다.
Shader "TheWheeler/Effects/EvadeAfterimage"
{
    Properties
    {
        [HDR] _Color("Color", Color) = (0.05, 0.5, 1.2, 1)
        _Alpha("Alpha", Range(0, 1)) = 1
        _Fill("Fill", Range(0, 1)) = 0.5
        _RimPower("Rim Power", Range(0.5, 6)) = 1.8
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
            Name "EvadeAfterimage"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Blend SrcAlpha OneMinusSrcAlpha
            // 겹친 다리나 무기가 비쳐 실루엣이 뭉개지지 않도록 깊이를 기록한다
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Alpha;
                float _Fill;
                float _RimPower;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDirWS = GetWorldSpaceViewDir(positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float facing = saturate(dot(normalize(input.normalWS), normalize(input.viewDirWS)));
                float rim = pow(1.0 - facing, _RimPower);
                float strength = saturate(_Fill + rim);
                return half4(_Color.rgb * (0.7 + rim * 1.5), strength * _Alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
