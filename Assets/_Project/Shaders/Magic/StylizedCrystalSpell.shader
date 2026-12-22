Shader "Custom/MagicWorld/StylizedCrystalSpell"
{
    Properties
    {
        _BaseColor ("Crystal Core Color", Color) = (0.45, 0.92, 1.0, 1)
        [HDR] _RimColor ("Crystal Edge HDR", Color) = (2.6, 5.0, 6.0, 1)
        _FresnelPower ("Fresnel Power", Range(0.5, 6.0)) = 2.4
        _Alpha ("Crystal Opacity", Range(0.2, 1.0)) = 0.78
        _ScrollSpeed ("Shimmer Speed", Float) = -2.5
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        LOD 200

        Pass
        {
            Name "ForwardCrystal"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 viewDirWS  : TEXCOORD1;
                float3 posOS      : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _RimColor;
                float _FresnelPower;
                float _Alpha;
                float _ScrollSpeed;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceViewDir(posInputs.positionWS);
                OUT.posOS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);
                Light mainLight = GetMainLight();
                float3 lDir = normalize(mainLight.direction);

                float ndl = saturate(dot(nWS, lDir)) * 0.55 + 0.45;
                float3 hDir = normalize(lDir + vWS);
                float spec = pow(saturate(dot(nWS, hDir)), 24.0);
                float shimmer = 0.85 + 0.15 * sin(IN.posOS.z * 12.0 + _Time.y * _ScrollSpeed * 3.0);

                float fresnel = pow(1.0 - saturate(dot(nWS, vWS)), _FresnelPower);
                half3 col = _BaseColor.rgb * ndl * shimmer + _RimColor.rgb * (fresnel * 0.9 + spec * 0.75);
                half alpha = saturate(_Alpha + fresnel * 0.25);

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
