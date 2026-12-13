Shader "MagicWorld/ArcaneVfxScroll"
{
    Properties
    {
        [HDR] _BaseColor ("Base HDR Color", Color) = (0.3, 0.85, 1.0, 1.0)
        [HDR] _RimColor ("Rim HDR Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _Alpha ("Master Alpha", Range(0, 1)) = 0.85
        _HdrClamp ("Max HDR Luminance Clamp", Range(0.5, 2.6)) = 2.1

        [Header(UV Energy Scroll)]
        _ScrollSpeedX ("Scroll Speed X", Float) = 0.4
        _ScrollSpeedY ("Scroll Speed Y", Float) = -2.4
        _NoiseScale ("Noise Scale", Float) = 6.0
        _NoiseContrast ("Noise Contrast", Range(0.2, 3.0)) = 1.45
        _StreakIntensity ("Energy Streak Intensity", Range(0, 1)) = 0.65

        [Header(Fresnel and Rim)]
        _FresnelPower ("Fresnel Power", Range(0.5, 8.0)) = 2.6
        _FresnelIntensity ("Fresnel Intensity", Range(0, 3.0)) = 1.25
        _CenterAlpha ("Center Alpha (0=Hollow Dome, 1=Full)", Range(0, 1)) = 0.65

        [Header(Soft UV Edge Fade)]
        _EdgeFadeBottom ("Bottom V Fade", Range(0, 0.45)) = 0.14
        _EdgeFadeTop ("Top V Fade", Range(0, 0.45)) = 0.14

        [Header(Blending)]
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
            Name "ArcaneVfxScrollPass"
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
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 worldPos   : TEXCOORD1;
                float3 worldNorm  : TEXCOORD2;
                half4  vertColor  : COLOR;
                float  fogFactor  : TEXCOORD3;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _RimColor;
                float  _Alpha;
                float  _HdrClamp;
                float  _ScrollSpeedX;
                float  _ScrollSpeedY;
                float  _NoiseScale;
                float  _NoiseContrast;
                float  _StreakIntensity;
                float  _FresnelPower;
                float  _FresnelIntensity;
                float  _CenterAlpha;
                float  _EdgeFadeBottom;
                float  _EdgeFadeTop;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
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

            float fbmNoise(float2 p)
            {
                float v = 0.0;
                v += 0.65 * valueNoise(p);
                v += 0.35 * valueNoise(p * 2.13 + float2(13.7, 7.1));
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.worldPos   = posInputs.positionWS;
                OUT.worldNorm  = normalize(normInputs.normalWS);
                OUT.uv         = IN.uv;
                OUT.vertColor  = IN.color;
                OUT.fogFactor  = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                float3 N = normalize(IN.worldNorm) * (isFrontFace ? 1.0 : -1.0);
                float3 V = normalize(GetWorldSpaceViewDir(IN.worldPos));

                // Fresnel / Rim (essencial para domo Orbis transparente no centro e brilhante nas bordas)
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);

                // Scroll contínuo de energia nas UVs (0..1)
                float2 scrollUV = IN.uv * float2(_NoiseScale, _NoiseScale * 0.55)
                                + float2(_ScrollSpeedX, _ScrollSpeedY) * _Time.y;
                float n1 = fbmNoise(scrollUV);
                float n2 = valueNoise(IN.uv * float2(_NoiseScale * 1.8, _NoiseScale * 0.35)
                                    + float2(-_ScrollSpeedX * 0.6, _ScrollSpeedY * 1.55) * _Time.y);
                float energy = saturate(pow(lerp(n1, n1 * 0.55 + n2 * 0.65, _StreakIntensity), _NoiseContrast) * 1.45);

                // Fade suave nas pontas da UV (V = 0 e V = 1)
                float fadeBot = _EdgeFadeBottom > 0.001 ? smoothstep(0.0, _EdgeFadeBottom, IN.uv.y) : 1.0;
                float fadeTop = _EdgeFadeTop > 0.001 ? smoothstep(0.0, _EdgeFadeTop, 1.0 - IN.uv.y) : 1.0;
                float edgeMask = fadeBot * fadeTop;

                // Combina cor base + rim com clamp seguro de HDR
                float3 col = lerp(_BaseColor.rgb, _RimColor.rgb, saturate(fresnel * 0.85 + energy * 0.25));
                col *= (0.65 + energy * 0.65 + fresnel * _FresnelIntensity);
                col *= IN.vertColor.rgb;

                float maxChan = max(max(col.r, col.g), col.b);
                if (maxChan > _HdrClamp)
                    col *= (_HdrClamp / maxChan);

                // Alpha: combina _CenterAlpha com Fresnel nas bordas e fade suave nas pontas
                float spatialAlpha = saturate(lerp(_CenterAlpha, 1.0, saturate(fresnel * _FresnelIntensity)));
                float energyAlpha = lerp(0.55, 1.0, energy);
                float finalAlpha = saturate(spatialAlpha * energyAlpha * edgeMask * _Alpha * _BaseColor.a * IN.vertColor.a);

                col = MixFog(col, IN.fogFactor);
                return half4(col, finalAlpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
