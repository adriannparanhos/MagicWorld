Shader "Custom/MagicWorld/DomainBarrierVeil"
{
    Properties
    {
        [HDR] _LatticeColor ("Domain Runic Lattice HDR", Color) = (0.45, 1.85, 2.60, 1.0)
        _VeilTint ("Subtle Interior Curtain Tint", Color) = (0.12, 0.24, 0.42, 1.0)
        _BarrierParams ("RiseProgressX, ShatterY, PrismShiftZ, AlphaBaseW", Vector) = (1.0, 0.0, 0.0, 0.42)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+16"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "DomainBarrierVeilForward"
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
                half4 _LatticeColor;
                half4 _VeilTint;
                float4 _BarrierParams; // x=rise(0..1), y=shatter(0..1), z=prismShift, w=alphaBase
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float2 Hash22(float2 p)
            {
                return float2(Hash21(p), Hash21(p + 17.13));
            }

            float VoronoiCrack(float2 p)
            {
                float2 g = floor(p);
                float2 f = frac(p);
                float d1 = 8.0, d2 = 8.0;
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 lat = float2(x, y);
                        float dist = length(lat + Hash22(g + lat) * 0.8 - f);
                        if (dist < d1) { d2 = d1; d1 = dist; }
                        else if (dist < d2) { d2 = dist; }
                    }
                }
                return d2 - d1;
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
                OUT.fogFactor = ComputeFogFactor(vpi.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float rise = saturate(_BarrierParams.x);
                float shatter = saturate(_BarrierParams.y);
                float prism = saturate(_BarrierParams.z);
                float alphaBase = saturate(_BarrierParams.w);
                float t = _Time.y;

                // Domain barrier sweeps smoothly upward from floor to sky!
                if (IN.uv.y > rise + 0.04)
                    discard;

                float riseEdge = smoothstep(rise - 0.10, rise, IN.uv.y) * (1.0 - smoothstep(rise, rise + 0.04, IN.uv.y));
                float topFade = 1.0 - smoothstep(0.68, 1.0, IN.uv.y);
                float botBand = 1.0 - smoothstep(0.0, 0.16, IN.uv.y);

                // Clean diamond/arcane lattice grid lines (razor sharp, transparent between lines!)
                float2 gridUv = float2(IN.uv.x * 8.0, IN.uv.y * 5.0 - t * 0.25);
                float diagA = abs(frac(gridUv.x + gridUv.y) - 0.5);
                float diagB = abs(frac(gridUv.x - gridUv.y) - 0.5);
                float lattice = saturate((1.0 - smoothstep(0.0, 0.038, diagA)) + (1.0 - smoothstep(0.0, 0.038, diagB)));

                // Fresnel makes the silhouette rim of the sanctuary dome read cleanly while keeping the center crystal clear!
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);
                float rim = pow(saturate(1.0 - abs(dot(nWS, vWS))), 2.2);

                half3 latCol = _LatticeColor.rgb;
                if (prism > 0.02)
                {
                    half3 rainbow = PrismaticHue(IN.uv.x * 0.45 + IN.uv.y * 0.5 - t * 0.28);
                    latCol = lerp(latCol, rainbow * 2.2, prism * 0.78);
                }

                // Glass-crack shatter effect on dismissal!
                float crackFlash = 0.0;
                float shatterMask = 1.0;
                if (shatter > 0.001)
                {
                    float vEdge = VoronoiCrack(IN.uv * float2(7.0, 5.0));
                    crackFlash = (1.0 - smoothstep(0.01, 0.08, vEdge)) * smoothstep(0.0, 0.35, shatter);
                    float cellHash = Hash21(floor(IN.uv * float2(7.0, 5.0)));
                    shatterMask = step(shatter * 1.15 - 0.15, cellHash);
                }

                float pattern = saturate(lattice * 0.48 + botBand * 0.65 + rim * 0.52 + riseEdge * 1.5 + crackFlash * 1.4);
                half3 col = lerp(_VeilTint.rgb, latCol, saturate(pattern * 1.1));
                col += latCol * (riseEdge * 1.8 + crackFlash * 2.4);

                float alpha = saturate((0.08 + pattern * 0.85) * topFade * alphaBase * shatterMask);
                if (shatter > 0.001) alpha *= (1.0 - smoothstep(0.65, 1.0, shatter));

                col = MixFog(col, IN.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
