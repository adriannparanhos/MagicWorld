Shader "Custom/MagicWorld/StylizedSingularityDisk"
{
    Properties
    {
        [HDR] _InnerHotColor ("Photon Edge Hot HDR", Color) = (2.6, 2.2, 3.2, 1.0)
        [HDR] _MidColor ("Accretion Plasma HDR", Color) = (1.35, 0.32, 2.60, 1.0)
        _OuterDarkColor ("Outer Void Dust Color", Color) = (0.06, 0.01, 0.14, 0.92)
        _FlowParams ("SpinX, SuckY, TwistZ, NoiseW", Vector) = (2.8, 1.4, 4.2, 4.0)
        _LifecycleParams ("Reveal01X, AlphaY, FlashBoostZ, ModeW", Vector) = (1.0, 1.0, 0.0, 0.0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+25"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SingularityDiskForward"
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
                half4 _InnerHotColor;
                half4 _MidColor;
                half4 _OuterDarkColor;
                float4 _FlowParams;      // x=spin, y=inwardSuck, z=spiralTwist, w=noiseScale
                float4 _LifecycleParams; // x=reveal01 (radial/length grow), y=globalAlpha, z=implosionFlash, w=mode (0=Disk, 1=LensedHalo, 2=PolarJet, 3=PhotonCage)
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
                for (int k = 0; k < 3; k++)
                {
                    v += a * VNoise(p);
                    p = p * 2.06 + float2(13.1, 7.9);
                    a *= 0.5;
                }
                return v;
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
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float spin = _FlowParams.x;
                float suck = _FlowParams.y;
                float twist = _FlowParams.z;
                float nScale = max(0.5, _FlowParams.w);

                float reveal01 = saturate(_LifecycleParams.x);
                float globalAlpha = saturate(_LifecycleParams.y);
                float flashBoost = max(0.0, _LifecycleParams.z);
                float mode = _LifecycleParams.w;

                float2 uv = IN.uv;
                float mask = 1.0;
                float heatBand = 0.0;
                float plasma = 0.5;

                if (mode < 0.5)
                {
                    // Modo 0: Disco de Acreção Equatorial Colossal (u = ângulo 0..1, v = interno 0 -> externo 1)
                    // Espiral logarítmica sugando plasma fibroso em direção ao Gargantua!
                    float2 spiralUV = float2((uv.x * 2.0 + uv.y * twist) * nScale - _Time.y * spin, uv.y * (nScale * 1.15) + _Time.y * suck);
                    float n1 = Fbm(spiralUV);
                    float n2 = Fbm(spiralUV * 2.1 + float2(-_Time.y * spin * 0.7, _Time.y * suck * 1.4));
                    float fineRings = 0.58 + 0.42 * sin(uv.y * 64.0 + n1 * 6.0);
                    plasma = saturate((n1 * 0.62 + n2 * 0.56) * fineRings);

                    // Transição suave na borda interna (integra sem costura com o disco interno raymarched!) e cauda longa externa
                    float innerFade = smoothstep(0.02, 0.22, uv.y);
                    float outerFray = 1.0 - smoothstep(0.46, 0.99, uv.y + (n1 - 0.5) * 0.32);
                    float revealEdge = 1.0 - smoothstep(reveal01 - 0.14, reveal01 + 0.06, uv.y);

                    float photonRing = exp(-pow((uv.y - 0.18) * 7.5, 2.0)) * 1.15;
                    heatBand = saturate(photonRing + smoothstep(0.38, 0.88, plasma) * (1.0 - uv.y * 0.55));
                    mask = innerFade * outerFray * revealEdge * smoothstep(0.14, 0.56, plasma + photonRing * 0.65);
                }
                else if (mode < 1.5)
                {
                    // Modo 1: Gargantua Lensed Halo (luz dobrada gravitacionalmente sobre o polo norte e polo sul!)
                    float2 haloUV = float2((uv.x * 2.0 + uv.y * (twist * 0.6)) * nScale - _Time.y * (spin * 0.85), uv.y * (nScale * 1.2) + _Time.y * (suck * 0.9));
                    float n1 = Fbm(haloUV);
                    plasma = n1;
                    float innerLip = smoothstep(0.0, 0.05, uv.y);
                    float outerFade = 1.0 - smoothstep(0.24, 0.95, uv.y + (n1 - 0.5) * 0.28);
                    float revealEdge = 1.0 - smoothstep(reveal01 - 0.12, reveal01 + 0.06, uv.y);
                    // Mais brilhante nos polos (cima/baixo do buraco negro) — exatamente como Gargantua!
                    float poleGlow = 0.55 + 0.45 * abs(sin(uv.x * 6.283185));
                    float photonRing = exp(-pow((uv.y - 0.07) * 13.0, 2.0)) * 1.55;
                    heatBand = saturate(photonRing + n1 * (1.0 - uv.y) * 0.85);
                    mask = innerLip * outerFade * revealEdge * poleGlow * smoothstep(0.12, 0.55, n1 + photonRing * 0.8);
                }
                else if (mode < 2.5)
                {
                    // Modo 2: Jatos Polares Relativísticos (u = circunferência, v = base 0 -> ponta 1)
                    float2 jetUV = float2((uv.x * 2.0 + uv.y * 2.5) * nScale - _Time.y * (spin * 1.4), uv.y * (nScale * 1.6) - _Time.y * (suck * 3.8));
                    float n1 = Fbm(jetUV);
                    plasma = n1;
                    float baseFade = smoothstep(0.0, 0.10, uv.y);
                    float tipFade = 1.0 - smoothstep(0.45, 1.0, uv.y);
                    float revealEdge = 1.0 - smoothstep(reveal01 - 0.15, reveal01 + 0.06, uv.y);
                    float ndotv = abs(dot(normalize(IN.normalWS), normalize(IN.viewDirWS)));
                    float coreBeam = pow(ndotv, 1.25);
                    heatBand = saturate(coreBeam * 0.85 + n1 * 0.65);
                    mask = baseFade * tipFade * revealEdge * saturate(coreBeam * 0.7 + n1 * 0.55) * 0.82;
                }
                else
                {
                    // Modo 3: Fitas Espaguetificadas do Photon Cage (u = 0 fora -> 1 engolido no núcleo, v = largura)
                    float lenFade = smoothstep(0.0, 0.16, uv.x) * smoothstep(1.0, 0.86, uv.x);
                    float widthFade = 1.0 - abs(uv.y * 2.0 - 1.0);
                    float2 cageUV = float2(uv.x * (nScale * 2.2) - _Time.y * (suck * 2.8), uv.y * 2.2);
                    float n1 = Fbm(cageUV);
                    plasma = n1;
                    heatBand = saturate(uv.x * 0.85 + n1 * 0.55);
                    mask = lenFade * pow(saturate(widthFade), 1.35) * smoothstep(0.20, 0.62, n1) * reveal01;
                }

                mask *= globalAlpha;
                if (mask <= 0.012) discard;

                // Gradiente cósmico: borda externa escura/densa -> plasma colorido HDR -> anel de fótons branco-quente + flash de colapso!
                half3 darkToMid = lerp(_OuterDarkColor.rgb, _MidColor.rgb, saturate(plasma * 1.35));
                half3 col = lerp(darkToMid, _InnerHotColor.rgb, saturate(heatBand * 0.85));
                col += _InnerHotColor.rgb * flashBoost;

                half alpha = saturate(mask * (0.78 + 0.22 * heatBand));
                col = MixFog(col, IN.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
