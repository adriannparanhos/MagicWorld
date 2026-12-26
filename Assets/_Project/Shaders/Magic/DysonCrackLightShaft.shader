Shader "Custom/MagicWorld/DysonCrackLightShaft"
{
    Properties
    {
        [HDR] _PrimaryColor ("Inner Shaft Color", Color) = (0.55, 0.94, 1.0, 1.0)
        [HDR] _SecondaryColor ("Outer Shaft Tint", Color) = (1.0, 0.80, 0.30, 1.0)
        _FlowSpeed ("Outward Stream Speed", Float) = 2.6
        _OverloadPhase ("Overload Phase (0..1)", Range(0, 1)) = 0.0
        _Opacity ("Opacity", Range(0, 1)) = 0.42
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+18"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "DysonVolumetricGodRays"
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
                half4 _PrimaryColor;
                half4 _SecondaryColor;
                float _FlowSpeed;
                float _OverloadPhase;
                float _Opacity;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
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

                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);
                // Dissolve a lateral dos feixes em god-rays volumétricos suaves (ZERO cones sólidos!)
                float softCone = pow(saturate(abs(dot(nWS, vWS))), 1.85);

                // uv.y = 0 junto à fenda interna da estrela -> 1 na ponta externa desaparecendo no ar
                float lenFade = smoothstep(0.0, 0.12, IN.uv.y) * pow(saturate(1.0 - IN.uv.y), 1.85);

                float t = _Time.y * _FlowSpeed * (1.0 + _OverloadPhase * 2.2);
                float stream = Noise2D(float2(IN.uv.x * 6.0, IN.uv.y * 4.5 - t));
                float flicker = 0.78 + 0.28 * sin(_Time.y * (7.5 + _OverloadPhase * 20.0) + IN.uv.x * 18.0);

                float mask = softCone * lenFade * (0.45 + 0.55 * stream) * flicker;
                half3 col = lerp(_PrimaryColor.rgb, _SecondaryColor.rgb, IN.uv.y * 0.75);
                col += half3(0.85, 0.95, 1.15) * pow(saturate(1.0 - IN.uv.y), 3.0) * (0.55 + _OverloadPhase * 1.45);

                float alpha = saturate(mask * _Opacity * (1.0 + _OverloadPhase * 0.95));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
