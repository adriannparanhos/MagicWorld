Shader "Custom/MagicWorld/DoomSkyRift"
{
    Properties
    {
        [HDR] _IrisColor ("Abyssal Iris HDR", Color) = (2.9, 0.14, 0.22, 1.0)
        [HDR] _RimColor ("Rift Crack Glow HDR", Color) = (3.4, 0.18, 0.30, 1.0)
        _VoidColor ("Void Interior Color", Color) = (0.012, 0.004, 0.022, 1.0)
        _OpenAmount ("Eyelid Open Amount", Range(0, 1)) = 1.0
        _PulseIntensity ("Pulse & Climax Glow", Range(0, 4)) = 1.0
        _SlitWidth ("Slit Pupil Width", Range(0.02, 0.35)) = 0.085
        _Alpha ("Global Alpha", Range(0, 1)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+40"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "DoomSkyRiftForward"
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
                float3 posOS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _IrisColor;
                half4 _RimColor;
                half4 _VoidColor;
                half _OpenAmount;
                half _PulseIntensity;
                half _SlitWidth;
                half _Alpha;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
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
                    p = p * 2.07 + float2(13.1, 7.3);
                    a *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                float3 pos = IN.positionOS.xyz;
                // Subtle reality-breathing distortion along the rift rim and shards
                float breathe = sin(_Time.y * 3.2 + pos.x * 0.25 + pos.z * 0.35) * 0.14 * _OpenAmount;
                pos.y += breathe;

                VertexPositionInputs vpi = GetVertexPositionInputs(pos);
                OUT.positionHCS = vpi.positionCS;
                OUT.uv = IN.uv;
                OUT.posOS = pos;
                OUT.fogFactor = ComputeFogFactor(vpi.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float openAmt = saturate(_OpenAmount);
                float pulse = max(0.0, _PulseIntensity);
                float time = _Time.y;
                float2 uv = IN.uv;

                // ------------------------------------------------------------------
                // ZONE 0: RECESSED ALMOND ABYSSAL EYE CAVITY (uv.x in [0, 1.5])
                // ------------------------------------------------------------------
                if (uv.x <= 1.5)
                {
                    float t = uv.x * 2.0 - 1.0; // -1 .. 1 along horizontal length
                    float s = uv.y * 2.0 - 1.0; // -1 .. 1 across eyelids

                    // Eyelid tearing open smoothly from a horizontal hairline crimson scar
                    float halfAperture = lerp(0.045, 1.04, pow(openAmt, 0.85));
                    float crackNoise = (Fbm(float2(t * 7.5, time * 0.9)) - 0.5) * 0.16 * (1.0 - abs(t) * 0.5);
                    float lidDist = abs(s + crackNoise * 0.35) / max(0.035, halfAperture);

                    // Outside open eyelids: completely invisible except a razor bright crack seam
                    float seamAlpha = 1.0 - smoothstep(0.86, 1.08, lidDist);
                    if (seamAlpha <= 0.002)
                        discard;

                    // Aspect-corrected polar eye coordinates (eye cavity is wider horizontally)
                    float2 eyeP = float2(t * 2.05, s * 0.96);
                    float r = length(eyeP);
                    float ang = atan2(eyeP.y, eyeP.x);

                    // Swirling abyssal void sclera + crimson blood-lightning veins
                    float veins = Fbm(float2(ang * 3.6 + time * 0.28, r * 4.8 - time * 1.15));
                    float fineFibers = Fbm(float2(ang * 10.5 - time * 0.35, r * 8.5 - time * 1.9));
                    half3 col = _VoidColor.rgb;
                    col += _IrisColor.rgb * (pow(veins, 2.6) * 0.26 * (1.0 - smoothstep(0.55, 1.35, r)));

                    // Colossal Glowing Crimson-Scarlet Abyssal Iris (radius ~0.16..0.60)
                    float irisOuter = 1.0 - smoothstep(0.46, 0.66, r);
                    float irisRing = smoothstep(0.14, 0.24, r) * irisOuter;
                    float radialStreak = saturate(fineFibers * 1.25 + veins * 0.45);
                    float concentricRune = 0.72 + 0.28 * sin(r * 38.0 - time * 5.2 + veins * 3.0);
                    float irisPower = irisRing * radialStreak * concentricRune * (1.15 + pulse * 0.72);
                    col = lerp(col, _IrisColor.rgb * (0.45 + radialStreak * 1.35) * (1.0 + pulse * 0.5), saturate(irisOuter * 0.92));
                    col += _IrisColor.rgb * irisPower * 0.85;

                    // Outer dark obsidian limbal ring framing the crimson iris
                    float limbal = smoothstep(0.48, 0.58, r) * (1.0 - smoothstep(0.58, 0.68, r));
                    col = lerp(col, _VoidColor.rgb * 0.5, limbal * 0.82);

                    // Razor Vertical Abyssal Slit Pupil (menacing reptilian/cosmic vertical slit!)
                    float slitYEnv = sqrt(max(0.0, 1.0 - saturate(eyeP.y * eyeP.y * 2.35)));
                    float dynamicSlitW = max(0.018, _SlitWidth * (1.0 - 0.22 * sin(time * 3.4))) * slitYEnv;
                    float absX = abs(eyeP.x);
                    float inSlit = (1.0 - smoothstep(dynamicSlitW * 0.70, dynamicSlitW * 1.04, absX)) * step(0.01, slitYEnv);
                    float slitRim = smoothstep(dynamicSlitW * 0.78, dynamicSlitW * 1.06, absX)
                                  * (1.0 - smoothstep(dynamicSlitW * 1.06, dynamicSlitW * 1.85, absX))
                                  * slitYEnv;

                    // Pure black abyssal slit + blinding crimson-white razor rim
                    col = lerp(col, half3(0.004, 0.001, 0.008), inSlit);
                    col += (_IrisColor.rgb * 1.65 + half3(1.6, 0.45, 0.45)) * slitRim * (1.2 + pulse * 0.85);

                    // Searing torn-eyelid dimensional crack border
                    float eyelidGlow = smoothstep(0.72, 0.98, lidDist);
                    float closedCrackBoost = lerp(2.2, 1.0, openAmt);
                    col += _RimColor.rgb * eyelidGlow * (1.25 + pulse * 0.65) * closedCrackBoost;

                    // Slight soft tip fade at extreme left/right corners
                    float cornerFade = 1.0 - smoothstep(0.92, 1.0, abs(t));
                    float alpha = saturate(seamAlpha * cornerFade * smoothstep(0.0, 0.08, openAmt) * _Alpha);
                    return half4(col, alpha);
                }

                // ------------------------------------------------------------------
                // ZONE 1: JAGGED TORN REALITY CRACK LIP (uv.x in (1.5, 2.5))
                // ------------------------------------------------------------------
                if (uv.x < 2.5)
                {
                    float rimAppear = smoothstep(0.06, 0.48, openAmt);
                    if (rimAppear <= 0.002)
                        discard;

                    float v = saturate(uv.y); // 0 = inner tear edge, 1 = outer jagged tooth tip
                    float n = Fbm(float2(uv.x * 16.0, v * 5.0 - time * 1.6));
                    float edgeFade = (1.0 - smoothstep(0.28, 0.98, v + (n - 0.5) * 0.25));
                    float crackFire = smoothstep(0.45, 0.88, n) * (1.0 - v * 0.65);

                    half3 col = lerp(_VoidColor.rgb, _RimColor.rgb * (1.4 + pulse * 0.65), saturate(crackFire * 1.2 + (1.0 - v) * 0.55));
                    float alpha = saturate(edgeFade * rimAppear * 0.94 * _Alpha);
                    return half4(col, alpha);
                }

                // ------------------------------------------------------------------
                // ZONE 2: 22 SHATTERED SPACE-TIME FRACTURE SHARDS (uv.x >= 2.5)
                // ------------------------------------------------------------------
                float shardAppear = smoothstep(0.14, 0.72, openAmt);
                if (shardAppear <= 0.002)
                    discard;

                float sv = saturate(uv.y); // 0 = base near rift, 1 = sharp tip
                float sn = Fbm(float2(uv.x * 11.0, sv * 6.0 - time * 2.2));
                float shardGlow = smoothstep(0.35, 0.92, sn) + (1.0 - sv) * 0.55;
                half3 shardCol = lerp(_VoidColor.rgb * 1.8, _RimColor.rgb * (1.35 + pulse * 0.55), saturate(shardGlow * 0.78));
                float shardAlpha = saturate((1.0 - smoothstep(0.25, 1.0, sv)) * shardAppear * 0.88 * _Alpha);
                return half4(shardCol, shardAlpha);
            }
            ENDHLSL
        }
    }
}
