Shader "Custom/MagicWorld/VortexScroll"
{
    Properties
    {
        [HDR] _BaseColor ("Base Color (HDR)", Color) = (0.35, 0.88, 0.80, 1.0)
        [HDR] _SecondaryColor ("Secondary Color (HDR)", Color) = (1.0, 1.0, 1.0, 1.0)
        _ScrollSpeed ("Scroll Speed (X=Rot, Y=Rise)", Vector) = (0.8, -1.6, 0, 0)
        _NoiseScale ("Noise Scale", Float) = 4.5
        _FresnelPower ("Fresnel Power", Range(0.5, 8.0)) = 2.4
        _AlphaFade ("Alpha Fade", Range(0.0, 1.0)) = 0.85
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VortexScrollAdditive"
            Blend SrcAlpha One
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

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
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _SecondaryColor;
                float4 _ScrollSpeed;
                float _NoiseScale;
                float _FresnelPower;
                float _AlphaFade;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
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
                float value = 0.0;
                float amp = 0.55;
                value += amp * ValueNoise(p);
                p = p * 2.07 + float2(13.7, 29.3);
                amp *= 0.5;
                value += amp * ValueNoise(p);
                p = p * 2.03 + float2(7.1, 19.9);
                amp *= 0.5;
                value += amp * ValueNoise(p);
                return value;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 scrolledUV = IN.uv * _NoiseScale + _Time.y * _ScrollSpeed.xy;
                half noiseVal = (half)Fbm(scrolledUV);

                half3 nWS = normalize(IN.normalWS);
                half3 vWS = normalize(IN.viewDirWS);
                half ndotv = saturate(abs(dot(nWS, vWS)));
                half fresnel = pow(1.0h - ndotv, (half)_FresnelPower);

                // Fade suave na base (uv.y -> 0) e no topo (uv.y -> 1)
                half vFade = smoothstep(0.0h, 0.22h, (half)IN.uv.y) * smoothstep(1.0h, 0.78h, (half)IN.uv.y);

                half3 color = lerp((half3)_BaseColor.rgb, (half3)_SecondaryColor.rgb, saturate(fresnel * 0.75h + noiseVal * 0.45h));
                half alpha = saturate((noiseVal * 0.85h + fresnel * 0.65h) * vFade * (half)_AlphaFade * (half)_BaseColor.a);

                return half4(color * (0.65h + noiseVal * 0.85h), alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
