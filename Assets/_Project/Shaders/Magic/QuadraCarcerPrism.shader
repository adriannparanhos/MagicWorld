Shader "Custom/MagicWorld/QuadraCarcerPrism"
{
    Properties
    {
        _BaseColor ("Base Element Color", Color) = (0.15, 0.72, 1.0, 0.85)
        [HDR] _GlowColor ("Rune / Rim HDR Glow", Color) = (0.45, 1.45, 2.20, 1.0)
        _Solidness ("0=CrystalEnergy, 1=ObsidianStone", Range(0, 1)) = 0.25
        _Reveal ("Vertical Reveal (0..1)", Range(0, 1)) = 1.0
        _HitFlash ("Impact Flash (0..1)", Range(0, 1)) = 0.0
        _Dissolve ("Dissolve (0..1)", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+15"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "CarcerPrismForward"
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 posOS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 viewDirWS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _GlowColor;
                float _Solidness;
                float _Reveal;
                float _HitFlash;
                float _Dissolve;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.345);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.uv = IN.uv;
                OUT.posOS = IN.positionOS.xyz;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN, half facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float hNorm = saturate(IN.posOS.y / 2.45);
                float revealEdge = 0.0;
                if (_Reveal < 0.999)
                {
                    float rCut = _Reveal * 1.08;
                    clip(rCut - hNorm);
                    revealEdge = smoothstep(rCut - 0.14, rCut, hNorm);
                }

                float n = Noise2D(IN.posOS.xz * 4.5 + IN.posOS.y * 2.2);
                float dissEdge = 0.0;
                if (_Dissolve > 0.001)
                {
                    float dCut = _Dissolve * 1.06;
                    clip(n - dCut);
                    dissEdge = smoothstep(dCut + 0.15, dCut, n);
                }

                float3 nWS = normalize(IN.normalWS) * (facing >= 0 ? 1.0 : -1.0);
                float3 vWS = normalize(IN.viewDirWS);
                float ndv = saturate(dot(nWS, vWS));
                float fresnel = pow(1.0 - ndv, 2.2);

                Light mainLight = GetMainLight();
                float ndl = saturate(dot(nWS, mainLight.direction) * 0.55 + 0.45);
                float3 hDir = normalize(mainLight.direction + vWS);
                float spec = pow(saturate(dot(nWS, hDir)), 24.0);

                // Flowing vertical containment pulse along every prison bar
                float veinWave = 0.5 + 0.5 * sin(IN.posOS.y * 7.5 - _Time.y * 4.5 + n * 4.0);
                float vein = pow(veinWave, 3.5);

                half3 litBase = _BaseColor.rgb * (0.48 + 0.65 * ndl) + _GlowColor.rgb * (spec * 0.45);
                half3 glowTerm = _GlowColor.rgb * (fresnel * lerp(1.35, 0.72, _Solidness) + vein * 0.55 + (revealEdge + dissEdge) * 2.1);

                half3 col = litBase + glowTerm;
                col = lerp(col, half3(2.8, 2.9, 3.2), _HitFlash * 0.85);

                float alpha = saturate(lerp(0.58 + fresnel * 0.38, 0.96, _Solidness) + _HitFlash * 0.35);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
