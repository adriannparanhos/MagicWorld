Shader "Custom/MagicWorld/WindRibbonWisp"
{
    Properties
    {
        _TintColor ("Tint Color", Color) = (0.85, 1.0, 0.96, 0.72)
        _NoiseScale ("Wisp Noise Scale", Float) = 3.2
        _ScrollSpeed ("Flow Speed", Float) = 4.5
        _WaveAmp ("Wind Wave Amplitude", Range(0.0, 0.45)) = 0.20
        _FrayCutoff ("Fray Erosion", Range(0.0, 0.7)) = 0.24
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+5"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "WindRibbonWispForward"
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
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                float fogFactor : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _TintColor;
                float _NoiseScale;
                float _ScrollSpeed;
                float _WaveAmp;
                float _FrayCutoff;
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

            float Fbm2(float2 p)
            {
                return VNoise(p) * 0.62 + VNoise(p * 2.13 + float2(7.3, 13.7)) * 0.38;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = vpi.positionCS;
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float2 uv = IN.uv;
                float t = _Time.y * _ScrollSpeed;

                // Ondulação sinuosa aerodinâmica ao longo da fita/partícula (elimina 100% o aspecto de "palito reto"!)
                float wave = sin(uv.x * 11.0 - t * 2.2) * _WaveAmp + cos(uv.x * 6.5 - t * 1.4) * (_WaveAmp * 0.45);
                float centerDist = abs((uv.y - 0.5) * 2.0 + wave);

                // Ponta frontal afiada + cauda longa desfiada se dissolvendo em fiapos de vento
                float widthTaper = lerp(0.85, 0.25, uv.x);
                float bodyMask = 1.0 - smoothstep(widthTaper * 0.15, widthTaper, centerDist);

                // Fade suave na cabeça (u=0) e dissolução longa na cauda (u=1)
                float lenMask = smoothstep(0.0, 0.16, uv.x) * smoothstep(1.0, 0.12, uv.x);

                // Ruído FBM alongado horizontalmente: cria fiapos soltos e rasgos de vento!
                float wispNoise = Fbm2(float2(uv.x * _NoiseScale * 2.4 - t * 0.9, uv.y * _NoiseScale * 1.4));
                float frayMask = smoothstep(_FrayCutoff, _FrayCutoff + 0.42, wispNoise * (1.15 - uv.x * 0.45));

                float finalMask = bodyMask * lenMask * frayMask;
                if (finalMask <= 0.015) discard;

                // Núcleo levemente mais brilhante no centro da corrente de ar
                float coreBoost = smoothstep(0.65, 0.0, centerDist) * 0.45;
                half3 col = IN.color.rgb * _TintColor.rgb * (1.0 + coreBoost);
                half alpha = saturate(finalMask * IN.color.a * _TintColor.a);
                col = MixFog(col, IN.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
