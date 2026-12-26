Shader "Custom/MagicWorld/StylizedBeamVFX"
{
    Properties
    {
        [HDR] _CoreColor ("Core Hot HDR", Color) = (2.8, 2.4, 1.4, 1.0)
        [HDR] _BodyColor ("Element Body HDR", Color) = (2.0, 0.85, 0.16, 1.0)
        [HDR] _RimColor ("Outer Aura / Rim HDR", Color) = (1.6, 0.38, 0.08, 1.0)
        _FlowParams ("FlowSpeedX, SpinY, NoiseScaleZ, StretchW", Vector) = (4.8, 1.2, 4.2, 2.2)
        _BeamParams ("FresnelPowX, AlphaScaleY, PrismShiftZ, ModeW", Vector) = (2.2, 0.92, 0.0, 0.0)
        _LifecycleParams ("Reveal01X, GlobalAlphaY, SurgeFlashZ, FlowDirW", Vector) = (1.0, 1.0, 0.0, 1.0)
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
            Name "StylizedBeamForward"
            Tags { "LightMode" = "UniversalForward" }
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
                half4 _CoreColor;
                half4 _BodyColor;
                half4 _RimColor;
                float4 _FlowParams;      // x=flowSpeed, y=spinSpeed, z=noiseScale, w=uvVStretch
                float4 _BeamParams;      // x=fresnelPow, y=alphaScale, z=prismShift, w=mode (0=Core, 1=OuterSheath, 2=HelixRibbons, 3=Crown/Ring)
                float4 _LifecycleParams; // x=reveal01, y=globalAlpha, z=surgeFlash, w=flowDir (+1 up/forward, -1 down CADO)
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

            float Fbm3(float2 p)
            {
                float v = 0.0;
                float a = 0.55;
                for (int k = 0; k < 3; k++)
                {
                    v += a * VNoise(p);
                    p = p * 2.06 + float2(13.1, 7.7);
                    a *= 0.48;
                }
                return v;
            }

            half3 PrismSpectrum(float t)
            {
                half3 c;
                c.r = 0.55 + 0.45 * cos(6.28318 * (t + 0.00));
                c.g = 0.55 + 0.45 * cos(6.28318 * (t + 0.33));
                c.b = 0.55 + 0.45 * cos(6.28318 * (t + 0.67));
                return c;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                float mode = _BeamParams.w;
                float flowDir = _LifecycleParams.w >= 0.0 ? 1.0 : -1.0;
                float3 posOS = IN.positionOS.xyz;

                // Vibração sutil de alta pressão ao longo do eixo do feixe (apenas Core/Sheath/Ribbons)
                if (mode < 2.5)
                {
                    float wave = sin(IN.uv.y * 24.0 - _Time.y * (18.0 * flowDir)) * 0.035;
                    posOS += IN.normalOS * (wave * (1.0 + _LifecycleParams.z * 0.6));
                }

                VertexPositionInputs vpi = GetVertexPositionInputs(posOS);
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

                float flowSpeed = _FlowParams.x;
                float spinSpeed = _FlowParams.y;
                float nScale = max(0.5, _FlowParams.z);
                float vStretch = max(0.25, _FlowParams.w);

                float fresPow = max(0.5, _BeamParams.x);
                float alphaScale = saturate(_BeamParams.y);
                float prismShift = saturate(_BeamParams.z);
                float mode = _BeamParams.w;

                float reveal01 = saturate(_LifecycleParams.x);
                float globalAlpha = saturate(_LifecycleParams.y);
                float surgeFlash = max(0.0, _LifecycleParams.z);
                float flowDir = _LifecycleParams.w >= 0.0 ? 1.0 : -1.0;

                float2 uv = IN.uv;
                float ndotv = abs(dot(normalize(IN.normalWS), normalize(IN.viewDirWS)));
                float fresnel = pow(saturate(1.0 - ndotv), fresPow);

                // Máscara direcional de avanço ao longo do feixe (SURGO sobe 0->1, CADO desce 1->0!)
                float axisProgress = flowDir >= 0.0 ? uv.y : (1.0 - uv.y);
                float revealMask = (mode >= 2.5)
                    ? reveal01
                    : (1.0 - smoothstep(reveal01 - 0.08, reveal01 + 0.02, axisProgress));

                float2 scrollUV = float2(uv.x * nScale + _Time.y * spinSpeed, uv.y * (nScale * vStretch) - _Time.y * (flowSpeed * flowDir));
                float n1 = Fbm3(scrollUV);
                float n2 = Fbm3(scrollUV * 2.15 + float2(-_Time.y * spinSpeed * 0.8, -_Time.y * (flowSpeed * 1.45 * flowDir)));
                float energy = saturate(n1 * 0.60 + n2 * 0.55);

                half3 col = _BodyColor.rgb;
                float alpha = 1.0;

                if (mode < 0.5)
                {
                    // MODO 0: NÚCLEO DO PILAR/FEIXE (cor rica do elemento domina toda a silhueta, centro quente fino — NUNCA branco lavado!)
                    float centerHot = pow(saturate(ndotv), 2.55) * (0.65 + energy * 0.42);
                    float bands = 0.70 + 0.30 * sin(uv.y * 38.0 - _Time.y * (26.0 * flowDir) + n1 * 5.0);
                    col = lerp(_BodyColor.rgb, _CoreColor.rgb, saturate(centerHot * bands));
                    col = lerp(col, _RimColor.rgb * 1.45, fresnel * 0.85);
                    col *= (0.95 + surgeFlash * 1.15);

                    float baseFade = smoothstep(0.0, 0.015, uv.y);
                    alpha = saturate((0.86 + energy * 0.22) * baseFade * revealMask);
                }
                else if (mode < 1.5)
                {
                    // MODO 1: MANTO EXTERNO ESPIRALADO (faixas de plasma turbulentas translúcidas abraçando o núcleo)
                    float2 twistUV = float2((uv.x * 2.0 + uv.y * 1.6) * nScale - _Time.y * spinSpeed, uv.y * (nScale * vStretch) - _Time.y * (flowSpeed * flowDir));
                    float sheathNoise = Fbm3(twistUV);
                    float streaks = smoothstep(0.22, 0.76, sheathNoise * 0.75 + n2 * 0.45);

                    col = lerp(_RimColor.rgb, _BodyColor.rgb, streaks);
                    col = lerp(col, _CoreColor.rgb, pow(streaks, 2.8) * 0.52);
                    col *= (0.96 + surgeFlash * 1.05);

                    float softEnds = smoothstep(0.0, 0.025, uv.y);
                    float edgeSoft = smoothstep(0.05, 0.45, ndotv);
                    alpha = saturate((streaks * 0.75 + fresnel * 0.38) * edgeSoft * softEnds * revealMask);
                }
                else if (mode < 2.5)
                {
                    // MODO 2: 4 FITAS HELICOIDAIS DE ENERGIA (bordas suaves em uv.x, rastro rápido em uv.y)
                    float ribbonWidthMask = pow(sin(saturate(uv.x) * 3.14159265), 1.35);
                    float2 ribUV = float2(uv.x * 2.5, uv.y * (nScale * vStretch * 1.4) - _Time.y * (flowSpeed * 1.35 * flowDir));
                    float ribNoise = Fbm3(ribUV);
                    float filament = smoothstep(0.18, 0.72, ribNoise);

                    col = lerp(_RimColor.rgb, _BodyColor.rgb, filament);
                    col = lerp(col, _CoreColor.rgb, pow(ribbonWidthMask * filament, 1.8) * 0.85);
                    col *= (1.1 + surgeFlash * 1.25);

                    float ends = smoothstep(0.0, 0.05, uv.y) * smoothstep(1.0, 0.90, uv.y);
                    alpha = saturate(ribbonWidthMask * (0.35 + filament * 0.75) * ends * revealMask);
                }
                else
                {
                    // MODO 3: COROA DE IMPACTO & ANÉIS ACELERADORES (borda interna quente -> splash turbulento externo)
                    float2 radialUV = float2(uv.x * (nScale * 1.4) + _Time.y * spinSpeed, uv.y * nScale - _Time.y * (flowSpeed * 0.65));
                    float splashN = Fbm3(radialUV);
                    float innerHot = exp(-pow(uv.y * 4.5, 2.0));
                    float outerErode = 1.0 - smoothstep(0.32, 0.98, uv.y + (splashN - 0.5) * 0.42);

                    col = lerp(_RimColor.rgb, _BodyColor.rgb, saturate(splashN * 0.85 + innerHot));
                    col = lerp(col, _CoreColor.rgb, saturate(innerHot * 1.2 + pow(splashN, 2.2) * 0.45));
                    col *= (1.05 + surgeFlash * 1.3);

                    float innerLip = smoothstep(0.0, 0.08, uv.y);
                    alpha = saturate(innerLip * outerErode * (0.45 + splashN * 0.75) * revealMask);
                }

                // Dispersão prismática arco-íris bem vívida (Prisma / Vitrilux / Lux!)
                if (prismShift > 0.01)
                {
                    half3 rainbow = PrismSpectrum(uv.x * 2.4 + uv.y * 2.2 - _Time.y * 0.85 + fresnel * 0.9);
                    col = lerp(col, col * 0.38 + rainbow * 2.05, prismShift * (0.48 + fresnel * 0.52));
                }

                alpha *= alphaScale * globalAlpha;
                if (alpha <= 0.01) discard;

                col = MixFog(col, IN.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
