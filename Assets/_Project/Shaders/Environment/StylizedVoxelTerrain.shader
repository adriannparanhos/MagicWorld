Shader "Custom/Environment/StylizedVoxelTerrain"
{
    Properties
    {
        _GrassColorA ("Grass Meadow A", Color) = (0.353, 0.659, 0.196, 1)
        _GrassColorB ("Grass Meadow B", Color) = (0.463, 0.753, 0.263, 1)
        _DirtColor ("Dirt Path Color", Color) = (0.651, 0.482, 0.294, 1)
        _RockColor ("Cliff Rock Color", Color) = (0.431, 0.459, 0.486, 1)
        _ShadowTint ("Cool Shadow Tint", Color) = (0.310, 0.435, 0.610, 1)
        _SlopeThreshold ("Slope Threshold", Range(0.4, 0.9)) = 0.72
        _VertexColorBlend ("Vertex Color Blend", Range(0.0, 1.0)) = 0.32
        _NoiseScale ("World Noise Scale", Range(0.01, 0.2)) = 0.045
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _GrassColorA;
                half4 _GrassColorB;
                half4 _DirtColor;
                half4 _RockColor;
                half4 _ShadowTint;
                half _SlopeThreshold;
                half _VertexColorBlend;
                half _NoiseScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                half4  vertexColor : COLOR;
                float  fogFactor   : TEXCOORD2;
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.vertexColor = IN.color;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float2 worldXZ = IN.positionWS.xz;

                // 1. Ruído mundial de baixa frequência para variar a campina verde (#5AA832 <-> #76C043)
                float meadowNoise = valueNoise(worldXZ * _NoiseScale);
                float detailNoise = valueNoise(worldXZ * (_NoiseScale * 3.1) + 19.4);
                half3 grassCol = lerp(_GrassColorA.rgb, _GrassColorB.rgb, saturate(meadowNoise * 0.75 + detailNoise * 0.25));

                // 2. Trilhas / faixas orgânicas de terra batida (#A67B4B)
                float pathWave = valueNoise(worldXZ * (_NoiseScale * 0.65) + float2(7.1, 3.8));
                float dirtMask = smoothstep(0.64, 0.78, pathWave) * 0.72;
                half3 flatCol = lerp(grassCol, _DirtColor.rgb, dirtMask);

                // 3. Slope Blending: encostas íngremes (normal.y <= 0.72) -> pedra estilizada (#6E757C)
                float rockVar = valueNoise(IN.positionWS.xy * 0.14 + IN.positionWS.zy * 0.14);
                half3 rockCol = _RockColor.rgb * lerp(0.88, 1.10, rockVar);
                half flatMask = smoothstep(_SlopeThreshold - 0.14, _SlopeThreshold + 0.06, nWS.y);
                half3 albedo = lerp(rockCol, flatCol, flatMask);

                // Preserva nuances de biomas/materiais pintados no Vertex Color (ex: areia, neve, madeira)
                half vLum = dot(IN.vertexColor.rgb, half3(0.299, 0.587, 0.114));
                if (vLum > 0.02)
                {
                    albedo = lerp(albedo, IN.vertexColor.rgb * 1.08, _VertexColorBlend);
                }

                // 4. Iluminação Soft Toon / Ramp com sombras azuladas (estilo BotW / Ghibli)
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndotl = dot(nWS, mainLight.direction);
                half rawLit = ndotl * mainLight.shadowAttenuation;
                half toonRamp = smoothstep(-0.18, 0.48, rawLit);

                half3 ambient = SampleSH(nWS);
                half3 warmLit = mainLight.color * 1.05 + ambient * 0.55;
                half3 coolShadow = _ShadowTint.rgb * 0.75 + ambient * 0.65;
                half3 finalLit = albedo * lerp(coolShadow, warmLit, toonRamp);

                // Rim suave celeste nas bordas voltadas para cima
                half skyBounce = saturate(nWS.y * 0.5 + 0.5) * 0.06;
                finalLit += half3(0.55, 0.78, 1.0) * skyBounce;

                finalLit = MixFog(finalLit, IN.fogFactor);
                return half4(finalLit, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}
