Shader "MagicWorld/VFX/MagicCircleModular"
{
    Properties
    {
        [HDR] _BaseColor ("Base Color (HDR)", Color) = (1, 1, 1, 1)
        _MainTex ("Main Mask (Runes / Ring)", 2D) = "white" {}
        _NoiseTex ("Energy Noise", 2D) = "white" {}
        _ScrollSpeed ("Scroll Speed", Vector) = (0, 0.5, 0, 0)
        _RotationSpeed ("Rotation Speed", Float) = 0.35
        _Intensity ("Intensity", Float) = 2.0
        _PulseSpeed ("Pulse Speed", Float) = 2.0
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
            Name "UnlitAdditive"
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
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uvMain : TEXCOORD0;
                float2 uvNoise : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _MainTex_ST;
                float4 _NoiseTex_ST;
                float4 _ScrollSpeed;
                float _RotationSpeed;
                float _Intensity;
                float _PulseSpeed;
            CBUFFER_END

            float2 RotateUV(float2 uv, float angle)
            {
                float s;
                float c;
                sincos(angle, s, c);
                float2 centered = uv - 0.5;
                float2 rotated = float2(
                    centered.x * c - centered.y * s,
                    centered.x * s + centered.y * c
                );
                return rotated + 0.5;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uvMain = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.uvNoise = TRANSFORM_TEX(IN.uv, _NoiseTex);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 rotatedUV = RotateUV(IN.uvMain, _Time.y * _RotationSpeed);
                half4 mainSample = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, rotatedUV);

                float2 scrolledNoiseUV = IN.uvNoise + (_Time.y * _ScrollSpeed.xy);
                half4 noiseSample = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, scrolledNoiseUV);

                // Mask supports both grayscale-on-black and alpha-cutout textures
                half luma = dot(mainSample.rgb, half3(0.3333h, 0.3333h, 0.3333h));
                half mask = saturate(luma * mainSample.a);

                // Smooth energy modulation & pulse
                half energy = lerp(0.55h, 1.35h, noiseSample.r);
                half pulse = 0.85h + 0.15h * sin(_Time.y * _PulseSpeed);

                half3 hdrColor = _BaseColor.rgb * (mask * energy * _Intensity * pulse);
                half alpha = saturate(mask * _BaseColor.a);

                return half4(hdrColor, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
