Shader "MagicWorld/CharacterAnimeToon"
{
    Properties
    {
        _BaseMap ("Albedo Texture (Optional)", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _ShadowTint ("Shadow Tint", Color) = (0.42, 0.44, 0.66, 1)
        _SpecColor ("Anime Specular Color", Color) = (1.0, 0.98, 0.94, 1)
        _SpecStrength ("Specular Strength", Range(0.0, 1.5)) = 0.18
        _SpecPower ("Specular Shininess", Range(4.0, 64.0)) = 22.0
        _RimColor ("Rim Light Color", Color) = (1.0, 0.96, 0.88, 1)
        _RimPower ("Rim Power", Range(1.5, 8.0)) = 3.2
        _RimStrength ("Rim Strength", Range(0.0, 1.5)) = 0.55
        _OutlineColor ("Outline Color", Color) = (0.10, 0.08, 0.16, 1)
        _OutlineThickness ("Outline Thickness", Range(0.0, 0.04)) = 0.0045
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        // Pass 1: Smooth Stylized Anime Cel-Shading + Specular Band + Additional Lights + Rim Light
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadowTint;
                half4 _SpecColor;
                half  _SpecStrength;
                half  _SpecPower;
                half4 _RimColor;
                half  _RimPower;
                half  _RimStrength;
                half4 _OutlineColor;
                float _OutlineThickness;
                half4 _EmissionColor;
            CBUFFER_END

            float _NightGlowFactor;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 normalWS = normalize(IN.normalWS);
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half3 texCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb;
                half3 albedo = texCol * _BaseColor.rgb;

                // Soft-stepped 3-band anime cel ramp (Genshin/Frieren smooth shadow transition)
                half rawNdotL = dot(normalWS, mainLight.direction) * mainLight.shadowAttenuation;
                half bandMid = smoothstep(-0.08h, 0.14h, rawNdotL);
                half bandLit = smoothstep(0.28h, 0.44h, rawNdotL);

                half3 shadowCol = albedo * _ShadowTint.rgb;
                half3 midCol = albedo * lerp(_ShadowTint.rgb, mainLight.color, 0.68h) * 0.90h;
                half3 highCol = albedo * mainLight.color * 1.12h;
                half3 litCol = lerp(shadowCol, midCol, bandMid);
                litCol = lerp(litCol, highCol, bandLit);

                // Subtle sky ambient fill so shadows never turn muddy
                litCol += albedo * SampleSH(normalWS) * 0.22h;

                // Stylized anime specular highlight band (hair / gold / boots)
                half3 halfDir = normalize(mainLight.direction + viewDirWS);
                half ndoth = saturate(dot(normalWS, halfDir));
                half specBand = smoothstep(0.45h, 0.58h, pow(ndoth, _SpecPower)) * bandMid * _SpecStrength;
                litCol += _SpecColor.rgb * mainLight.color * specBand;

                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                {
                    InputData inputData = (InputData)0;
                    inputData.positionWS = IN.positionWS;
                    inputData.normalWS = normalWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                    uint pixelLightCount = GetAdditionalLightsCount();
                    half nightLightBoost = 1.0h + (half)_NightGlowFactor * 0.85h;
                    half3 addSum = half3(0.0h, 0.0h, 0.0h);

                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light addLight = GetAdditionalLight(lightIndex, IN.positionWS);
                        half addNdotL = saturate(dot(normalWS, addLight.direction));
                        half toonBand = lerp(0.45h, 1.0h, smoothstep(0.10h, 0.55h, addNdotL));
                        addSum += addLight.color * (addLight.distanceAttenuation * addLight.shadowAttenuation * toonBand * nightLightBoost);
                    LIGHT_LOOP_END

                    litCol += albedo * addSum;
                }
                #endif

                // Crisp anime rim light
                half ndotv = saturate(dot(normalWS, viewDirWS));
                half rimRaw = pow(1.0h - ndotv, _RimPower);
                half sunMask = saturate(dot(normalWS, mainLight.direction) * 0.5h + 0.5h);
                half rim = smoothstep(0.28h, 0.45h, rimRaw * sunMask) * _RimStrength;

                half nightEmissBoost = 1.0h + (half)_NightGlowFactor * 0.65h;
                half3 finalCol = litCol + _RimColor.rgb * rim + _EmissionColor.rgb * nightEmissBoost;

                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0h);
            }
            ENDHLSL
        }

        // Pass 2: Fine Stylized Inverted-Hull Outline
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadowTint;
                half4 _SpecColor;
                half  _SpecStrength;
                half  _SpecPower;
                half4 _RimColor;
                half  _RimPower;
                half  _RimStrength;
                half4 _OutlineColor;
                float _OutlineThickness;
                half4 _EmissionColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float  fogFactor  : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                posWS += normWS * _OutlineThickness;

                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half3 col = MixFog(_OutlineColor.rgb, IN.fogFactor);
                return half4(col, 1.0h);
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
