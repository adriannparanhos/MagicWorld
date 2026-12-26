Shader "Custom/MagicWorld/ArcaneAstrolabeRing"
{
    Properties
    {
        _MetalColor ("Forged Metal Base Color", Color) = (0.34, 0.28, 0.20, 1.0)
        _ShadowColor ("Forged Metal Shadow Color", Color) = (0.08, 0.06, 0.09, 1.0)
        [HDR] _RuneGlowColor ("Carved Elemental Rune HDR", Color) = (0.45, 2.20, 3.10, 1.0)
        [HDR] _RimColor ("Metallic Specular Rim HDR", Color) = (1.15, 0.96, 0.65, 1.0)
        _RingParams ("RuneSpeedX, PulseY, PrismShiftZ, ModeW", Vector) = (1.8, 1.0, 0.0, 0.0)
        _DissolveAmount ("Shatter Energy Dissolve", Range(0, 1)) = 0.0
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
            Name "AstrolabeForward"
            Cull Off
            ZWrite On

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
                half4 _MetalColor;
                half4 _ShadowColor;
                half4 _RuneGlowColor;
                half4 _RimColor;
                float4 _RingParams; // x=runeSpeed, y=pulse, z=prismShift, w=mode (0=Forged Ring, 1=Elemental Heart Core)
                half _DissolveAmount;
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

            half3 PrismaticHue(float t)
            {
                return 0.5 + 0.5 * cos(6.28318 * (t + float3(0.0, 0.33, 0.67)));
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs vni = GetVertexNormalInputs(IN.normalOS);

                OUT.positionHCS = vpi.positionCS;
                OUT.uv = IN.uv;
                OUT.normalWS = NormalizeNormalPerVertex(vni.normalWS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(vpi.positionWS);
                OUT.posOS = IN.positionOS.xyz;
                OUT.fogFactor = ComputeFogFactor(vpi.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float runeSpeed = _RingParams.x;
                float pulse = max(0.2, _RingParams.y);
                float prism = saturate(_RingParams.z);
                float isCore = step(0.5, _RingParams.w);
                float diss = saturate(_DissolveAmount);
                float t = _Time.y;

                // Sparking arcane dissolve mask for spawn/dismissal
                float dissNoise = VNoise(IN.posOS.xz * 2.2 + IN.posOS.y * 2.6 + float2(3.1, 7.4));
                if (diss > 0.001 && dissNoise < diss)
                    discard;
                float burnEdge = (diss > 0.001) ? (1.0 - smoothstep(diss, diss + 0.14, dissNoise)) : 0.0;

                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);
                float3 lightDir = normalize(float3(0.45, 0.82, 0.35));
                float ndotl = dot(nWS, lightDir) * 0.5 + 0.5;
                float3 halfVec = normalize(lightDir + vWS);
                float spec = pow(saturate(dot(nWS, halfVec)), 28.0);
                float fresnel = pow(saturate(1.0 - abs(dot(nWS, vWS))), 2.6);

                half3 runeCol = _RuneGlowColor.rgb;
                if (prism > 0.02)
                {
                    half3 rainbow = PrismaticHue(IN.uv.x * 0.65 + IN.posOS.y * 0.25 - t * 0.45);
                    runeCol = lerp(runeCol, rainbow * 2.4, prism * 0.78);
                }

                if (isCore > 0.5)
                {
                    // Mode 1: Sculpted Elemental Star-Octahedron Heart Crystal!
                    float facetBands = smoothstep(0.25, 0.85, ndotl);
                    half3 crystalCol = lerp(_ShadowColor.rgb, _MetalColor.rgb, facetBands);
                    float energyVeins = smoothstep(0.42, 0.86, VNoise(IN.posOS.xy * 3.2 + float2(t * 0.8, -t * 1.1)));
                    crystalCol += runeCol * (0.42 + 0.58 * fresnel + energyVeins * 0.48) * pulse;
                    crystalCol += _RimColor.rgb * (spec * 1.4 + fresnel * 0.65);
                    crystalCol += runeCol * (burnEdge * 2.8);
                    crystalCol = MixFog(crystalCol, IN.fogFactor);
                    return half4(crystalCol, 1.0);
                }

                // Mode 0: Forged High-Fantasy Armillary Astrolabe Ring with Glowing Carved Rune Channel!
                // Crisp stylized cel-metallic forged metal shading
                float metalRamp = smoothstep(0.20, 0.65, ndotl) * 0.65 + smoothstep(0.68, 0.92, ndotl) * 0.35;
                half3 col = lerp(_ShadowColor.rgb, _MetalColor.rgb, metalRamp);

                // Engraved metallic sheen & sharp edge specular
                col += _RimColor.rgb * (spec * 1.15 + fresnel * 0.45);

                // Recessed carved rune groove along UV.y in [0.44..0.60] + glowing finial diamond tips!
                float inGroove = smoothstep(0.41, 0.47, IN.uv.y) * (1.0 - smoothstep(0.58, 0.64, IN.uv.y));
                // Procedural astronomical degree ticks + flowing arcane glyphs inside the recessed groove!
                float glyphFlow = IN.uv.x * 14.0 - t * runeSpeed;
                float glyphPattern = smoothstep(0.22, 0.68, sin(glyphFlow) * 0.5 + 0.5)
                                   * (0.55 + 0.45 * VNoise(float2(glyphFlow * 1.6, IN.uv.y * 12.0)));
                float runeStrength = inGroove * (0.48 + 0.95 * glyphPattern) * pulse;

                col = lerp(col, runeCol * (0.92 + 0.45 * glyphPattern), saturate(inGroove * 0.92));
                col += runeCol * (runeStrength * 0.55);

                // Bright sparkling edge during dissolve
                col += runeCol * (burnEdge * 3.0);

                col = MixFog(col, IN.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
