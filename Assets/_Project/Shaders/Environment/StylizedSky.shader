Shader "Custom/Environment/StylizedSky"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.227, 0.525, 0.910, 1)
        _MidSkyColor ("Mid Sky Color", Color) = (0.494, 0.769, 1.000, 1)
        _HorizonColor ("Horizon Color", Color) = (0.847, 0.941, 1.000, 1)
        _GroundColor ("Ground Color", Color) = (0.420, 0.560, 0.700, 1)
        _SunColor ("Sun Color", Color) = (1.000, 0.961, 0.800, 1)
        _SunSize ("Sun Size", Range(0.01, 0.25)) = 0.045
        _SunHaloIntensity ("Sun Halo Intensity", Range(0.1, 3.0)) = 0.95
        _CloudColor ("Cloud Color", Color) = (1.0, 0.99, 0.96, 1.0)
        _CloudOpacity ("Cloud Opacity", Range(0.0, 1.0)) = 0.55
        _CloudScale ("Cloud Scale", Range(0.2, 5.0)) = 1.35
        _CloudSpeed ("Cloud Speed", Vector) = (0.012, 0.006, 0, 0)
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "StylizedSkyPass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _MidSkyColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _SunColor;
                half _SunSize;
                half _SunHaloIntensity;
                half4 _CloudColor;
                half _CloudOpacity;
                half _CloudScale;
                float4 _CloudSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 viewDirWS  : TEXCOORD0;
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float cloudFbm(float2 p)
            {
                float v = 0.0;
                float a = 0.52;
                for (int i = 0; i < 4; i++)
                {
                    v += a * valueNoise(p);
                    p = p * 2.05 + float2(13.7, 7.3);
                    a *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.viewDirWS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.viewDirWS);
                float up = dir.y;

                // Gradiente vibrante BotW / Ghibli: horizonte -> meio -> zênite
                half3 skyCol;
                if (up >= 0.0)
                {
                    half tMid = smoothstep(0.0, 0.32, up);
                    half tZen = smoothstep(0.24, 0.88, up);
                    skyCol = lerp(_HorizonColor.rgb, _MidSkyColor.rgb, tMid);
                    skyCol = lerp(skyCol, _ZenithColor.rgb, tZen);
                }
                else
                {
                    half tGnd = smoothstep(0.0, -0.35, up);
                    skyCol = lerp(_HorizonColor.rgb, _GroundColor.rgb, tGnd);
                }

                // Disco solar suave + halo quente alinhado à MainLightDirection
                float3 sunDir = normalize(_MainLightPosition.xyz);
                float sunDot = saturate(dot(dir, sunDir));
                float sunDisc = smoothstep(1.0 - _SunSize * 0.14, 1.0 - _SunSize * 0.04, sunDot);
                float sunHalo = pow(sunDot, 12.0) * 0.45 * _SunHaloIntensity + pow(sunDot, 64.0) * 0.55 * _SunHaloIntensity;
                skyCol += _SunColor.rgb * (sunDisc * 1.45 + sunHalo);

                // Camada sutil de nuvens estilizadas em scrolling lento (procedural)
                if (up > 0.02)
                {
                    float2 cloudUV = (dir.xz / max(0.14, up + 0.08)) * _CloudScale + _Time.y * _CloudSpeed.xy;
                    float n = cloudFbm(cloudUV);
                    float cloudMask = smoothstep(0.54, 0.76, n);
                    float horizonFade = smoothstep(0.02, 0.24, up);
                    half3 litCloud = lerp(_CloudColor.rgb, _SunColor.rgb, saturate(sunDot * 0.35));
                    skyCol = lerp(skyCol, litCloud, cloudMask * horizonFade * _CloudOpacity);
                }

                return half4(skyCol, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
