Shader "Custom/MagicWorld/BleachEclipseMoon"
{
    Properties
    {
        [HDR] _CoreColor ("Lunar Highland Color", Color) = (1.10, 1.14, 1.28, 1.0)
        [HDR] _CoronaColor ("Crescent Rim Glow HDR", Color) = (1.95, 0.30, 0.45, 1.0)
        _DarkTint ("Lunar Maria & Crater Shadow", Color) = (0.06, 0.02, 0.08, 1.0)
        _ScrollSpeed ("DriftX, SwirlY, CraterScaleZ, ModeW", Vector) = (0.14, 0.08, 5.4, 0.0)
        _Alpha ("Global Alpha", Range(0, 1)) = 1.0
        _Dissolve ("Slash Ash Dissolve", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "CrescentEclipseForward"
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
                float3 posOS : TEXCOORD3;
                float fogFactor : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _CoronaColor;
                half4 _DarkTint;
                float4 _ScrollSpeed; // x=drift, y=swirl, z=craterScale, w=mode (0=Textured 3D Lunar Crescent, 1=Dark Shadow Veil)
                half _Alpha;
                half _Dissolve;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float2 Hash22(float2 p)
            {
                float n = Hash21(p);
                return float2(n, Hash21(p + 19.17));
            }

            float VNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.55;
                for (int k = 0; k < 4; k++)
                {
                    v += a * VNoise(p);
                    p = p * 2.04 + float2(11.3, 5.7);
                    a *= 0.5;
                }
                return v;
            }

            // Crateras lunares reais (Voronoi com bacia afundada escura + anel de borda iluminado!)
            float2 LunarCraters(float2 p)
            {
                float2 g = floor(p);
                float2 f = frac(p);
                float minDist = 8.0;
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 lat = float2(x, y);
                        float2 rnd = Hash22(g + lat);
                        float2 diff = lat + rnd * 0.78 - f;
                        minDist = min(minDist, length(diff));
                    }
                }
                float basin = smoothstep(0.10, 0.42, minDist);
                float rim = smoothstep(0.32, 0.44, minDist) * (1.0 - smoothstep(0.44, 0.56, minDist));
                return float2(basin, rim);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = vpi.positionCS;
                OUT.uv = IN.uv;
                OUT.normalWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(vpi.positionWS);
                OUT.posOS = IN.positionOS.xyz;
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float t = _Time.y;
                float drift = _ScrollSpeed.x;
                float swirl = _ScrollSpeed.y;
                float scale = max(1.5, _ScrollSpeed.z);
                float mode = _ScrollSpeed.w;

                // Modo 1: Véu de Sombra Escura no lado apagado da lua (NUNCA bola branca!)
                if (mode > 0.5)
                {
                    float2 c = IN.uv * 2.0 - 1.0;
                    float r = length(c);
                    if (r > 1.0) discard;
                    float n = Fbm(c * 3.8 + float2(t * drift, -t * swirl));
                    float shadowDisc = (1.0 - smoothstep(0.58, 0.96, r)) * lerp(0.58, 1.0, n);
                    float faintRim = smoothstep(0.76, 0.90, r) * (1.0 - smoothstep(0.90, 1.0, r)) * n;
                    half3 col = _DarkTint.rgb + _CoronaColor.rgb * faintRim * 0.22;
                    float a = shadowDisc * (1.0 - _Dissolve) * _Alpha;
                    col = MixFog(col, IN.fogFactor);
                    return half4(col, a);
                }

                // Modo 0: Superfície Lunar Real com Crateras, Mares Escuros, Veios de Fumaça e Terminador!
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);
                float fresnel = pow(1.0 - abs(dot(nWS, vWS)), 2.4);

                // Coordenadas lunares na face da meia-lua
                float2 moonUv = IN.posOS.xy * scale * 0.62;
                float maria = Fbm(moonUv * 0.72 + float2(1.4, 2.8));              // Grandes mares lunares escuros
                float regolith = Fbm(moonUv * 2.85 + float2(7.1, 3.3));         // Textura rochosa fina da superfície
                float2 bigCraters = LunarCraters(moonUv * 1.15);
                float2 smallCraters = LunarCraters(moonUv * 3.10 + float2(4.2, 8.7));

                // Fumaça espiritual sombria deslizando lentamente sobre a face da lua
                float smokeVeil = Fbm(moonUv * 1.35 + float2(t * drift * 1.4, -t * swirl * 1.2));

                // Dissolve em cinzas espirituais no encerramento
                float dissolveNoise = Fbm(IN.posOS.xy * 3.6 + float2(3.1, 7.4));
                float cut = _Dissolve * 1.18;
                if (cut > 0.001 && dissolveNoise < cut - 0.14) discard;
                float burnEdge = cut > 0.001 ? smoothstep(cut - 0.14, cut + 0.02, dissolveNoise) : 1.0;
                float edgeFire = cut > 0.001 ? (1.0 - burnEdge) : 0.0;

                // Combinação de relevo lunar (alto contraste entre crateras/mares escuros e planaltos luminosos!)
                float mariaMask = smoothstep(0.32, 0.70, maria);
                float craterShade = lerp(0.42, 1.0, bigCraters.x) * lerp(0.68, 1.0, smallCraters.x);
                float craterRimHighlight = bigCraters.y * 0.45 + smallCraters.y * 0.28;

                // Terminador lunar suave: borda externa mais iluminada, lado côncavo mais sombreado
                float outerEdgeBias = saturate(length(IN.posOS.xy) * 0.92 - 0.22);
                float surfaceLuma = saturate((0.20 + mariaMask * 0.56 + regolith * 0.22) * craterShade + craterRimHighlight + outerEdgeBias * 0.22);
                surfaceLuma *= lerp(0.68, 1.08, smokeVeil);

                half3 lunarRock = lerp(_DarkTint.rgb, _CoreColor.rgb, surfaceLuma);
                // Sutil brilho especular / borda de coroa nas quinas da meia-lua (calibrado para NÃO chapar a textura!)
                half3 rimGlow = _CoronaColor.rgb * (fresnel * 0.85 + craterRimHighlight * 0.30);
                half3 finalCol = lunarRock + rimGlow + _CoronaColor.rgb * edgeFire * 2.5;

                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, _Alpha);
            }
            ENDHLSL
        }
    }
}
