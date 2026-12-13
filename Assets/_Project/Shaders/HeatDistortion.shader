Shader "MagicWorld/VFX/HeatDistortion"
{
    Properties
    {
        [HDR] _BaseColor ("Tint / Alpha Multiplier", Color) = (1, 1, 1, 1)
        _NoiseTex ("Distortion Noise", 2D) = "gray" {}
        _DistortionStrength ("Distortion Strength", Range(0.0, 0.15)) = 0.025
        _ScrollSpeed ("Scroll Speed (XY)", Vector) = (0.12, 0.85, 0, 0)
        _EdgeSoftness ("Radial Mask Softness", Range(0.05, 1.0)) = 0.55
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+50"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "HeatDistortionPass"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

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
                float2 uvNoise : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _NoiseTex_ST;
                float4 _ScrollSpeed;
                float _DistortionStrength;
                float _EdgeSoftness;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.uvNoise = TRANSFORM_TEX(IN.uv, _NoiseTex);
                OUT.screenPos = ComputeScreenPos(OUT.positionHCS);
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                // Smooth radial mask: 1 at center, 0 at quad edges (no square border)
                float distFromCenter = length(IN.uv - 0.5) * 2.0;
                float innerEdge = saturate(1.0 - _EdgeSoftness);
                float radialMask = 1.0 - smoothstep(innerEdge, 1.0, distFromCenter);
                half mask = saturate((half)radialMask * IN.color.a * (half)_BaseColor.a);

                // Animated noise rising along +Y (subtracting _Time.y * _ScrollSpeed.y scrolls texture upward)
                float2 scrollOffset = _ScrollSpeed.xy * _Time.y;
                float2 uvA = IN.uvNoise - scrollOffset;
                float2 uvB = IN.uvNoise * 1.37 - float2(-scrollOffset.x * 0.7, scrollOffset.y * 1.25) + float2(0.31, 0.17);

                half noiseX = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvA).r * 2.0h - 1.0h;
                half noiseY = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvB).r * 2.0h - 1.0h;
                float2 distortion = float2(noiseX, noiseY) * (_DistortionStrength * mask);

                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);
                float2 distortedUV = clamp(screenUV + distortion, 0.001, 0.999);

                half3 sceneColor = SampleSceneColor(distortedUV);
                return half4(sceneColor, mask);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
