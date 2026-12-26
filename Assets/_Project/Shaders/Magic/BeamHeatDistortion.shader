Shader "Custom/MagicWorld/BeamHeatDistortion"
{
    Properties
    {
        _DistortionStrength ("Heat / Energy Distortion", Range(0.0, 0.12)) = 0.042
        _ScrollSpeed ("Upward Shimmer Speed", Float) = 6.5
        _NoiseScale ("Wave Frequency", Float) = 6.5
        [HDR] _GlintColor ("Subtle Edge Glint HDR", Color) = (1.4, 0.9, 0.4, 1.0)
        _AlphaFade ("Global Alpha", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-5"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "BeamHeatDistortionForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 viewDirWS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                float _DistortionStrength;
                float _ScrollSpeed;
                float _NoiseScale;
                half4 _GlintColor;
                float _AlphaFade;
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

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = vpi.positionCS;
                OUT.screenPos = ComputeScreenPos(vpi.positionCS);
                OUT.uv = IN.uv;
                OUT.normalWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(vpi.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float ndotv = saturate(dot(normalize(IN.normalWS), normalize(IN.viewDirWS)));
                float radialMask = pow(ndotv, 1.35) * smoothstep(0.0, 0.25, ndotv);
                float endMask = smoothstep(0.0, 0.05, IN.uv.y) * smoothstep(1.0, 0.90, IN.uv.y);

                float2 nUV = float2(IN.uv.x * _NoiseScale, IN.uv.y * (_NoiseScale * 2.4) - _Time.y * _ScrollSpeed);
                float nA = VNoise(nUV) - 0.5;
                float nB = VNoise(nUV * 1.9 + float2(5.3, -_Time.y * (_ScrollSpeed * 0.7))) - 0.5;

                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float2 offset = float2(nA, nB) * (_DistortionStrength * radialMask * endMask * _AlphaFade);
                float2 distortedUV = clamp(screenUV + offset, float2(0.002, 0.002), float2(0.998, 0.998));

                half3 bg = SampleSceneColor(distortedUV);

                // Brilho sutilíssimo nas ondas de calor/energia (100% translúcido, zero bolha sólida!)
                float waveGlint = pow(saturate(abs(nA + nB) * 1.8), 2.5) * radialMask * 0.14;
                half3 col = bg + _GlintColor.rgb * (waveGlint * _AlphaFade);
                float alpha = saturate(radialMask * endMask * 0.92 * _AlphaFade);
                if (alpha <= 0.01) discard;

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
