Shader "Custom/MagicWorld/DysonContainmentArmor"
{
    Properties
    {
        _ArmorColor ("Dark Obsidian Armor", Color) = (0.06, 0.08, 0.14, 1.0)
        _GoldTrimColor ("Metallic Gold Trim", Color) = (0.86, 0.68, 0.28, 1.0)
        [HDR] _EdgeGlowColor ("Trapped Star Edge Glow", Color) = (0.48, 0.92, 1.0, 1.0)
        [HDR] _OverloadColor ("Overload Crack Glow", Color) = (1.6, 1.9, 2.4, 1.0)
        _OverloadPhase ("Overload Phase (0..1)", Range(0, 1)) = 0.0
        _Dissolve ("Ember Dissolve (0..1)", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest+10"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "DysonArmorForward"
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
                half4 _ArmorColor;
                half4 _GoldTrimColor;
                half4 _EdgeGlowColor;
                half4 _OverloadColor;
                float _OverloadPhase;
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

            float Fbm2D(float2 p)
            {
                float v = 0.0;
                float a = 0.55;
                for (int k = 0; k < 3; k++)
                {
                    v += a * Noise2D(p);
                    p = p * 2.15 + float2(2.3, -1.7);
                    a *= 0.48;
                }
                return v;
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

                float2 nCoord = IN.posOS.xy * 6.5 + IN.posOS.z * 3.2;
                float n = Fbm2D(nCoord);

                // Dissolve em brasas incandescentes após a explosão das placas!
                float burnEdge = 0.0;
                if (_Dissolve > 0.001)
                {
                    float cutoff = _Dissolve * 1.08;
                    clip(n - cutoff);
                    burnEdge = smoothstep(cutoff + 0.14, cutoff, n);
                }

                float3 nWS = normalize(IN.normalWS) * (facing >= 0 ? 1.0 : -1.0);
                float3 vWS = normalize(IN.viewDirWS);
                float ndv = saturate(dot(nWS, vWS));
                float fresnel = pow(1.0 - ndv, 2.6);

                Light mainLight = GetMainLight();
                float ndl = saturate(dot(nWS, mainLight.direction) * 0.55 + 0.45);
                float3 hDir = normalize(mainLight.direction + vWS);
                float spec = pow(saturate(dot(nWS, hDir)), 28.0);

                // Filete dourado estilizado no contorno chanfrado (uv.x ~ 0.58..0.82)
                float goldBand = smoothstep(0.54, 0.64, IN.uv.x) * smoothstep(0.86, 0.76, IN.uv.x);
                // Borda superaquecida e face interna virada para a estrela (uv.x > 0.84)
                float edgeHeat = smoothstep(0.78, 0.98, IN.uv.x);

                // Rachaduras de sobrecarga correndo pela armadura conforme _OverloadPhase sobe!
                float crackNoise = 1.0 - abs(Fbm2D(nCoord * 1.45 + float2(0.0, _Time.y * 0.6)) * 2.0 - 1.0);
                float cracks = pow(saturate(crackNoise), 5.5) * (0.25 + _OverloadPhase * 1.85);

                half3 baseMat = lerp(_ArmorColor.rgb, _GoldTrimColor.rgb, goldBand * 0.85);
                half3 litArmor = baseMat * (0.42 + 0.72 * ndl) + _GoldTrimColor.rgb * (spec * (0.35 + goldBand * 0.85));

                float pulse = 0.88 + 0.16 * sin(_Time.y * (5.0 + _OverloadPhase * 16.0));
                half3 starGlow = lerp(_EdgeGlowColor.rgb, _OverloadColor.rgb, _OverloadPhase * 0.75);

                half3 emission = starGlow * (edgeHeat * (1.25 + _OverloadPhase * 1.9) * pulse);
                emission += starGlow * (cracks * 1.45);
                emission += _EdgeGlowColor.rgb * (fresnel * (0.35 + _OverloadPhase * 0.85));
                emission += _OverloadColor.rgb * (burnEdge * 2.8);

                return half4(litArmor + emission, 1.0);
            }
            ENDHLSL
        }
    }
}
