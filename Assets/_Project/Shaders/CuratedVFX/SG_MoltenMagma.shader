Shader "MagicWorld/CuratedVFX/SG_MoltenMagma"
{
    Properties
    {
        [HDR] _MagmaColor ("Magma Color (HDR)", Color) = (2.8, 0.72, 0.08, 1)
        [HDR] _HotCoreColor ("Hot Core Color (HDR)", Color) = (4.5, 2.2, 0.45, 1)
        _RockColor ("Crust Rock Color", Color) = (0.14, 0.08, 0.06, 1)
        _ScrollSpeed ("Scroll Speed (XY)", Vector) = (0.18, 0.25, 0, 0)
        _NoiseScale ("Voronoi / Noise Scale", Float) = 4.5
        _BubbleAmp ("Vertex Bubble Amplitude", Float) = 0.16
        _BubbleSpeed ("Vertex Bubble Speed", Float) = 2.4
        _HeightThreshold ("Height Crust Threshold", Range(0, 1)) = 0.45
        _FresnelPower ("Fresnel Power", Float) = 2.6
        _PulseSpeed ("Pulse Speed", Float) = 2.8
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "ForwardUnlit"
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _MagmaColor;
                half4 _HotCoreColor;
                half4 _RockColor;
                float4 _ScrollSpeed;
                float _NoiseScale;
                float _BubbleAmp;
                float _BubbleSpeed;
                float _HeightThreshold;
                float _FresnelPower;
                float _PulseSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 worldPos    : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float2 uv          : TEXCOORD2;
                float  dispHeight  : TEXCOORD3;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    v += a * ValueNoise(p);
                    p = p * 2.07 + float2(13.1, 7.7);
                    a *= 0.5;
                }
                return v;
            }

            float Voronoi(float2 uv)
            {
                float2 g = floor(uv);
                float2 f = frac(uv);
                float minDist = 1.0;
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 lattice = float2(x, y);
                        float h = Hash21(g + lattice);
                        float2 offset = 0.5 + 0.42 * sin(_Time.y * 1.3 + 6.2831 * float2(h, frac(h * 17.3)));
                        float d = length(lattice + offset - f);
                        minDist = min(minDist, d);
                    }
                }
                return minDist;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float t = _Time.y * _BubbleSpeed;
                float2 sampleUv = IN.positionOS.xz * (_NoiseScale * 0.55) + _ScrollSpeed.xy * _Time.y;
                float n = Fbm(sampleUv + float2(sin(t * 0.6), cos(t * 0.5)) * 0.35);
                float bubble = sin(IN.positionOS.x * 5.0 + t) * cos(IN.positionOS.z * 5.0 - t * 0.8) * 0.5 + 0.5;
                float disp = (n * 0.65 + bubble * 0.35) * _BubbleAmp;

                float3 displacedOS = IN.positionOS.xyz + IN.normalOS * disp;
                VertexPositionInputs posInputs = GetVertexPositionInputs(displacedOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.worldPos = posInputs.positionWS;
                OUT.worldNormal = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                OUT.dispHeight = saturate(n * 0.7 + bubble * 0.3);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 flowUv = IN.worldPos.xz * (_NoiseScale * 0.35) + _ScrollSpeed.xy * _Time.y;
                float vor = Voronoi(flowUv);
                float fbm = Fbm(flowUv * 1.4 - _ScrollSpeed.xy * _Time.y * 0.7);
                float heatMask = saturate(smoothstep(_HeightThreshold - 0.18, _HeightThreshold + 0.25, vor * 0.7 + fbm * 0.55 + IN.dispHeight * 0.25));

                float3 viewDir = normalize(GetCameraPositionWS() - IN.worldPos);
                float fresnel = pow(1.0 - saturate(dot(normalize(IN.worldNormal), viewDir)), _FresnelPower);
                float pulse = 0.82 + 0.28 * sin(_Time.y * _PulseSpeed + fbm * 6.0);

                half3 molten = lerp(_MagmaColor.rgb, _HotCoreColor.rgb, saturate(vor * 1.35 * pulse));
                half3 col = lerp(_RockColor.rgb, molten * pulse, heatMask);
                col += _MagmaColor.rgb * fresnel * 0.55 * pulse;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
