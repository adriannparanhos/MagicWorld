Shader "Custom/MagicWorld/SingularityGravityLens"
{
    Properties
    {
        _DistortionStrength ("Gravity Warp Strength", Range(0.0, 0.28)) = 0.135
        _SwirlSpeed ("Einstein Swirl Speed", Float) = 4.2
        [HDR] _EinsteinRingColor ("Einstein Ring HDR", Color) = (1.6, 0.9, 2.8, 1.0)
        _LensAlpha ("Lens Alpha", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-10"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SingularityGravityLens"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                float _DistortionStrength;
                float _SwirlSpeed;
                half4 _EinsteinRingColor;
                float _LensAlpha;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = vpi.positionCS;
                OUT.screenPos = ComputeScreenPos(vpi.positionCS);
                OUT.normalWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(vpi.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);
                float ndotv = saturate(dot(nWS, vWS));

                // Suave nas bordas externas (ZERO bolha dura), núcleo do Horizonte de Eventos 100% nítido e pico gravitacional no Anel de Einstein!
                float outerFade = smoothstep(0.02, 0.42, ndotv);
                float horizonClear = 1.0 - smoothstep(0.89, 0.96, ndotv);
                float einsteinRing = exp(-pow((ndotv - 0.56) * 3.6, 2.0)) * horizonClear;

                float3 nVS = TransformWorldToViewDir(nWS, true);
                float2 radial = nVS.xy;
                float2 tangent = float2(-radial.y, radial.x);
                float angle = atan2(radial.y, radial.x);
                float swirlWave = 0.72 + 0.28 * sin(_Time.y * _SwirlSpeed + angle * 3.0);

                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float2 offset = (radial * 0.85 + tangent * 0.55 * swirlWave) * (_DistortionStrength * einsteinRing * _LensAlpha);
                float2 distortedUV = clamp(screenUV + offset, float2(0.003, 0.003), float2(0.997, 0.997));

                half3 bg = SampleSceneColor(distortedUV);

                // Fino anel de Einstein translúcido cintilando na dobra da gravidade (nunca invade o horizonte negro!)
                float thinRing = exp(-pow((ndotv - 0.66) * 10.5, 2.0)) * horizonClear * 0.46 * swirlWave;
                half3 col = bg + _EinsteinRingColor.rgb * (thinRing * _LensAlpha);
                half alpha = saturate(outerFade * einsteinRing * 1.45 * _LensAlpha);
                if (alpha <= 0.01) discard;

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
