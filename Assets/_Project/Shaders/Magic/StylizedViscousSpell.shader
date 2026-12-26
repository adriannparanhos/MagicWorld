Shader "Custom/MagicWorld/StylizedViscousSpell"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.30, 0.19, 0.10, 1)
        _ShadowColor ("Shadow Color", Color) = (0.14, 0.08, 0.04, 1)
        [HDR] _HighlightColor ("Wet Specular / Caustic Color", Color) = (1.1, 0.92, 0.78, 1)
        [HDR] _RimColor ("Rim / Glow Color", Color) = (0.55, 0.42, 0.25, 1)
        _WobbleAmp ("Wobble Amplitude", Range(0, 0.25)) = 0.09
        _NoiseScale ("Voronoi Fluid Scale", Float) = 5.5
        _ScrollSpeed ("Flow Scroll Speed", Float) = -2.4
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 viewDirWS  : TEXCOORD1;
                float3 posOS      : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowColor;
                half4 _HighlightColor;
                half4 _RimColor;
                float _WobbleAmp;
                float _NoiseScale;
                float _ScrollSpeed;
            CBUFFER_END

            float2 Hash22(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453);
            }

            float Voronoi2D(float2 uv)
            {
                float2 i = floor(uv);
                float2 f = frac(uv);
                float md = 1.0;
                [unroll]
                for (int y = -1; y <= 1; y++)
                {
                    [unroll]
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 nb = float2(x, y);
                        float2 pt = Hash22(i + nb);
                        pt = 0.5 + 0.42 * sin(_Time.y * 2.8 + 6.2831 * pt);
                        float2 d = nb + pt - f;
                        md = min(md, dot(d, d));
                    }
                }
                return sqrt(md);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float t = _Time.y * (abs(_ScrollSpeed) + 2.5);
                float wave1 = sin(IN.positionOS.x * 7.5 + t * 2.2) * cos(IN.positionOS.y * 6.8 - t * 1.8);
                float wave2 = sin(IN.positionOS.z * 8.4 + t * 3.0);
                float disp = (wave1 * 0.58 + wave2 * 0.42) * _WobbleAmp;

                float3 displacedOS = IN.positionOS.xyz + normalize(IN.normalOS) * disp;
                VertexPositionInputs posInputs = GetVertexPositionInputs(displacedOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(IN.normalOS));
                OUT.viewDirWS = GetWorldSpaceViewDir(posInputs.positionWS);
                OUT.posOS = displacedOS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);

                Light mainLight = GetMainLight();
                float3 lDir = normalize(mainLight.direction);
                float ndl = dot(nWS, lDir);
                float celBand = smoothstep(-0.15, 0.25, ndl);

                // Animated Voronoi fluid caustics / molten lava veins scrolling over the fluid mass
                float2 flowUV = IN.posOS.xz * _NoiseScale + float2(IN.posOS.y * 1.8, _Time.y * _ScrollSpeed);
                float vor = Voronoi2D(flowUV);
                float caustic = smoothstep(0.48, 0.86, vor);
                half3 bodyCol = lerp(_ShadowColor.rgb, _BaseColor.rgb, celBand) * lerp(0.84h, 1.16h, (half)vor);
                bodyCol = lerp(bodyCol, _HighlightColor.rgb, (half)(caustic * 0.38));

                // Glossy wet anime specular highlight
                float3 hDir = normalize(lDir + vWS);
                float spec = smoothstep(0.82, 0.93, saturate(dot(nWS, hDir)));
                half3 wetSpec = _HighlightColor.rgb * spec * 0.90h;

                // Fluid Fresnel rim glow
                float fresnel = pow(1.0 - saturate(dot(nWS, vWS)), 2.5);
                half3 rim = _RimColor.rgb * fresnel * 0.65h;

                return half4(bodyCol + wetSpec + rim, 1.0);
            }
            ENDHLSL
        }
    }
}
