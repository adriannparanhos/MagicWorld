Shader "Custom/Environment/StylizedFoliage"
{
    Properties
    {
        _HighlightColor ("Highlight Leaf Color", Color) = (0.773, 0.878, 0.231, 1) // #C5E03B
        _MidColor ("Mid Leaf Color", Color) = (0.310, 0.639, 0.212, 1)             // #4FA336
        _ShadowColor ("Shadow Leaf Color", Color) = (0.133, 0.322, 0.290, 1)       // #22524A
        _WindSpeed ("Wind Speed", Float) = 1.8
        _WindStrength ("Wind Strength", Float) = 0.09
        _LeafNoiseScale ("Leaf Edge Noise Scale", Float) = 5.5
        _AlphaCutoff ("Alpha Cutoff", Range(0.0, 0.5)) = 0.18
        _BurnAmount ("Burn Amount", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        Cull Off

        Pass
        {
            Name "ForwardLitFoliage"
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
                half4 _HighlightColor;
                half4 _MidColor;
                half4 _ShadowColor;
                float _WindSpeed;
                float _WindStrength;
                float _LeafNoiseScale;
                half _AlphaCutoff;
                half _BurnAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS     : SV_POSITION;
                float3 positionWS     : TEXCOORD0;
                float3 sphereNormalWS : TEXCOORD1;
                float3 positionOS     : TEXCOORD2;
                float  fogFactor      : TEXCOORD3;
            };

            float hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float noise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = hash31(i + float3(0,0,0));
                float n100 = hash31(i + float3(1,0,0));
                float n010 = hash31(i + float3(0,1,0));
                float n110 = hash31(i + float3(1,1,0));
                float n001 = hash31(i + float3(0,0,1));
                float n101 = hash31(i + float3(1,0,1));
                float n011 = hash31(i + float3(0,1,1));
                float n111 = hash31(i + float3(1,1,1));
                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);

                // Balanço sutil de vento nos vértices da copa
                float phase = posWS.x * 0.7 + posWS.z * 0.6 + _Time.y * _WindSpeed;
                posWS.x += sin(phase) * _WindStrength;
                posWS.z += cos(phase * 0.85) * (_WindStrength * 0.7);

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                // Normal esférica suavizada (direção do centro da copa para fora)
                OUT.sphereNormalWS = TransformObjectToWorldNormal(normalize(IN.normalOS));
                OUT.positionOS = IN.positionOS.xyz;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Recorte suave orgânico de folha (Alpha Clipping procedural)
                float leafNoise = noise3D(IN.positionOS * _LeafNoiseScale);
                float3 nWS = normalize(IN.sphereNormalWS);
                float3 viewDir = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float fresnelEdge = 1.0 - saturate(abs(dot(nWS, viewDir)));
                float edgeClip = leafNoise - fresnelEdge * 0.35;
                clip(edgeClip - _AlphaCutoff);

                // Iluminação estilizada em 3 tons Ghibli/BotW guiada pela luz direcional
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndotl = dot(nWS, mainLight.direction) * 0.5 + 0.5;
                half litTerm = saturate(ndotl * lerp(0.55, 1.0, mainLight.shadowAttenuation) + (leafNoise - 0.5) * 0.14);

                half3 leafCol = lerp(_ShadowColor.rgb, _MidColor.rgb, smoothstep(0.22, 0.55, litTerm));
                leafCol = lerp(leafCol, _HighlightColor.rgb, smoothstep(0.60, 0.86, litTerm));

                // Estado Burning (_BurnAmount 0..1): carvão + bordas incandescentes HDR pulsantes
                if (_BurnAmount > 0.01)
                {
                    half flicker = 0.80 + 0.20 * sin(_Time.y * 16.0 + IN.positionWS.x * 4.0);
                    half3 charCol = half3(0.10, 0.06, 0.04);
                    half emberEdge = smoothstep(0.32, 0.72, leafNoise + fresnelEdge * 0.45);
                    half3 emberCol = half3(2.4, 0.72, 0.12) * flicker;
                    half3 burnedCol = lerp(charCol, emberCol, emberEdge);
                    leafCol = lerp(leafCol, burnedCol, saturate(_BurnAmount));
                }

                leafCol = MixFog(leafCol, IN.fogFactor);
                return half4(leafCol, 1.0);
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
    }
    Fallback "Universal Render Pipeline/Lit"
}
