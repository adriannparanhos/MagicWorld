Shader "Custom/MagicWorld/UmbraBlackoutDome"
{
    Properties
    {
        _RimColor ("Shadow Rim Color", Color) = (0.34, 0.06, 0.62, 1.0)
        _Opacity ("Blackout Opacity", Range(0.0, 1.0)) = 0.985
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+15"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Name "UmbraBlackoutForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColor;
                float _Opacity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                return OUT;
            }

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                // Por dentro do domo: escuridão 100% negra absoluta impedindo qualquer visão!
                if (!isFrontFace)
                {
                    return half4(0.0, 0.0, 0.0, saturate(_Opacity));
                }

                // Por fora: esfera de trevas impenetrável com borda sutil roxo-sombrio pulsante
                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetCameraPositionWS() - IN.positionWS);
                float fresnel = pow(1.0 - saturate(dot(N, V)), 3.2);
                float pulse = 0.8 + 0.2 * sin(_Time.y * 4.2 + IN.positionWS.y * 1.5);
                half3 col = _RimColor.rgb * (fresnel * 1.15 * pulse);
                return half4(col, saturate(_Opacity));
            }
            ENDHLSL
        }
    }
}
