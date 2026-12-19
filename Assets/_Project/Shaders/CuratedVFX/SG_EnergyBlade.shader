Shader "MagicWorld/CuratedVFX/SG_EnergyBlade"
{
    Properties
    {
        [HDR] _CoreColor ("Incandescent Core (HDR)", Color) = (4.0, 3.6, 1.8, 1)
        [HDR] _EdgeColor ("Blade Edge Color (HDR)", Color) = (2.8, 1.2, 0.15, 1)
        _ScrollSpeed ("UV Scroll Speed (XY)", Vector) = (2.2, 0.8, 0, 0)
        _DistortStrength ("UV Distortion Strength", Float) = 0.08
        _FresnelPower ("Fresnel Power", Float) = 2.0
        _DissolveEdge ("Trail Dissolve Edge", Range(0, 1)) = 0.12
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+5" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "EnergyBladeAdditive"
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _EdgeColor;
                float4 _ScrollSpeed;
                float _DistortStrength;
                float _FresnelPower;
                float _DissolveEdge;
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
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(Hash21(i), Hash21(i + float2(1, 0)), f.x),
                    lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), f.x),
                    f.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.worldPos = posInputs.positionWS;
                OUT.worldNormal = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float nDist = Noise(IN.uv * 6.0 + _ScrollSpeed.xy * t);
                float2 distUv = IN.uv + (nDist - 0.5) * _DistortStrength;

                float streak = Noise(float2(distUv.x * 3.0 - t * _ScrollSpeed.x, distUv.y * 10.0 - t * _ScrollSpeed.y));
                float linearFade = smoothstep(_DissolveEdge, _DissolveEdge + 0.45, distUv.y) * smoothstep(1.0, 0.72, distUv.y);
                float coreBand = smoothstep(0.55, 0.05, abs(distUv.x - 0.5) * 2.0);

                float3 viewDir = normalize(GetCameraPositionWS() - IN.worldPos);
                float fresnel = pow(1.0 - saturate(abs(dot(normalize(IN.worldNormal), viewDir))), _FresnelPower);

                half3 col = lerp(_EdgeColor.rgb, _CoreColor.rgb, saturate(coreBand * 0.75 + streak * 0.45));
                col += _EdgeColor.rgb * fresnel * 0.85;
                half alpha = saturate((0.45 + streak * 0.75) * saturate(linearFade + 0.35));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
