Shader "Custom/MagicWorld/QuadraVallumShield"
{
    Properties
    {
        _BaseColor ("Wall Element Color", Color) = (0.18, 0.78, 1.0, 0.82)
        [HDR] _GlowColor ("Arcane Lattice Glow", Color) = (0.55, 1.65, 2.40, 1.0)
        _Solidness ("0=AegisBarrier, 1=FortressStone", Range(0, 1)) = 0.35
        _Reveal ("Rise Reveal (0..1)", Range(0, 1)) = 1.0
        _HitFlash ("Block Impact Flash (0..1)", Range(0, 1)) = 0.0
        _Dissolve ("Dissolve (0..1)", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+16"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VallumAegisForward"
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

            // Procedural hexagonal arcane shield grid
            float HexLattice(float2 uv)
            {
                uv *= float2(11.0, 6.5);
                float2 r = float2(1.0, 1.7320508);
                float2 h = r * 0.5;
                float2 a = fmod(abs(uv), r) - h;
                float2 b = fmod(abs(uv - h), r) - h;
                float2 gv = dot(a, a) < dot(b, b) ? a : b;
                float d = max(dot(abs(gv), normalize(r)), abs(gv.x));
                return smoothstep(0.41, 0.49, d);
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

                float revealEdge = 0.0;
                if (_Reveal < 0.999)
                {
                    float rCut = _Reveal * 1.06;
                    clip(rCut - IN.uv.y);
                    revealEdge = smoothstep(rCut - 0.14, rCut, IN.uv.y);
                }

                float n = Noise2D(IN.uv * 8.0 + float2(0.0, _Time.y * 0.25));
                float dissEdge = 0.0;
                if (_Dissolve > 0.001)
                {
                    float dCut = _Dissolve * 1.08;
                    clip(n - dCut);
                    dissEdge = smoothstep(dCut + 0.15, dCut, n);
                }

                float3 nWS = normalize(IN.normalWS) * (facing >= 0 ? 1.0 : -1.0);
                float3 vWS = normalize(IN.viewDirWS);
                float ndv = saturate(dot(nWS, vWS));
                float fresnel = pow(1.0 - ndv, 2.0);

                Light mainLight = GetMainLight();
                float ndl = saturate(dot(nWS, mainLight.direction) * 0.55 + 0.45);

                // Hexagonal arcane shield grid + glowing crest & border outline
                float hex = HexLattice(IN.uv + float2(0.0, -_Time.y * 0.08));
                float borderFrame = smoothstep(0.06, 0.0, IN.uv.x) + smoothstep(0.94, 1.0, IN.uv.x)
                                  + smoothstep(0.08, 0.0, IN.uv.y) + smoothstep(0.90, 1.0, IN.uv.y);
                borderFrame = saturate(borderFrame);

                // Scanline pulse traveling upward
                float scan = pow(0.5 + 0.5 * sin(IN.uv.y * 10.0 - _Time.y * 3.8), 5.0);

                half3 litWall = _BaseColor.rgb * (0.45 + 0.62 * ndl);
                float latticeStrength = lerp(0.95, 0.35, _Solidness);
                half3 glow = _GlowColor.rgb * (hex * latticeStrength + borderFrame * 1.15 + fresnel * 0.85 + scan * 0.38 + (revealEdge + dissEdge) * 2.2);

                half3 col = litWall + glow;
                col = lerp(col, half3(2.6, 2.8, 3.2), _HitFlash * 0.80);

                float energyAlpha = saturate(0.36 + hex * 0.32 + borderFrame * 0.45 + fresnel * 0.30);
                float alpha = saturate(lerp(energyAlpha, 0.96, _Solidness) + _HitFlash * 0.35);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
