Shader "Custom/MagicWorld/TerrainLiquidSurface"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.35, 0.78, 0.95, 0.78)
        _EdgeColor ("Edge / Vein Color", Color) = (0.75, 0.95, 1.0, 0.85)
        _FlowSpeed ("Flow Speed", Float) = 0.65
        _NoiseScale ("Noise Scale", Float) = 3.6
        _VeinIntensity ("Vein / Shimmer Intensity", Float) = 0.45
        _Alpha ("Opacity", Range(0, 1)) = 0.82
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-10"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Offset -2, -2

        Pass
        {
            Name "TerrainLiquidForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EdgeColor;
                float _FlowSpeed;
                float _NoiseScale;
                float _VeinIntensity;
                float _Alpha;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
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
                for (int k = 0; k < 3; k++)
                {
                    v += a * vnoise(p);
                    p = p * 2.07 + float2(13.1, 7.7);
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
                OUT.positionCS = vpi.positionCS;
                OUT.positionWS = vpi.positionWS;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                // Coordenadas centradas (-1..+1) com silhueta líquida orgânica irregular (NUNCA círculo perfeito!)
                float2 centered = IN.uv * 2.0 - 1.0;
                float dist = length(centered);
                float t = _Time.y * _FlowSpeed;

                float2 wuv = IN.positionWS.xz * (0.28 * _NoiseScale);
                float edgeWarp = fbm(wuv * 0.75 + float2(t * 0.25, -t * 0.18));
                float organicDist = dist + (edgeWarp - 0.48) * 0.48;

                // Dissolve suavemente nas bordas irregulares tipo poça/geada/ácido derramado
                float mask = 1.0 - smoothstep(0.46, 0.96, organicDist);
                if (mask <= 0.01) discard;

                // Ondulações internas de líquido / veios de magma / brilho de gelo
                float flowA = fbm(wuv + float2(t * 0.55, t * 0.35));
                float flowB = fbm(wuv * 1.45 - float2(t * 0.42, -t * 0.62));
                float ripple = abs(flowA - flowB);
                float vein = smoothstep(0.18, 0.02, ripple);
                float foam = smoothstep(0.62, 0.88, organicDist) * 0.55;

                half3 col = lerp(_BaseColor.rgb, _EdgeColor.rgb, saturate(vein * _VeinIntensity + foam * 0.65 + flowA * 0.22));
                half alpha = saturate(mask * _Alpha * (0.78 + 0.22 * flowA));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
