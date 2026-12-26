Shader "Custom/MagicWorld/StylizedCrystalSpell"
{
    Properties
    {
        _BaseColor ("Crystal Tint Color", Color) = (0.45, 0.92, 1.0, 1)
        [HDR] _RimColor ("Crystal Edge / Prism HDR", Color) = (1.8, 3.2, 3.8, 1)
        _FresnelPower ("Fresnel Power", Range(0.5, 6.0)) = 2.6
        _Alpha ("Crystal Opacity", Range(0.15, 1.0)) = 0.44
        _ScrollSpeed ("Shimmer Speed", Float) = -1.6
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+8" }
        LOD 200

        // Pass 1: Faces internas suaves (dá profundidade real de cristal translúcido ao olhar através das torres!)
        Pass
        {
            Name "CrystalBackface"
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Front
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vertBack
            #pragma fragment fragBack
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS      : TEXCOORD0;
                float3 viewDirWS  : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _RimColor;
                float _FresnelPower;
                float _Alpha;
                float _ScrollSpeed;
            CBUFFER_END

            Varyings vertBack(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = vpi.positionCS;
                OUT.posWS = vpi.positionWS;
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(vpi.positionWS);
                return OUT;
            }

            half4 fragBack(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 facetN = normalize(cross(ddx(IN.posWS), ddy(IN.posWS)));
                float3 vWS = normalize(IN.viewDirWS);
                float fresnel = pow(1.0 - abs(dot(facetN, vWS)), 2.2);
                half3 innerCol = _BaseColor.rgb * 0.65 + _RimColor.rgb * fresnel * 0.28;
                return half4(innerCol, saturate(_Alpha * 0.42 + fresnel * 0.16));
            }
            ENDHLSL
        }

        // Pass 2: Faces externas facetadas com refração real (_CameraOpaqueTexture), dispersão prismática e reflexo especular de vidro!
        Pass
        {
            Name "ForwardCrystalGlass"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 viewDirWS  : TEXCOORD1;
                float3 posWS      : TEXCOORD2;
                float3 posOS      : TEXCOORD3;
                float4 screenPos  : TEXCOORD4;
                float fogFactor   : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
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
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = vpi.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(vpi.positionWS);
                OUT.posWS = vpi.positionWS;
                OUT.posOS = IN.positionOS.xyz;
                OUT.screenPos = ComputeScreenPos(vpi.positionCS);
                OUT.fogFactor = ComputeFogFactor(vpi.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                // Normais facetadas de cristal lapidado (75% flat facet + 25% smooth para arestas de diamante!)
                float3 smoothN = normalize(IN.normalWS);
                float3 flatN = normalize(cross(ddx(IN.posWS), ddy(IN.posWS)));
                if (dot(flatN, smoothN) < 0.0) flatN = -flatN;
                float3 nWS = normalize(lerp(smoothN, flatN, 0.78));
                float3 vWS = normalize(IN.viewDirWS);

                // Refração real do cenário através do cristal com leve dispersão prismática RGB
                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float3 nVS = TransformWorldToViewDir(nWS, true);
                float2 refractOff = nVS.xy * 0.028;
                float2 uvR = saturate(screenUV + refractOff * 1.12);
                float2 uvG = saturate(screenUV + refractOff * 1.00);
                float2 uvB = saturate(screenUV + refractOff * 0.88);
                half3 bgRefract = half3(SampleSceneColor(uvR).r, SampleSceneColor(uvG).g, SampleSceneColor(uvB).b);

                // Iluminação especular afiada + reflexão de céu estilizada nas facetas de vidro
                Light mainLight = GetMainLight();
                float3 lDir = normalize(mainLight.direction);
                float3 hDir = normalize(lDir + vWS);
                float ndl = saturate(dot(nWS, lDir));
                float specSharp = pow(saturate(dot(nWS, hDir)), 64.0);
                float specBroad = pow(saturate(dot(nWS, hDir)), 14.0);

                float3 reflDir = reflect(-vWS, nWS);
                float skyMask = saturate(reflDir.y * 0.65 + 0.45);
                half3 skyRefl = lerp(half3(0.28, 0.45, 0.62), half3(0.88, 0.96, 1.05), skyMask);

                // Reflexo Fresnel + brilho iridescente sutil nas quinas lapidadas
                float ndv = saturate(dot(nWS, vWS));
                float fresnel = pow(1.0 - ndv, max(1.2, _FresnelPower));
                float facetGlint = smoothstep(0.65, 0.98, abs(dot(nWS, normalize(float3(0.45, 0.82, 0.35)))));
                float prismPhase = dot(nWS, float3(1.7, 2.3, 1.1)) * 3.0 + ndv * 5.0 + _Time.y * _ScrollSpeed * 0.4;
                half3 iridescence = half3(
                    0.5 + 0.5 * sin(prismPhase),
                    0.5 + 0.5 * sin(prismPhase + 2.09),
                    0.5 + 0.5 * sin(prismPhase + 4.18)) * 0.35;

                // Combinação física de vidro cristalino: fundo refratado tingido + reflexo do céu + especular de diamante!
                half3 glassBody = lerp(bgRefract * lerp(half3(1, 1, 1), _BaseColor.rgb * 1.25, 0.58), _BaseColor.rgb * (0.55 + ndl * 0.55), saturate(_Alpha * 0.55));
                half3 reflections = (skyRefl + iridescence) * (0.24 + fresnel * 0.72) + half3(1.0, 1.0, 1.0) * (specSharp * 1.65 + facetGlint * 0.18);
                half3 edgeGlow = _RimColor.rgb * (fresnel * 0.48 + specBroad * 0.18);

                half3 finalCol = glassBody + reflections + edgeGlow;
                finalCol = MixFog(finalCol, IN.fogFactor);

                // Semi-transparente no centro das facetas (~0.52) e altamente reflexivo nas bordas (~0.92)!
                half finalAlpha = saturate(lerp(max(0.42, _Alpha), 0.94, fresnel * 0.85 + specSharp * 0.45));
                return half4(finalCol, finalAlpha);
            }
            ENDHLSL
        }
    }
}
