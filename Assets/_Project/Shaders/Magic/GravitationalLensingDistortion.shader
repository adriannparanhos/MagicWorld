Shader "Custom/MagicWorld/GravitationalLensingDistortion"
{
    Properties
    {
        _DistortionStrength ("Distortion Strength", Range(0.0, 0.25)) = 0.085
        _SwirlSpeed ("Accretion Swirl Speed", Float) = 3.5
        [HDR] _RingColor ("Einstein Ring HDR Color", Color) = (1.6, 0.6, 3.8, 1.0)
        _RingIntensity ("Ring Intensity", Range(0.0, 3.0)) = 1.25
        _FresnelPower ("Edge Falloff Power", Range(0.5, 6.0)) = 2.2
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+50" }
        LOD 100

        Pass
        {
            Name "GravitationalLensing"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos  : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 viewDirWS  : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                float _DistortionStrength;
                float _SwirlSpeed;
                half4 _RingColor;
                float _RingIntensity;
                float _FresnelPower;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.screenPos = ComputeScreenPos(posInputs.positionCS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceViewDir(posInputs.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);
                float ndotv = saturate(dot(nWS, vWS));

                // Máscara suave: 0 na borda externa (sem corte quadrado/duro), pico no anel de Einstein
                float edgeMask = smoothstep(0.0, 0.45, ndotv);
                float einsteinBand = pow(sin(ndotv * 3.14159265), 1.6);

                // Direção de lente radial + torção espiral do disco de acreção em view space
                float3 nVS = TransformWorldToViewDir(nWS, true);
                float2 radial = nVS.xy;
                float2 tangent = float2(-radial.y, radial.x);
                float swirlWave = 0.75 + 0.25 * sin(_Time.y * _SwirlSpeed + atan2(radial.y, radial.x) * 3.0);

                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float2 offset = (radial * 0.75 + tangent * 0.65 * swirlWave) * _DistortionStrength * einsteinBand;
                float2 distortedUV = clamp(screenUV + offset, float2(0.002, 0.002), float2(0.998, 0.998));

                half3 bgColor = SampleSceneColor(distortedUV);

                // Brilho sutil do anel de Einstein / disco de acreção
                float rimGlow = pow(1.0 - ndotv, _FresnelPower) * edgeMask * _RingIntensity;
                half3 finalCol = bgColor + _RingColor.rgb * rimGlow * (0.65 + 0.35 * swirlWave);

                return half4(finalCol, edgeMask);
            }
            ENDHLSL
        }
    }
}
