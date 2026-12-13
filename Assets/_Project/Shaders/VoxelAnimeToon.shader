Shader "MagicWorld/VoxelAnimeToon"
{
    Properties
    {
        _ShadowTint ("Shadow Tint", Color) = (0.34, 0.36, 0.58, 1)
        _MidToneStrength ("Mid-Tone Brightness", Range(0.5, 0.95)) = 0.78
        _HighlightBoost ("Direct Light Boost", Range(1.0, 1.25)) = 1.08
        _OutlineColor ("Ink Outline Color", Color) = (0.10, 0.09, 0.16, 1)
        _OutlineWidth ("Outline Width (UV)", Range(0.0, 0.08)) = 0.024
        _OutlineFadeStart ("Outline Fade Start", Float) = 20.0
        _OutlineFadeEnd ("Outline Fade End", Float) = 62.0
        _EmissionStrength ("Magic Block Emission", Range(0.0, 2.0)) = 0.45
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

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShadowTint;
                half  _MidToneStrength;
                half  _HighlightBoost;
                half4 _OutlineColor;
                float _OutlineWidth;
                float _OutlineFadeStart;
                float _OutlineFadeEnd;
                half  _EmissionStrength;
            CBUFFER_END

            float _NightGlowFactor;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                float2 uv2        : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD2;
                float2 uv2        : TEXCOORD3;
                float  fogFactor  : TEXCOORD4;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.color = IN.color;
                OUT.uv = IN.uv;
                OUT.uv2 = IN.uv2;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 normalWS = normalize(IN.normalWS);
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half3 baseColor = IN.color.rgb;
                half ao = saturate(IN.color.a);
                half isEmissive = step(0.5h, (half)IN.uv2.x);

                // Cel-Shading em 3 faixas nítidas (Luz Direta / Meia-Sombra / Sombra Profunda Fria)
                half ndotl = dot(normalWS, mainLight.direction) * mainLight.shadowAttenuation;

                half3 litColor;
                if (ndotl > 0.42h)
                    litColor = baseColor * mainLight.color * _HighlightBoost;
                else if (ndotl > 0.08h)
                    litColor = baseColor * lerp(_ShadowTint.rgb, mainLight.color, 0.65h) * _MidToneStrength;
                else
                    litColor = baseColor * _ShadowTint.rgb;

                // Luzes Adicionais (PointLights de Tochas, ManaCrystal, Monólitos e Cajado) — suporte completo URP / Forward+!
                half3 addLightSum = half3(0.0h, 0.0h, 0.0h);
                #if defined(_ADDITIONAL_LIGHTS) || defined(_FORWARD_PLUS)
                {
                    InputData inputData = (InputData)0;
                    inputData.positionWS = IN.positionWS;
                    inputData.normalWS = normalWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                    uint pixelLightCount = GetAdditionalLightsCount();
                    half nightLightBoost = 1.0h + (half)_NightGlowFactor * 0.85h;

                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light addLight = GetAdditionalLight(lightIndex, IN.positionWS);
                        half addNdotL = saturate(dot(normalWS, addLight.direction));
                        // Quantização toon suave para luzes pontuais mantendo o visual anime!
                        half toonAtten = smoothstep(0.02h, 0.25h, addLight.distanceAttenuation * addLight.shadowAttenuation);
                        half toonBand = lerp(0.45h, 1.0h, smoothstep(0.10h, 0.55h, addNdotL));
                        addLightSum += addLight.color * (addLight.distanceAttenuation * toonBand * toonAtten * nightLightBoost);
                    LIGHT_LOOP_END
                }
                #endif

                litColor += baseColor * addLightSum;

                // Aplica Ambient Occlusion nos cantos (VertexColor.a)
                half aoFactor = lerp(0.50h, 1.0h, ao);
                litColor *= aoFactor;

                // Contorno de Nanquim por face (UV 0..1) com fwidth + atenuação por distância
                float2 edgeDist = min(IN.uv, 1.0 - IN.uv);
                float2 fw = max(fwidth(IN.uv), 0.0005);
                float2 lineMask2 = 1.0 - smoothstep(_OutlineWidth - fw, _OutlineWidth + fw, edgeDist);
                float edgeMask = max(lineMask2.x, lineMask2.y);

                float camDist = distance(_WorldSpaceCameraPos, IN.positionWS);
                float distFade = 1.0 - smoothstep(_OutlineFadeStart, _OutlineFadeEnd, camDist);
                float inkStrength = edgeMask * distFade * 0.78;

                // Emissão suave aditiva para blocos mágicos, amplificada à noite via _NightGlowFactor global!
                half nightBoost = 1.0h + (half)_NightGlowFactor * 1.45h;
                half3 glowLit = litColor + baseColor * (_EmissionStrength * nightBoost * isEmissive);
                half3 finalCol = lerp(glowLit, _OutlineColor.rgb, (half)inkStrength);

                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowPassVertex(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);
                posWS = ApplyShadowBias(posWS, normWS, _LightDirection);
                OUT.positionCS = TransformWorldToHClip(posWS);
                return OUT;
            }

            half4 ShadowPassFragment(Varyings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthOnlyVertex(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 DepthOnlyFragment(Varyings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
