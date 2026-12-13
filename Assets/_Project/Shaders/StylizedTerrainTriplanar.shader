Shader "MagicWorld/StylizedTerrainTriplanar"
{
    Properties
    {
        [Header(Grass and Moss Top)]
        _GrassColorA ("Grass Primary Color", Color) = (0.28, 0.72, 0.34, 1.0)
        _GrassColorB ("Grass Variation Color", Color) = (0.42, 0.80, 0.36, 1.0)
        _SlopeThreshold ("Grass Slope Threshold (normal.y)", Range(0.4, 0.85)) = 0.65
        _SlopeBlend ("Slope Transition Width", Range(0.01, 0.25)) = 0.08

        [Header(Rock Slopes and Cliffs)]
        _RockColorA ("Rock Primary Color", Color) = (0.46, 0.44, 0.42, 1.0)
        _RockColorB ("Rock Strata / Dark Color", Color) = (0.33, 0.30, 0.29, 1.0)
        _DirtTint ("Crater / Lower Dirt Tint", Color) = (0.44, 0.34, 0.24, 1.0)

        [Header(World Procedural Noise)]
        _NoiseScale ("World Noise Scale", Float) = 0.14
        _RockStrataScale ("Rock Strata Y Scale", Float) = 0.45

        [Header(Anime Cel Shading)]
        _ShadowTint ("Cool Shadow Tint", Color) = (0.34, 0.36, 0.56, 1.0)
        _MidBandThreshold ("Mid Band NdotL", Range(-0.2, 0.6)) = 0.18
        _LitBandThreshold ("Lit Band NdotL", Range(0.2, 0.9)) = 0.55
        _BandSmoothness ("Band Softness", Range(0.01, 0.2)) = 0.045
        _RimIntensity ("Subtle Rim Highlight", Range(0, 0.5)) = 0.14
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float  fogFactor   : TEXCOORD2;
                float4 shadowCoord : TEXCOORD3;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _GrassColorA;
                float4 _GrassColorB;
                float  _SlopeThreshold;
                float  _SlopeBlend;
                float4 _RockColorA;
                float4 _RockColorB;
                float4 _DirtTint;
                float  _NoiseScale;
                float  _RockStrataScale;
                float4 _ShadowTint;
                float  _MidBandThreshold;
                float  _LitBandThreshold;
                float  _BandSmoothness;
                float  _RimIntensity;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.53);
                return frac(p.x * p.y);
            }

            float valueNoise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float triplanarNoise(float3 posWS, float3 normWS, float scale)
            {
                float3 blend = abs(normWS);
                blend = pow(blend, 3.0);
                blend /= max(0.0001, blend.x + blend.y + blend.z);

                float nx = valueNoise2D(posWS.zy * scale);
                float ny = valueNoise2D(posWS.xz * scale);
                float nz = valueNoise2D(posWS.xy * scale);
                return nx * blend.x + ny * blend.y + nz * blend.z;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS  = posInputs.positionCS;
                OUT.positionWS  = posInputs.positionWS;
                OUT.normalWS    = normalize(normInputs.normalWS);
                OUT.fogFactor   = ComputeFogFactor(posInputs.positionCS.z);
                OUT.shadowCoord = GetShadowCoord(posInputs);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // Ruído triplanar no espaço do mundo (sem UV)
                float macroNoise = triplanarNoise(IN.positionWS, N, _NoiseScale);
                float detailNoise = triplanarNoise(IN.positionWS + float3(17.3, 9.1, 23.7), N, _NoiseScale * 2.6);
                float combinedNoise = saturate(macroNoise * 0.65 + detailNoise * 0.35);

                // Topo: grama/musgo estilizado vibrante
                float3 grassCol = lerp(_GrassColorA.rgb, _GrassColorB.rgb, combinedNoise);

                // Encostas e paredes: rocha cinza-terrosa com estratos horizontais sutis
                float strata = valueNoise2D(float2(IN.positionWS.y * _RockStrataScale, (IN.positionWS.x + IN.positionWS.z) * 0.05));
                float3 rockCol = lerp(_RockColorB.rgb, _RockColorA.rgb, saturate(combinedNoise * 0.6 + strata * 0.4));

                // Leve tom terroso em crateras/alturas mais baixas
                float lowFactor = saturate(1.0 - (IN.positionWS.y - 2.0) / 7.0);
                rockCol = lerp(rockCol, _DirtTint.rgb, lowFactor * 0.35);

                // Mistura por inclinação: normal.y > 0.65 = grama, <= 0.65 = rocha
                float grassMask = smoothstep(_SlopeThreshold - _SlopeBlend, _SlopeThreshold + _SlopeBlend, N.y);
                float3 albedo = lerp(rockCol, grassCol, grassMask);

                // Iluminação principal URP + sombras reais + Cel Shading em 3 bandas suaves
                Light mainLight = GetMainLight(IN.shadowCoord);
                float ndotl = dot(N, mainLight.direction);
                float litVal = ndotl * mainLight.shadowAttenuation;

                float bandMid = smoothstep(_MidBandThreshold - _BandSmoothness, _MidBandThreshold + _BandSmoothness, litVal);
                float bandHigh = smoothstep(_LitBandThreshold - _BandSmoothness, _LitBandThreshold + _BandSmoothness, litVal);

                float3 deepShadow = albedo * _ShadowTint.rgb;
                float3 midTone = lerp(deepShadow, albedo * 0.88, 0.68);
                float3 litTone = albedo * mainLight.color * 1.06;

                float3 shaded = lerp(deepShadow, midTone, bandMid);
                shaded = lerp(shaded, litTone, bandHigh);

                // Luz ambiente suave + rim sutil estilo anime
                float3 ambient = SampleSH(N) * albedo * 0.35;
                float rim = pow(1.0 - saturate(dot(N, V)), 3.2) * _RimIntensity * saturate(N.y * 0.5 + 0.5);
                float3 finalCol = shaded + ambient + mainLight.color * rim;

                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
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
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - posWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, lightDir));
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_TARGET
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
            Cull Back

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

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
