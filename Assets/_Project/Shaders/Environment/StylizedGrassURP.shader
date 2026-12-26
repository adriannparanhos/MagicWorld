Shader "MagicWorld/Environment/StylizedGrassURP"
{
    Properties
    {
        _RootColor ("Cor da Raiz", Color) = (0.12, 0.36, 0.14, 1)
        _TipColorA ("Cor da Ponta (Verde Esmeralda)", Color) = (0.36, 0.78, 0.20, 1)
        _TipColorB ("Cor da Ponta (Verde Dourado)", Color) = (0.64, 0.88, 0.24, 1)
        _FlowerColorA ("Cor da Flor A (Papoula Vermelha)", Color) = (0.96, 0.22, 0.26, 1)
        _FlowerColorB ("Cor da Flor B (Azul Celeste)", Color) = (0.28, 0.56, 1.00, 1)
        _FlowerColorC ("Cor da Flor C (Ouro / Rosa)", Color) = (1.00, 0.84, 0.36, 1)
        _PatchScale ("Escala das Manchas de Cor", Range(0.01, 0.5)) = 0.065
        _BladeVariation ("Variacao por Lamina", Range(0.0, 0.4)) = 0.14
        _WindSpeed ("Velocidade do Vento", Range(0.0, 6.0)) = 2.4
        _WindStrength ("Forca do Vento", Range(0.0, 0.6)) = 0.19
        _WindFrequency ("Frequencia da Onda de Vento", Range(0.05, 1.0)) = 0.22
        _WindDirection ("Direcao do Vento (XZ)", Vector) = (1.0, 0.0, 0.45, 0.0)
        _ShadowStrength ("Intensidade da Sombra", Range(0.0, 1.0)) = 0.45
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RootColor;
                half4 _TipColorA;
                half4 _TipColorB;
                half4 _FlowerColorA;
                half4 _FlowerColorB;
                half4 _FlowerColorC;
                float _PatchScale;
                half _BladeVariation;
                float _WindSpeed;
                float _WindStrength;
                float _WindFrequency;
                float4 _WindDirection;
                half _ShadowStrength;
            CBUFFER_END

            // Campos globais de magias em tempo real (EnvironmentalReactionHub — 100% na GPU)
            float4 _SpellFieldPos[4];    // xyz = pos, w = radius
            float4 _SpellFieldParams[4]; // x = forceSign (+push Ventus / -pull Gravis/Nihil), y = tintType (1=burn,2=freeze,3=mud/acid,4=umbra/void), z = intensity

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 color : TEXCOORD2;
                float4 shadowCoord : TEXCOORD3;
                float fogFactor : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                float3 worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                float heightWeight = IN.color.r * IN.color.r;

                float2 windDir = normalize(_WindDirection.xz + float2(0.0001, 0.0));
                float wavePhase = dot(worldPos.xz, windDir) * _WindFrequency - _Time.y * _WindSpeed + IN.color.b * 3.14159;
                float gust = sin(wavePhase) * 0.65 + sin(wavePhase * 2.13 + 1.4) * 0.35;

                float displacement = gust * _WindStrength * heightWeight;
                worldPos.x += windDir.x * displacement;
                worldPos.z += windDir.y * displacement;
                worldPos.y -= abs(displacement) * 0.25;

                // Interacao fisica GPU: Ventus dobra violentamente para fora, Gravis/Nihil suga para o centro!
                [unroll]
                for (int fi = 0; fi < 4; fi++)
                {
                    float fRadius = _SpellFieldPos[fi].w;
                    float fIntensity = _SpellFieldParams[fi].z;
                    if (fRadius > 0.01 && fIntensity > 0.01)
                    {
                        float2 toGrass = worldPos.xz - _SpellFieldPos[fi].xz;
                        float dist = length(toGrass) + 0.0001;
                        float atten = saturate(1.0 - dist / fRadius) * fIntensity;
                        float2 dirXZ = toGrass / dist;
                        float waveShock = 1.0 + 0.35 * sin(_Time.y * 12.0 - dist * 1.4);
                        float pushPull = _SpellFieldParams[fi].x * atten * 0.92 * heightWeight * waveShock;
                        worldPos.xz += dirXZ * pushPull;
                        worldPos.y -= min(0.45, abs(pushPull) * 0.42);
                    }
                }

                OUT.worldPos = worldPos;
                OUT.positionHCS = TransformWorldToHClip(worldPos);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.color = IN.color;
                OUT.shadowCoord = TransformWorldToShadowCoord(worldPos);
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);

                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float patchNoise = ValueNoise(IN.worldPos.xz * _PatchScale);
                float flowerVar = Hash21(floor(IN.worldPos.xz * 2.5));
                half3 tipColor = lerp(_TipColorA.rgb, _TipColorB.rgb, patchNoise);
                half3 grassColor = lerp(_RootColor.rgb, tipColor, saturate(IN.color.r));

                half bladeTint = 1.0 + (IN.color.b - 0.5) * _BladeVariation;
                grassColor *= bladeTint;

                // Flores silvestres vibrantes estilo anime (papoulas vermelhas, azul celeste, dourado)
                half3 flowerColor = flowerVar < 0.40 ? _FlowerColorA.rgb : (flowerVar < 0.78 ? _FlowerColorB.rgb : _FlowerColorC.rgb);
                half3 albedo = lerp(grassColor, flowerColor, saturate(IN.color.g));
                half3 emissive = half3(0.0, 0.0, 0.0);

                // Reacao elemental GPU na grama:
                // 1=Ignis/Vulcan (queima/carvao + brasas), 2=Glacies (geada azul-gelo), 3=Lutum/Miasma (lama/acido), 4=Umbra/Void (dessaturacao sombria)
                [unroll]
                for (int ti = 0; ti < 4; ti++)
                {
                    float r = _SpellFieldPos[ti].w;
                    float inten = _SpellFieldParams[ti].z;
                    float tType = _SpellFieldParams[ti].y;
                    if (r > 0.01 && inten > 0.01 && tType > 0.5)
                    {
                        float d = length(IN.worldPos.xz - _SpellFieldPos[ti].xz);
                        float mask = saturate(1.0 - d / r) * inten;
                        if (tType < 1.5)
                        {
                            albedo = lerp(albedo, half3(0.07, 0.05, 0.04), mask * 0.90);
                            float emberFlicker = 0.7 + 0.3 * sin(_Time.y * 14.0 + IN.worldPos.x * 3.0);
                            emissive += half3(1.65, 0.42, 0.06) * (saturate(IN.color.r) * mask * 0.65 * emberFlicker);
                        }
                        else if (tType < 2.5)
                        {
                            albedo = lerp(albedo, half3(0.72, 0.94, 1.0), mask * 0.88);
                        }
                        else if (tType < 3.5)
                        {
                            albedo = lerp(albedo, half3(0.24, 0.22, 0.11), mask * 0.85);
                        }
                        else
                        {
                            // Umbra / Void: dessaturacao real + tom violeta-cinza funebre
                            half luma = dot(albedo, half3(0.299, 0.587, 0.114));
                            half3 desat = half3(luma, luma, luma) * half3(0.42, 0.34, 0.52);
                            albedo = lerp(albedo, desat, mask * 0.92);
                        }
                    }
                }

                float3 normalWS = normalize(IN.normalWS);
                Light mainLight = GetMainLight(IN.shadowCoord);

                half ndotl = saturate(dot(normalWS, mainLight.direction) * 0.5 + 0.5);
                half shadowAtten = lerp(1.0, mainLight.shadowAttenuation, _ShadowStrength);
                half3 directLight = mainLight.color * ndotl * shadowAtten;
                half3 ambientLight = SampleSH(normalWS);

                half3 finalColor = albedo * (directLight + ambientLight) + emissive;
                finalColor = MixFog(finalColor, IN.fogFactor);

                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }
    }
}
