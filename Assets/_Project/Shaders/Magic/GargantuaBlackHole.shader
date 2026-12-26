Shader "Custom/MagicWorld/GargantuaBlackHole"
{
    Properties
    {
        [HDR] _HotColor ("Photon Ring / CRT Core HDR", Color) = (2.6, 2.2, 1.7, 1.0)
        [HDR] _MidColor ("Accretion Disk / CRT Beam HDR", Color) = (1.9, 0.82, 0.24, 1.0)
        _OuterColor ("Outer Wisp / Dust Color", Color) = (0.35, 0.08, 0.03, 1.0)
        _DiskParams ("SpinX, DiskThicknessY, LensStrengthZ, NoiseScaleW", Vector) = (1.65, 0.032, 1.0, 1.0)
        _LifecycleParams ("Spawn01X, Collapse01Y, PhaseFlagsZ, FlashW", Vector) = (1.0, 0.0, 0.0, 0.0)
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
            Name "GargantuaRaymarchForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Front
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posOS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _HotColor;
                half4 _MidColor;
                half4 _OuterColor;
                float4 _DiskParams;      // x=spinSpeed, y=diskHalfThickness, z=lensStrength, w=noiseScale
                float4 _LifecycleParams; // x=spawn01 (0..1 over 1.5s), y=collapse01 (0..1 over 1.25s), z=unused, w=flashBoost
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
                float a = 0.54;
                for (int k = 0; k < 3; k++)
                {
                    v += a * VNoise(p);
                    p = p * 2.07 + float2(11.3, 7.1);
                    a *= 0.48;
                }
                return v;
            }

            // Disco equatorial fibroso e sedoso estilo Gargantua (Interstellar) com filamentos concêntricos nítidos
            void SampleGargantuaDisk(
                float3 hitP, float3 rayDir,
                float rDiskMin, float rDiskMax, float spinSpeed, float diskAlphaScale, float flashBoost,
                out half3 diskCol, out float diskAlpha)
            {
                float rad = length(hitP.xz);
                if (rad < rDiskMin || rad > rDiskMax || diskAlphaScale <= 0.001)
                {
                    diskCol = 0;
                    diskAlpha = 0;
                    return;
                }

                float radialNorm = saturate((rad - rDiskMin) / max(0.02, rDiskMax - rDiskMin));

                // Rotação diferencial Kepleriana (bordas internas giram bem mais rápido!)
                float ang = atan2(hitP.z, hitP.x);
                float omega = spinSpeed / pow(max(rad, 0.14), 1.15);
                float spiralAng1 = ang + log(max(rad, 0.05)) * 5.2 - _Time.y * omega;
                float spiralAng2 = ang * 2.0 + log(max(rad, 0.05)) * 9.0 - _Time.y * (omega * 1.4);

                // Coordenadas periódicas 100% sem costura em 360°
                float2 p1 = float2(cos(spiralAng1), sin(spiralAng1));
                float2 p2 = float2(cos(spiralAng2), sin(spiralAng2));

                float macroWarp = Fbm3(p1 * 1.55 + float2(rad * 4.2, -_Time.y * 0.25));
                float fineNoise = Fbm3(p2 * 3.1 + float2(rad * 14.0, -rad * 9.5));

                // Múltiplas faixas fibrosas concêntricas bem legíveis (assinatura visual do Gargantua!)
                float bandsA = 0.52 + 0.48 * sin(rad * 68.0 + macroWarp * 7.5);
                float bandsB = 0.58 + 0.42 * sin(rad * 132.0 - fineNoise * 5.2);
                float filaments = saturate(pow(bandsA * bandsB, 0.85) * (0.48 + fineNoise * 0.88));

                // Borda interna colada ao anel de fótons + caudas externas largas e bem visíveis!
                float innerLip = smoothstep(0.0, 0.05, radialNorm);
                float outerFade = 1.0 - smoothstep(0.54, 1.0, radialNorm + (macroWarp - 0.5) * 0.24);
                outerFade = pow(saturate(outerFade), 1.05);

                // Borda interna incandescente (anel de fótons + ISCO)
                float innerHot = exp(-pow(radialNorm * 5.2, 2.0)) * 1.35;

                // Efeito Doppler relativístico suave (um lado mais quente, outro mais profundo)
                float3 tangentVel = float3(-hitP.z, 0.0, hitP.x) / max(rad, 0.001);
                float doppler = dot(tangentVel, -rayDir);
                float dopplerMult = clamp(1.0 + doppler * 0.30, 0.76, 1.34);

                // Gradiente rico e bem visível na cor do elemento
                float temp = saturate(innerHot + filaments * (1.0 - radialNorm * 0.45) * dopplerMult);
                half3 c = lerp(_OuterColor.rgb, _MidColor.rgb, smoothstep(0.03, 0.42, temp));
                c = lerp(c, _HotColor.rgb, smoothstep(0.56, 0.96, temp));
                c *= (1.12 + innerHot * 0.72 + flashBoost * 0.75) * dopplerMult;

                float density = innerLip * outerFade * saturate(filaments * 1.55 + innerHot * 0.95);
                diskCol = c;
                diskAlpha = saturate(density * 1.0 * diskAlphaScale);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = vpi.positionCS;
                OUT.posOS = IN.positionOS.xyz;
                OUT.screenPos = ComputeScreenPos(vpi.positionCS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                // Uniformes do CBUFFER (branches sobre spawnT / collapseT são 100% uniformes — zero warning DX11!)
                float spawnT = saturate(_LifecycleParams.x);
                float collapseT = saturate(_LifecycleParams.y);
                float flashBoost = max(0.0, _LifecycleParams.w);

                // Raio em espaço local unitário da esfera delimitadora (raio = 1.0)
                float3 ro = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1.0)).xyz;
                float3 rd = normalize(IN.posOS - ro);

                float b = dot(ro, rd);
                float cSphere = dot(ro, ro) - 1.0;
                float disc = b * b - cSphere;
                if (disc <= 0.0) discard;

                float sqrtDisc = sqrt(disc);
                float tEnter = max(0.0, -b - sqrtDisc);
                float tExit = -b + sqrtDisc;
                if (tExit <= tEnter) discard;

                // Profundidade real do cenário (_CameraDepthTexture) para jogador/árvores/montanhas ocluírem limpo!
                float2 rawScreenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float rawDepth = SampleSceneDepth(rawScreenUV);
                float tScene = 1e5;
                #if UNITY_REVERSED_Z
                    bool hasSceneGeo = rawDepth > 0.00001;
                #else
                    bool hasSceneGeo = rawDepth < 0.99999;
                #endif
                if (hasSceneGeo)
                {
                    float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                    float3 rdWS = mul((float3x3)unity_ObjectToWorld, rd);
                    float3 camFwdWS = -UNITY_MATRIX_V[2].xyz;
                    float eyePerT = dot(rdWS, camFwdWS);
                    if (eyePerT > 0.0005)
                        tScene = sceneEyeDepth / eyePerT;
                }

                if (tScene <= tEnter + 0.001) discard;
                float tMaxMarch = min(tExit, tScene);

                // Coordenadas 2D no plano da câmera centradas no Buraco Negro (-1..+1 em X horizontal e Y vertical)
                float3 closestP = ro + rd * (-b);
                float3 camRightOS = normalize(mul((float3x3)unity_WorldToObject, UNITY_MATRIX_V[0].xyz));
                float3 camUpOS = normalize(mul((float3x3)unity_WorldToObject, UNITY_MATRIX_V[1].xyz));
                float cx = dot(closestP, camRightOS);
                float cy = dot(closestP, camUpOS);
                float dist2D = length(float2(cx, cy));
                float sphereEdgeFade = smoothstep(0.0, 0.25, 1.0 - dist2D);

                // =========================================================================
                // 1) FASE DE NASCIMENTO (0.0 -> 0.86 de 1.50s = ~1.29s):
                //    CONTORÇÃO E SUCÇÃO PURA DO ESPAÇO-TEMPO (100% TRANSPARENTE, SEM BOLA!)
                // =========================================================================
                if (collapseT <= 0.001 && spawnT < 0.86)
                {
                    float wT = saturate(spawnT / 0.86);          // 0 -> 1 durante o 1.29s de contorção
                    float intensity = smoothstep(0.0, 0.85, wT); // Cresce forte até o momento da implosão!
                    float pinchTight = lerp(0.55, 0.14, wT * wT);

                    // Sucção radial + torção espiral no _CameraOpaqueTexture (ZERO cor sólida!)
                    float2 dir2D = float2(cx, cy) / max(dist2D, 0.001);
                    float2 tang2D = float2(-dir2D.y, dir2D.x);
                    float pullEnv = exp(-pow(dist2D / max(0.12, lerp(0.65, 0.34, wT)), 1.6)) * sphereEdgeFade;
                    float rippleWave = sin(dist2D * 22.0 + _Time.y * (8.0 + wT * 14.0)) * 0.35 + 0.65;

                    // Distorção sugando a imagem PARA DENTRO (+dir2D puxa pixels externos para o centro) + torção espiral
                    float2 warpOff = (dir2D * (0.095 + 0.11 * wT) + tang2D * (0.085 * rippleWave)) * (intensity * pullEnv);
                    warpOff.y *= _ProjectionParams.x;

                    float2 warpedUV = clamp(rawScreenUV + warpOff, float2(0.002, 0.002), float2(0.998, 0.998));
                    half3 bgWarped = SampleSceneColor(warpedUV);

                    // Apenas um ponto central minúsculo e fios finíssimos de tensão gravitacional nos últimos 0.35s antes de implodir!
                    float preImplode = smoothstep(0.62, 1.0, wT);
                    float pinpoint = exp(-dist2D / max(0.015, pinchTight * 0.18)) * preImplode;
                    float stressRing = exp(-pow((dist2D - lerp(0.55, 0.08, wT)) * 18.0, 2.0)) * intensity * 0.42;

                    half3 subtleGlow = _MidColor.rgb * stressRing + _HotColor.rgb * (pinpoint * 1.9);
                    float outAlpha = saturate(max(pullEnv * intensity * 1.4, (stressRing + pinpoint) * 1.2) * sphereEdgeFade);
                    if (outAlpha <= 0.008) discard;
                    return half4(bgWarped + subtleGlow, outAlpha);
                }

                // =========================================================================
                // 2) FASE FINAL DE SAÍDA (collapseT > 0.44 = últimos 0.70s de 1.25s):
                //    EFEITO TV ANTIGA APAGANDO (LINHAS HORIZONTAIS -> FEIXE -> PONTO -> OFF!)
                // =========================================================================
                if (collapseT > 0.44)
                {
                    float crtNorm = saturate((collapseT - 0.44) / 0.56); // 0 -> 1

                    // Sub-fase A (0.00 -> 0.42): Fechamento vertical das linhas horizontais até um feixe ultrafino!
                    float vertClose = smoothstep(0.0, 0.42, crtNorm);
                    // Sub-fase B (0.42 -> 0.80): O feixe horizontal encolhe da esquerda/direita até um ponto minúsculo!
                    float horizClose = smoothstep(0.42, 0.80, crtNorm);
                    // Sub-fase C (0.80 -> 1.00): Ponto luminoso central pisca forte e apaga!
                    float dotFade = 1.0 - smoothstep(0.80, 1.0, crtNorm);

                    float beamHalfH = lerp(0.32, 0.009, pow(vertClose, 0.72));
                    float beamHalfW = lerp(0.92, 0.022, pow(horizClose, 1.35));

                    // Distorção horizontal do espaço-tempo esmagando o cenário na direção da linha (cy -> 0) e depois para o centro!
                    float distEnv = exp(-abs(cy) / max(0.04, beamHalfH * 1.8)) * smoothstep(beamHalfW + 0.18, beamHalfW * 0.4, abs(cx)) * dotFade;
                    float2 crtWarp = float2(
                        sign(cx) * horizClose * 0.065 * distEnv,
                        sign(cy) * (0.095 * (1.0 - horizClose * 0.5)) * distEnv);
                    crtWarp.y *= _ProjectionParams.x;
                    float2 crtUV = clamp(rawScreenUV + crtWarp, float2(0.002, 0.002), float2(0.998, 0.998));
                    half3 crtBg = SampleSceneColor(crtUV);

                    // Linhas horizontais fechando (scanlines de TV CRT convergindo para cy = 0!)
                    float absY = abs(cy);
                    float absX = abs(cx);
                    float insideWidth = 1.0 - smoothstep(beamHalfW * 0.72, beamHalfW + 0.035, absX);

                    // Bordas superior/inferior fechando como cortina horizontal luminosa
                    float upperLowerLines = exp(-pow((absY - beamHalfH) * 55.0, 2.0)) * insideWidth * (1.0 - horizClose);
                    float scanPattern = 0.55 + 0.45 * sin(cy * 140.0 + _Time.y * 60.0);
                    float crtCurtain = smoothstep(beamHalfH + 0.025, 0.0, absY) * insideWidth * scanPattern * (1.0 - vertClose * 0.65);

                    // Feixe horizontal principal brilhando na cor do ELEMENTO PRINCIPAL!
                    float coreLineH = max(0.006, beamHalfH * 0.35);
                    float mainBeamCore = exp(-absY / coreLineH) * insideWidth * smoothstep(0.08, 0.42, crtNorm) * dotFade;
                    float mainBeamHalo = exp(-absY / max(0.028, beamHalfH * 1.4)) * insideWidth * 0.55 * dotFade;

                    // Ponto central brilhante estilo fósforo de TV antiga piscando antes de sumir!
                    float dotPeak = smoothstep(0.62, 0.82, crtNorm) * dotFade;
                    float phosphorDot = exp(-dist2D * 34.0) * dotPeak * 3.8;
                    float phosphorCross = exp(-absY * 65.0) * exp(-absX * 9.0) * dotPeak * 1.8;

                    // Cor 100% guiada pelo elemento principal da magia (_MidColor halo + _HotColor núcleo!)
                    half3 crtLight =
                        _MidColor.rgb * (crtCurtain * 0.95 + upperLowerLines * 1.65 + mainBeamHalo * 1.35) +
                        _HotColor.rgb * (mainBeamCore * 2.4 + phosphorDot + phosphorCross);

                    float lightStrength = saturate(crtCurtain + upperLowerLines + mainBeamCore + mainBeamHalo * 0.75 + phosphorDot + phosphorCross);
                    float finalAlpha = saturate(max(lightStrength, distEnv * 0.95) * sphereEdgeFade * dotFade);
                    if (finalAlpha <= 0.008) discard;
                    return half4(crtBg + crtLight, finalAlpha);
                }

                // =========================================================================
                // 3) GARGANTUA ATIVO + IMPLOSÃO INICIAL (spawnT 0.86..1.0) + CONTRAÇÃO (collapseT 0..0.44)
                // =========================================================================
                float gravMult = _DiskParams.z;
                float horizonOpen = 1.0;
                float diskOuterScale = 1.0;
                float diskAlphaScale = 1.0;
                float spinSpeed = _DiskParams.x;

                if (collapseT > 0.001)
                {
                    // Contorção em ponto minúsculo (0.0 -> 0.44 de 1.25s): disco + horizonte encolhem torcendo rápido!
                    float c1 = saturate(collapseT / 0.44);
                    float eased = c1 * c1;
                    horizonOpen = lerp(1.0, 0.06, eased);
                    diskOuterScale = lerp(1.0, 0.14, eased);
                    spinSpeed *= lerp(1.0, 4.2, eased);
                    gravMult *= lerp(1.0, 1.55, sin(c1 * 3.14159));
                    flashBoost += eased * 1.4;
                }
                else if (spawnT < 0.999)
                {
                    // Implosão instantânea na singularidade (spawnT 0.86 -> 1.00 = 0.21s)!
                    float imp = saturate((spawnT - 0.86) / 0.14);
                    horizonOpen = smoothstep(0.0, 0.82, imp);
                    diskOuterScale = lerp(0.18, 1.0, smoothstep(0.0, 1.0, imp));
                    diskAlphaScale = smoothstep(0.05, 0.92, imp);
                    spinSpeed *= lerp(2.8, 1.0, imp);
                    flashBoost += sin(imp * 3.14159) * 1.65;
                }

                // Calibração Gargantua: sombra aparente ~0.24, disco fibroso largo de 0.145 até 0.96!
                float rS = 0.095 * max(0.08, horizonOpen);
                float rHorizon = max(0.015, rS * 1.05);
                float rDiskMin = max(rHorizon * 1.44, 0.145 * horizonOpen);
                float rDiskMax = lerp(rDiskMin + 0.04, 0.96, diskOuterScale);

                float3 p = ro + rd * tEnter;
                float3 vel = rd;

                half3 accumColor = 0;
                float transmittance = 1.0;
                bool hitHorizon = false;
                bool hitForeground = false;
                float minDist = 10.0;
                float tMarched = tEnter;
                float diskHalfThick = _DiskParams.y;

                // 72 passos adaptativos: garante que TODO raio complete a geodésica e desenhe ambos os arcos e a faixa frontal!
                [loop]
                for (int i = 0; i < 72; i++)
                {
                    float r2 = dot(p, p);
                    float r = sqrt(r2);
                    minDist = min(minDist, r);

                    if (r <= rHorizon)
                    {
                        hitHorizon = true;
                        break;
                    }
                    if (r > 1.02 && dot(p, vel) > 0.0)
                    {
                        break;
                    }
                    if (tMarched >= tMaxMarch)
                    {
                        hitForeground = (tScene < tExit - 0.01);
                        break;
                    }

                    float stepLen = clamp(r * 0.095, 0.016, 0.068);
                    if (tMarched + stepLen > tMaxMarch)
                        stepLen = max(0.004, tMaxMarch - tMarched);

                    // Geodésica exata de Schwarzschild em velocidade unitária
                    float3 hLocal = cross(p, vel);
                    float h2Local = dot(hLocal, hLocal);
                    float invR2 = 1.0 / max(r2, 0.0012);
                    float invR5 = invR2 * invR2 * sqrt(invR2);
                    float3 accel = (-1.5 * rS * gravMult * h2Local * invR5) * p;

                    float3 nextVel = normalize(vel + accel * stepLen);
                    float3 pNext = p + nextVel * stepLen;

                    // 1) Interseção exata com o plano do disco equatorial (y = 0) — filamentos super visíveis e sem banding!
                    if (p.y * pNext.y <= 0.0 && transmittance > 0.02)
                    {
                        float fracCross = abs(p.y) / (abs(p.y) + abs(pNext.y) + 1e-5);
                        float3 hitP = lerp(p, pNext, fracCross);

                        half3 dCol;
                        float dAlpha;
                        SampleGargantuaDisk(hitP, nextVel, rDiskMin, rDiskMax, spinSpeed, diskAlphaScale, flashBoost, dCol, dAlpha);
                        if (dAlpha > 0.002)
                        {
                            accumColor += transmittance * dCol * dAlpha;
                            transmittance *= (1.0 - dAlpha * 0.90);
                        }
                    }

                    // 2) Névoa volumétrica fina e controlada abraçando o plano do disco (nunca estoura em branco sólido!)
                    float absY = abs(pNext.y);
                    if (absY < diskHalfThick && transmittance > 0.06 && diskAlphaScale > 0.01)
                    {
                        float rad = length(pNext.xz);
                        if (rad > rDiskMin * 0.95 && rad < rDiskMax * 1.02)
                        {
                            float radialN = saturate((rad - rDiskMin) / max(0.02, rDiskMax - rDiskMin));
                            float yFall = 1.0 - (absY / diskHalfThick);
                            yFall *= yFall;
                            float outerFall = 1.0 - smoothstep(0.20, 1.0, radialN);
                            float haloAlpha = saturate(yFall * outerFall * stepLen * 1.85 * diskAlphaScale);
                            half3 haloCol = lerp(_OuterColor.rgb, _MidColor.rgb, 1.0 - radialN) * (0.65 + flashBoost * 0.35);
                            accumColor += transmittance * haloCol * haloAlpha;
                            transmittance *= (1.0 - haloAlpha * 0.42);
                        }
                    }

                    p = pNext;
                    vel = nextVel;
                    tMarched += stepLen;
                }

                // Anel de Fótons ultrafino e suave na borda da sombra negra (tira o aspecto de "bola preta chapada"!)
                float photonSphereR = rS * 1.54;
                float photonRing = exp(-pow((minDist - photonSphereR) * 32.0, 2.0)) * saturate(horizonOpen * 1.2);
                accumColor += transmittance * _HotColor.rgb * (photonRing * (0.85 + flashBoost * 0.65));

                // Lente gravitacional translúcida + leve aura na cor principal do elemento para dar leitura clara da esfera de distorção!
                float3 deflectOS = vel - rd;
                float3 deflectWS = mul((float3x3)unity_ObjectToWorld, deflectOS);
                float2 deflectVS = TransformWorldToViewDir(deflectWS, true).xy;
                deflectVS.y *= _ProjectionParams.x;

                float depthSafety = hitForeground ? smoothstep(0.02, 0.26, tScene - tEnter) : 1.0;
                float deflectMag = length(deflectVS);

                // Bola de distorção gravitacional sutilmente colorida no tom principal do elemento (translúcida, nunca sólida!)
                float lensAngle = atan2(cy, cx);
                float lensSwirl = 0.72 + 0.28 * sin(lensAngle * 3.0 - _Time.y * 2.8 + dist2D * 8.0);
                float domeRim = smoothstep(0.24, 0.82, dist2D) * smoothstep(1.0, 0.74, dist2D) * lensSwirl;
                float einsteinAura = exp(-pow((dist2D - 0.68) * 5.2, 2.0)) * lensSwirl;
                float lensAuraStrength = (domeRim * 0.26 + einsteinAura * 0.24) * sphereEdgeFade * depthSafety * horizonOpen;
                float lensMask = saturate(max(deflectMag * 4.2, lensAuraStrength * 2.4)) * sphereEdgeFade * depthSafety;

                float2 distortedUV = clamp(rawScreenUV + deflectVS * (0.22 * sphereEdgeFade * depthSafety), float2(0.002, 0.002), float2(0.998, 0.998));
                half3 warpedBg = SampleSceneColor(distortedUV) + _MidColor.rgb * (lensAuraStrength * 0.78);

                // Sombra do Horizonte suavemente integrada ao anel de fótons (não parece uma bola plástica colada!)
                float horizonSoftEdge = hitHorizon ? saturate(horizonOpen * (0.94 + photonRing * 0.06)) : 0.0;
                half3 bgCol = lerp(warpedBg, half3(0.0, 0.0, 0.0), horizonSoftEdge);

                half3 finalCol = bgCol * transmittance + accumColor;
                float diskVis = saturate(1.0 - transmittance + length(accumColor) * 0.38);
                float finalAlpha = hitHorizon
                    ? saturate(max(horizonSoftEdge, diskVis))
                    : saturate(max(diskVis, lensMask) * sphereEdgeFade);

                if (finalAlpha <= 0.008) discard;
                return half4(finalCol, finalAlpha);
            }
            ENDHLSL
        }
    }
}
