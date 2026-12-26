Shader "Custom/MagicWorld/DomainMonolith"
{
    Properties
    {
        _StoneColor ("Monolith Stone / Crystal Color", Color) = (0.20, 0.22, 0.28, 1.0)
        _ShadowColor ("Monolith Deep Shadow Color", Color) = (0.05, 0.05, 0.09, 1.0)
        [HDR] _RuneGlowColor ("Carved Vertical Rune HDR", Color) = (0.55, 2.20, 3.20, 1.0)
        [HDR] _RimColor ("Monolith Edge Rim HDR", Color) = (0.85, 1.45, 2.10, 1.0)
        _MonolithParams ("FlowSpeedX, PulseY, PrismShiftZ, CrystalModeW", Vector) = (2.4, 1.0, 0.0, 0.0)
        _DissolveAmount ("Fracture Dissolve", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest+8"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "DomainMonolithForward"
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
                half4 _StoneColor;
                half4 _ShadowColor;
                half4 _RuneGlowColor;
                half4 _RimColor;
                float4 _MonolithParams; // x=flowSpeed, y=pulse, z=prismShift, w=crystalMode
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

                float flowSpeed = _MonolithParams.x;
                float pulse = max(0.2, _MonolithParams.y);
                float prism = saturate(_MonolithParams.z);
                float crystalMode = saturate(_MonolithParams.w);
                float diss = saturate(_DissolveAmount);
                float t = _Time.y;

                // Vertical base-to-top incandescent ash/rune dissolution sweep on Domino Collapse!
                float dNoise = VNoise(IN.posOS.xz * 1.6 + IN.posOS.y * 1.1);
                float dissEdge = 0.0;
                if (diss > 0.001)
                {
                    float verticalFront = IN.uv.y + (dNoise - 0.5) * 0.24;
                    float cutLevel = diss * 1.24 - 0.12;
                    if (verticalFront < cutLevel)
                        discard;
                    dissEdge = 1.0 - smoothstep(cutLevel, cutLevel + 0.16, verticalFront);
                }

                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);
                float3 lightDir = normalize(float3(0.42, 0.85, 0.32));
                float ndotl = dot(nWS, lightDir) * 0.5 + 0.5;
                float3 halfVec = normalize(lightDir + vWS);
                float spec = pow(saturate(dot(nWS, halfVec)), 26.0);
                float fresnel = pow(saturate(1.0 - abs(dot(nWS, vWS))), 2.5);

                // Chiseled anime stone/obsidian/crystal shading with height gradient
                float stoneTex = VNoise(IN.posOS.xy * 1.6 + IN.posOS.z * 1.4);
                float cel = smoothstep(0.24, 0.72, ndotl + (stoneTex - 0.5) * 0.18);
                half3 col = lerp(_ShadowColor.rgb, _StoneColor.rgb, cel);
                col *= lerp(0.75, 1.12, saturate(IN.uv.y * 0.85 + 0.25));

                // Specular + crystalline/metallic Fresnel rim
                col += _RimColor.rgb * (spec * (0.45 + crystalMode * 1.1) + fresnel * (0.35 + crystalMode * 0.55));

                // Carved vertical glowing rune channel (UV.x in [0.44..0.56]) + floating crystal beacon!
                half3 runeCol = _RuneGlowColor.rgb;
                if (prism > 0.02)
                {
                    half3 rainbow = PrismaticHue(IN.uv.y * 1.2 + IN.posOS.x * 0.15 - t * 0.35);
                    runeCol = lerp(runeCol, rainbow * 2.5, prism * 0.80);
                }

                float inRuneChannel = smoothstep(0.42, 0.46, IN.uv.x) * (1.0 - smoothstep(0.54, 0.58, IN.uv.x));
                float runeScroll = IN.uv.y * 16.0 - t * flowSpeed;
                float runePattern = 0.55 + 0.45 * sin(runeScroll);
                float isBeacon = step(0.86, IN.uv.y) * inRuneChannel;

                float runeMix = saturate(inRuneChannel * 0.94);
                col = lerp(col, runeCol * (0.85 + 0.55 * runePattern) * pulse, runeMix);
                col += runeCol * (isBeacon * 0.75 * pulse);

                // Subtle glowing base ground connection
                float baseGlow = (1.0 - smoothstep(0.0, 0.10, IN.uv.y)) * 0.45;
                col += runeCol * baseGlow;

                // Bright shatter burn edge
                col += runeCol * (dissEdge * 3.0);

                col = MixFog(col, IN.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
