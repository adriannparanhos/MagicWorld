Shader "Custom/MagicWorld/StylizedTornadoVFX"
{
    Properties
    {
        _BodyColor ("Body / Smoke / Core Color", Color) = (0.14, 0.36, 0.34, 0.86)
        [HDR] _StreakColor ("Helical Streak HDR Color", Color) = (0.85, 1.95, 1.65, 1.0)
        [HDR] _RimColor ("Rim / Edge Glow HDR", Color) = (1.10, 2.20, 1.95, 1.0)
        _ScrollParams ("SpinX, RiseY, TwistZ, NoiseW", Vector) = (2.6, 1.9, 2.8, 3.6)
        _SwayParams ("SwayAmpX, SwaySpeedY, CutoutZ, AlphaW", Vector) = (0.35, 3.2, 0.22, 0.88)
        _RevealParams ("MinHeight01X, MaxHeight01Y, GlobalAlphaZ, PinchW", Vector) = (0.0, 1.0, 1.0, 1.0)
        _RibbonMode ("Ribbon Mode (0=Funnel, 1=Ribbon, 2=Cloud)", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "StylizedTornadoForward"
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
                float fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BodyColor;
                half4 _StreakColor;
                half4 _RimColor;
                float4 _ScrollParams; // x = spinSpeed, y = riseSpeed, z = twistSlope, w = noiseScale
                float4 _SwayParams;   // x = swayAmp, y = swaySpeed, z = cutoutThreshold, w = alphaScale
                float4 _RevealParams; // x = minH01 (rope-out bottom lift), y = maxH01 (spiral grow top), z = globalAlpha, w = pinchScale
                float _RibbonMode;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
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
                for (int k = 0; k < 3; k++)
                {
                    v += a * ValueNoise(p);
                    p = p * 2.05 + float2(11.3, 17.7);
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
                float t = _Time.y * _SwayParams.y;
                float hNorm = saturate(pos.y / 17.5);

                // Afinamento orgânico (rope-out) durante a dissipação e nascimento
                float pinch = lerp(1.0, max(0.22, _RevealParams.w), sin(hNorm * 3.14159) * 0.75 + 0.25);
                pos.xz *= pinch;

                // S-curve orgânico vivo do tornado (ancorado no solo quando pos.y == 0!)
                float swayEnv = sin(hNorm * 3.14159) * _SwayParams.x;
                pos.x += sin(t + pos.y * 0.36) * swayEnv;
                pos.z += cos(t * 0.85 + pos.y * 0.31) * swayEnv;

                // Quebra silhueta lisa das nuvens (topo e base) com turbulência viva de vértices!
                if (_RibbonMode >= 1.5)
                {
                    float puff = sin(pos.x * 1.45 + t * 1.3) * cos(pos.z * 1.45 - t * 1.1);
                    pos += IN.normalOS * (puff * 0.38);
                }

                VertexPositionInputs vpi = GetVertexPositionInputs(pos);
                OUT.positionHCS = vpi.positionCS;
                OUT.uv = IN.uv;
                OUT.normalWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(vpi.positionWS);
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float spinSpeed = _ScrollParams.x;
                float riseSpeed = _ScrollParams.y;
                float twistSlope = _ScrollParams.z;
                float noiseScale = max(0.5, _ScrollParams.w);
                float cutout = _SwayParams.z;
                float alphaScale = _SwayParams.w;

                float2 uv = IN.uv;
                float mask = 1.0;
                float nPrimary = 0.5;
                float nDetail = 0.5;

                if (_RibbonMode > 0.5 && _RibbonMode < 1.5)
                {
                    // Modo 1: Fitas espirais de vento/chama (u = ao longo da fita 0..1, v = largura 0..1)
                    float lenFade = smoothstep(0.0, 0.14, uv.x) * smoothstep(1.0, 0.82, uv.x);
                    float edgeFade = smoothstep(0.0, 0.25, uv.y) * smoothstep(1.0, 0.75, uv.y);
                    float2 rUV = float2(uv.x * noiseScale * 2.2 - _Time.y * riseSpeed * 1.45, uv.y * 2.2);
                    nPrimary = Fbm(rUV);
                    nDetail = Fbm(rUV * 1.9 + float2(-_Time.y * spinSpeed, 2.3));
                    mask = lenFade * edgeFade * smoothstep(cutout, cutout + 0.35, nPrimary * 0.75 + nDetail * 0.45);
                }
                else if (_RibbonMode >= 1.5)
                {
                    // Modo 2: Colar de poeira no chão & Nuvem de tempestade no topo (erosão orgânica forte para sumir borda de rosquinha!)
                    float2 cUV = float2(uv.x * noiseScale * 2.8 - _Time.y * spinSpeed * 0.72, uv.y * noiseScale * 1.55 - _Time.y * riseSpeed * 0.55);
                    nPrimary = Fbm(cUV);
                    nDetail = Fbm(cUV * 2.25 + float2(_Time.y * 1.1, -_Time.y * 0.8));
                    float cloudNoise = nPrimary * 0.62 + nDetail * 0.52;
                    float vFade = smoothstep(0.02, 0.28, uv.y) * smoothstep(0.98, 0.68, uv.y);
                    float rimSoft = saturate(abs(dot(normalize(IN.normalWS), normalize(IN.viewDirWS))) * 1.35);
                    mask = vFade * rimSoft * smoothstep(cutout + 0.14, cutout + 0.54, cloudNoise);
                }
                else
                {
                    // Modo 0: Funil Principal & Envelope Externo com estrias helicoidais velozes subindo em espiral!
                    float botFade = smoothstep(0.0, 0.06, uv.y);
                    float topFade = smoothstep(1.0, 0.86, uv.y);
                    // UV diagonal helicoidal: estrias de vento e chamas enrolando ao redor do funil
                    float2 hUV = float2(
                        (uv.x * 2.0 + uv.y * twistSlope) * noiseScale - _Time.y * spinSpeed,
                        uv.y * (noiseScale * 0.85) - _Time.y * riseSpeed
                    );
                    nPrimary = Fbm(hUV);
                    nDetail = Fbm(hUV * 2.15 + float2(-_Time.y * spinSpeed * 0.6, -_Time.y * riseSpeed * 0.8));
                    float spiralBands = saturate(nPrimary * 0.72 + nDetail * 0.48);
                    mask = botFade * topFade * smoothstep(cutout, cutout + 0.36, spiralBands);
                }

                // Recorte progressivo helicoidal (Aparição de baixo p/ cima em SURGO ou cima p/ baixo em CADO + Rope-Out no fim!)
                float progressCoord = (_RibbonMode > 0.5 && _RibbonMode < 1.5) ? uv.x : uv.y;
                float revealNoise = (nPrimary - 0.5) * 0.16;
                float revealMin = _RevealParams.x;
                float revealMax = _RevealParams.y;
                float revealMask = 1.0;
                if (_RibbonMode < 1.5)
                {
                    float aboveMin = smoothstep(revealMin - 0.08, revealMin + 0.10, progressCoord + revealNoise);
                    float belowMax = 1.0 - smoothstep(revealMax - 0.10, revealMax + 0.08, progressCoord - revealNoise);
                    revealMask = aboveMin * belowMax;
                }

                mask *= revealMask * saturate(_RevealParams.z);
                if (mask <= 0.015) discard;

                // Fresnel de borda (dá volume 3D + contorno brilhante de chamas negras ou energia!)
                float ndotv = abs(dot(normalize(IN.normalWS), normalize(IN.viewDirWS)));
                float fresnel = pow(saturate(1.0 - ndotv), 2.35);

                // Estrias brilhantes (fogo / raios / vento / espuma) cortando sobre o corpo (suporta corpo NEGRO REAL em Alpha Blend!)
                float streakHot = smoothstep(0.50, 0.86, nDetail * 0.65 + nPrimary * 0.45);
                half3 col = lerp(_BodyColor.rgb, _StreakColor.rgb, saturate(streakHot * 0.85));
                col += _RimColor.rgb * (fresnel * 0.95);

                half alpha = saturate(mask * _BodyColor.a * alphaScale + fresnel * mask * 0.25);
                col = MixFog(col, IN.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
