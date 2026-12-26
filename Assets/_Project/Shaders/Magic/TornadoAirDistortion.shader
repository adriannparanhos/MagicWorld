Shader "Custom/MagicWorld/TornadoAirDistortion"
{
    Properties
    {
        _DistortionStrength ("Air Refraction Strength", Range(0.0, 0.12)) = 0.032
        _ScrollParams ("SpinX, RiseY, TwistZ, NoiseW", Vector) = (3.4, 2.4, 2.8, 3.8)
        _GlintColor ("Subtle Wind Glint", Color) = (0.85, 0.96, 1.0, 0.14)
        _SwayParams ("SwayAmpX, SwaySpeedY, UnusedZ, UnusedW", Vector) = (0.48, 3.2, 0.0, 0.0)
        _RevealParams ("MinHeight01X, MaxHeight01Y, GlobalAlphaZ, PinchW", Vector) = (0.0, 1.0, 1.0, 1.0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+30"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "TornadoAirRefraction"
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
                float4 _ScrollParams;
                half4 _GlintColor;
                float4 _SwayParams;
                float4 _RevealParams;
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

                float3 pos = IN.positionOS.xyz;
                float t = _Time.y * _SwayParams.y;
                float hNorm = saturate(pos.y / 17.5);
                float swayEnv = sin(hNorm * 3.14159) * _SwayParams.x;
                pos.x += sin(t + pos.y * 0.36) * swayEnv;
                pos.z += cos(t * 0.85 + pos.y * 0.31) * swayEnv;

                VertexPositionInputs vpi = GetVertexPositionInputs(pos);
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
                float edgeSoft = smoothstep(0.0, 0.42, ndotv);
                float vertSoft = smoothstep(0.0, 0.12, IN.uv.y) * smoothstep(1.0, 0.78, IN.uv.y);

                float2 hUV = float2(
                    (IN.uv.x * 2.0 + IN.uv.y * _ScrollParams.z) * _ScrollParams.w - _Time.y * _ScrollParams.x,
                    IN.uv.y * (_ScrollParams.w * 0.85) - _Time.y * _ScrollParams.y
                );

                float n1 = VNoise(hUV);
                float n2 = VNoise(hUV * 2.15 + float2(-_Time.y * 2.4, _Time.y * 1.6));

                // Vetor de refração espiralado (ondula o céu, nuvens e árvores atrás do vento!)
                float2 refractVec = float2(n1 - 0.5, n2 - 0.5) * 2.0;
                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float aboveMin = smoothstep(_RevealParams.x - 0.08, _RevealParams.x + 0.10, IN.uv.y);
                float belowMax = 1.0 - smoothstep(_RevealParams.y - 0.10, _RevealParams.y + 0.08, IN.uv.y);
                float mask = edgeSoft * vertSoft * smoothstep(0.25, 0.75, n1 * 0.6 + n2 * 0.4) * aboveMin * belowMax * saturate(_RevealParams.z);
                if (mask <= 0.01) discard;

                float2 distortedUV = clamp(screenUV + refractVec * (_DistortionStrength * mask), float2(0.003, 0.003), float2(0.997, 0.997));
                half3 bg = SampleSceneColor(distortedUV);

                // Sutil reflexo translúcido de rajada de ar apenas nas cristas mais rápidas (sem jamais virar bola sólida!)
                float glint = smoothstep(0.68, 0.94, n2) * (1.0 - ndotv) * _GlintColor.a;
                half3 col = bg + _GlintColor.rgb * glint;
                return half4(col, saturate(mask * 0.92));
            }
            ENDHLSL
        }
    }
}
