Shader "Custom/MagicWorld/DynamicFlowingFluid"
{
    Properties
    {
        _ShallowColor ("Shallow Edge Color", Color) = (0.18, 0.72, 0.96, 0.72)
        _DeepColor ("Deep Body Color", Color) = (0.04, 0.34, 0.68, 0.94)
        _FoamColor ("Foam / Crest / Vein HDR", Color) = (1.1, 1.35, 1.45, 1.0)
        _WaveScale ("Wave Noise Scale", Float) = 1.65
        _FlowMultiplier ("Flow Scroll Speed", Float) = 1.35
        _Glossiness ("Specular Gloss", Range(0.05, 1.0)) = 0.78
        _EmissionStrength ("Emissive Glow", Range(0.0, 3.0)) = 0.25
        _BubbleIntensity ("Bubble / Vein Strength", Range(0.0, 2.0)) = 0.55
        _Opacity ("Global Opacity", Range(0.1, 1.0)) = 0.92
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-8"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Offset -1, -1

        Pass
        {
            Name "DynamicFluidForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv0 : TEXCOORD0; // xy = direção real do escoamento (FlowVel.xz)
                float2 uv1 : TEXCOORD1; // x = profundidade normalizada (0..1), y = fator cascata (0..1)
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 flowVel : TEXCOORD2;
                float2 depthFall : TEXCOORD3;
                float fogFactor : TEXCOORD4;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float _WaveScale;
                float _FlowMultiplier;
                float _Glossiness;
                float _EmissionStrength;
                float _BubbleIntensity;
                float _Opacity;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float vnoise(float2 p)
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

            float fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    v += a * vnoise(p);
                    p = p * 2.04 + float2(11.3, 5.7);
                    a *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float depth01 = saturate(IN.uv1.x);
                float fall01 = saturate(IN.uv1.y);

                // Ondulação viva na superfície do líquido (zera nas bordas rasas para colar no solo sem flutuar!)
                float waveT = _Time.y * (2.6 + _FlowMultiplier);
                float ripple = sin(posWS.x * 2.3 + posWS.z * 1.9 - waveT) * 0.038
                             + cos(posWS.x * 1.4 - posWS.z * 2.7 + waveT * 0.8) * 0.025;
                posWS.y += ripple * depth01 * (1.0 - fall01 * 0.7);

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                OUT.flowVel = IN.uv0;
                OUT.depthFall = IN.uv1;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float depth01 = saturate(IN.depthFall.x);
                float fall01 = saturate(IN.depthFall.y);
                float2 flow = IN.flowVel;
                float speed = length(flow);
                float t = _Time.y * _FlowMultiplier;

                // Coordenadas mundiais com scroll na direção REAL da correnteza ladeira abaixo!
                float2 flowDir = speed > 0.02 ? (flow / speed) : float2(0.45, 0.35);
                float2 baseUV = IN.positionWS.xz * (0.42 * _WaveScale);

                // Em cascatas/paredes íngremes, usa Y vertical para estrias de líquido caindo!
                float2 cascadeUV = float2((IN.positionWS.x + IN.positionWS.z) * (0.65 * _WaveScale), IN.positionWS.y * (0.45 * _WaveScale) + t * 3.4);
                float2 scrollA = baseUV - flowDir * (t * (0.65 + speed * 0.45));
                float2 scrollB = baseUV * 1.45 - flowDir * (t * (1.05 + speed * 0.65)) + float2(3.7, -2.1);

                float nA = fbm(scrollA);
                float nB = fbm(scrollB);
                float nCascade = fbm(cascadeUV);

                float surfacePattern = lerp(abs(nA - nB), nCascade, fall01);
                float veinsOrCrests = smoothstep(0.24, 0.03, surfacePattern) * _BubbleIntensity;

                // Dissolução orgânica da margem (evita aspecto de grade quadrada nas bordas rasas!)
                float edgeNoise = (nA - 0.5) * 0.28;
                float edgeMask = smoothstep(0.02, 0.24, depth01 + edgeNoise);
                if (edgeMask <= 0.01) discard;

                // Espuma nas bordas rasas, em correnteza forte e em cascatas caindo em crateras!
                float shorelineFoam = smoothstep(0.32, 0.04, depth01) * (0.35 + 0.65 * nB);
                float rushFoam = saturate(speed * 0.35) * smoothstep(0.50, 0.80, nA);
                float cascadeFoam = fall01 * (0.42 + 0.58 * smoothstep(0.32, 0.72, nCascade));
                float totalFoam = saturate(shorelineFoam * 0.55 + rushFoam * 0.65 + cascadeFoam * 0.85 + veinsOrCrests);

                // Iluminação direcional + brilho especular de superfície molhada + Fresnel
                Light mainLight = GetMainLight();
                float3 N = normalize(IN.normalWS + float3((nA - 0.5) * 0.35, 0.0, (nB - 0.5) * 0.35));
                float3 V = normalize(GetCameraPositionWS() - IN.positionWS);
                float3 H = normalize(mainLight.direction + V);
                float ndl = saturate(dot(N, mainLight.direction) * 0.65 + 0.35);
                float spec = pow(saturate(dot(N, H)), lerp(12.0, 96.0, _Glossiness)) * _Glossiness;
                float fresnel = pow(1.0 - saturate(dot(N, V)), 3.2);

                half3 bodyCol = lerp(_ShallowColor.rgb, _DeepColor.rgb, saturate(depth01 * 1.15));
                half3 litCol = bodyCol * (mainLight.color * ndl + half3(0.26, 0.30, 0.34));
                half3 finalCol = lerp(litCol, _FoamColor.rgb, saturate(totalFoam * 0.82));
                finalCol += _FoamColor.rgb * (spec * 0.85 + fresnel * 0.38 + veinsOrCrests * _EmissionStrength);
                finalCol += bodyCol * _EmissionStrength * 0.45;

                half alpha = saturate(edgeMask * lerp(_ShallowColor.a, _DeepColor.a, depth01) * _Opacity + totalFoam * 0.25);
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, alpha);
            }
            ENDHLSL
        }
    }
}
