Shader "MagicWorld/AnimeVfxMaster"
{
    Properties
    {
        [Header(Colors and HDR Clamp)]
        [HDR] _CoreColor ("Core HDR Color", Color) = (1.0, 0.96, 0.85, 1.0)
        [HDR] _RimColor ("Rim HDR Color", Color) = (1.0, 0.78, 0.25, 1.0)
        _Alpha ("Master Alpha", Range(0, 1)) = 0.92
        _HdrClamp ("Safe HDR Clamp", Range(0.5, 2.5)) = 2.15

        [Header(Dual Procedural Noise Scroll)]
        _ScrollSpeed ("Scroll Speed (XY=Layer1, ZW=Layer2)", Vector) = (0.35, -2.8, -0.55, -4.2)
        _NoiseTiling ("Noise Tiling (XY=Layer1, ZW=Layer2)", Vector) = (1.0, 0.55, 1.85, 0.35)
        _NoiseScale ("Noise Scale", Float) = 5.5

        [Header(Anime Erosion Dissolve)]
        _Erosion ("Erosion (0=Solid, 1=Dissolved)", Range(0, 1)) = 0.0
        _ErosionSoftness ("Erosion Edge Softness", Range(0.01, 0.25)) = 0.065
        _Sharpness ("Cut Sharpness (Higher = Harder Anime Edge)", Range(0.5, 8.0)) = 1.0
        _DarkMode ("Dark Ribbon Mode (No Bright Boost)", Range(0, 1)) = 0.0

        [Header(Fresnel and UV Edge Fade)]
        _FresnelPower ("Fresnel Power", Range(0.5, 8.0)) = 2.4
        _FresnelIntensity ("Fresnel Intensity", Range(0, 3.0)) = 1.35
        _CenterAlpha ("Center Alpha", Range(0, 1)) = 0.78
        _EdgeFade ("UV V-Edge Fade (0 and 1)", Range(0, 0.45)) = 0.14

        [Header(Blend Mode)]
        [Enum(Additive, 0, AlphaBlend, 1)] _BlendMode ("Blend Mode Preset", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "AnimeVfxMasterForward"
            Blend [_SrcBlend] [_DstBlend]
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                // xy = UV, z = Custom1.x do ParticleSystem (0 para MeshRenderer/LineRenderer)
                float3 uvCustom   : TEXCOORD0;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 uvCustom   : TEXCOORD0;
                float3 worldPos   : TEXCOORD1;
                float3 worldNorm  : TEXCOORD2;
                half4  vertColor  : COLOR;
                float  fogFactor  : TEXCOORD3;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float4 _RimColor;
                float4 _ScrollSpeed;
                float4 _NoiseTiling;
                float  _Alpha;
                float  _HdrClamp;
                float  _NoiseScale;
                float  _Erosion;
                float  _ErosionSoftness;
                float  _Sharpness;
                float  _DarkMode;
                float  _FresnelPower;
                float  _FresnelIntensity;
                float  _CenterAlpha;
                float  _EdgeFade;
                float  _BlendMode;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.53);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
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

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.worldPos   = posInputs.positionWS;
                OUT.worldNorm  = normalize(normInputs.normalWS);
                OUT.uvCustom   = IN.uvCustom;
                OUT.vertColor  = IN.color;
                OUT.fogFactor  = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                float2 uv = IN.uvCustom.xy;
                float customErosion = saturate(IN.uvCustom.z);
                float totalErosion = saturate(_Erosion + customErosion);

                // Dual-layer procedural scrolling energy noise (com _NoiseTiling para fitas rasgadas em esferas)
                float2 uv1 = uv * (_NoiseScale * _NoiseTiling.xy) + _ScrollSpeed.xy * _Time.y;
                float2 uv2 = uv * (_NoiseScale * _NoiseTiling.zw) + _ScrollSpeed.zw * _Time.y;
                float n1 = valueNoise(uv1);
                float n2 = valueNoise(uv2);
                float energy = saturate(n1 * 0.62 + n2 * 0.58);

                // Recorte duro estilo anime (Erosion) com nitidez controlada por _Sharpness
                float soft = max(0.005, _ErosionSoftness / max(0.5, _Sharpness));
                float erosionMask = smoothstep(totalErosion - soft, totalErosion + soft, energy);
                float cutEdgeGlow = smoothstep(totalErosion, totalErosion + soft * 2.2, energy)
                                  - smoothstep(totalErosion + soft * 2.2, totalErosion + soft * 4.5, energy);

                // Fresnel nas bordas (suporta frente e verso)
                float3 N = normalize(IN.worldNorm) * (isFrontFace ? 1.0 : -1.0);
                float3 V = normalize(GetWorldSpaceViewDir(IN.worldPos));
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);

                // Suavização nas pontas da UV (V = 0 e V = 1)
                float fadeBot = _EdgeFade > 0.001 ? smoothstep(0.0, _EdgeFade, uv.y) : 1.0;
                float fadeTop = _EdgeFade > 0.001 ? smoothstep(0.0, _EdgeFade, 1.0 - uv.y) : 1.0;
                float edgeMask = fadeBot * fadeTop;

                // Cor: modo energia brilhante vs modo fitas escuras (AlphaBlend sem boost HDR)
                float rimFactor = saturate(fresnel * _FresnelIntensity + (1.0 - energy) * 0.35);
                float3 energyCol = lerp(_CoreColor.rgb, _RimColor.rgb, rimFactor);
                energyCol += _CoreColor.rgb * (cutEdgeGlow * 0.95);
                energyCol *= (0.75 + energy * 0.55);

                float3 darkCol = lerp(_CoreColor.rgb, _RimColor.rgb, saturate(fresnel * 0.85 + cutEdgeGlow * 0.65));
                float3 col = lerp(energyCol, darkCol, saturate(_DarkMode)) * IN.vertColor.rgb;

                // Clamp HDR seguro para Bloom vibrante sem estourar a tela para branco
                float maxC = max(max(col.r, col.g), col.b);
                if (maxC > _HdrClamp)
                    col *= (_HdrClamp / maxC);

                float spatialAlpha = saturate(lerp(_CenterAlpha, 1.0, saturate(fresnel * _FresnelIntensity)));
                float finalAlpha = saturate(spatialAlpha * erosionMask * edgeMask * _Alpha * IN.vertColor.a);

                col = MixFog(col, IN.fogFactor);
                return half4(col, finalAlpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
