Shader "MagicWorld/AnimeProceduralSky"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.18, 0.24, 0.42, 1)
        _HorizonColor ("Horizon Color", Color) = (0.86, 0.62, 0.50, 1)
        _GroundColor ("Ground Color", Color) = (0.14, 0.16, 0.24, 1)
        _SunDirection ("Sun Direction", Vector) = (0.4, 0.28, 0.85, 0)
        _SunColor ("Sun Color", Color) = (1.0, 0.84, 0.62, 1)
        _SunSize ("Sun Disc Size", Range(0.01, 0.15)) = 0.045
        _MoonDirection ("Moon Direction", Vector) = (-0.4, 0.55, -0.72, 0)
        _MoonColor ("Moon Color", Color) = (0.84, 0.92, 1.0, 1)
        _MoonSize ("Moon Disc Size", Range(0.02, 0.18)) = 0.085
        _NightFactor ("Night Factor", Range(0, 1)) = 0.0
        _StarDensity ("Star Density", Range(20, 140)) = 72.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                float4 _SunDirection;
                half4 _SunColor;
                float _SunSize;
                float4 _MoonDirection;
                half4 _MoonColor;
                float _MoonSize;
                half  _NightFactor;
                float _StarDensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirWS      : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dirWS = IN.positionOS.xyz;
                return OUT;
            }

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.dirWS);
                float h = dir.y;

                // Gradiente estilizado Anime (Zenith -> Horizon -> Ground)
                half upT = saturate(pow(max(0.0, h), 0.55));
                half3 skyCol = lerp(_HorizonColor.rgb, _ZenithColor.rgb, upT);
                half downT = saturate(-h * 3.5);
                skyCol = lerp(skyCol, _GroundColor.rgb, downT);

                // Disco solar suave de penumbra
                float3 sunDir = normalize(_SunDirection.xyz);
                float sunDot = dot(dir, sunDir);
                float sunAngle = acos(clamp(sunDot, -1.0, 1.0));
                half sunDisc = smoothstep(_SunSize, _SunSize * 0.72, sunAngle);
                half sunHalo = pow(saturate(sunDot), 18.0) * 0.45h;
                skyCol += _SunColor.rgb * (sunDisc * 1.15h + sunHalo) * (1.0h - _NightFactor * 0.85h);

                // Lua estilizada grande com halo suave à noite
                float3 moonDir = normalize(_MoonDirection.xyz);
                float moonDot = dot(dir, moonDir);
                float moonAngle = acos(clamp(moonDot, -1.0, 1.0));
                half moonDisc = smoothstep(_MoonSize, _MoonSize * 0.84, moonAngle);
                half moonHalo = pow(saturate(moonDot), 28.0) * 0.55h;
                skyCol += _MoonColor.rgb * (moonDisc * 1.35h + moonHalo) * saturate(_NightFactor * 1.35h);

                // Estrelas cintilantes procedurais visíveis acima do horizonte à noite
                if (_NightFactor > 0.05h && h > 0.02)
                {
                    float3 starCell = floor(dir * _StarDensity);
                    float rnd = Hash31(starCell);
                    if (rnd > 0.968)
                    {
                        float twinkle = 0.55 + 0.45 * sin(_Time.y * (2.5 + rnd * 6.0) + rnd * 62.8);
                        float starMask = smoothstep(0.02, 0.22, h) * twinkle * _NightFactor * (1.0 - moonDisc);
                        half3 starTint = lerp(half3(0.85h, 0.92h, 1.0h), half3(1.0h, 0.92h, 0.72h), frac(rnd * 17.3));
                        skyCol += starTint * (half)(starMask * 1.25);
                    }
                }

                return half4(skyCol, 1.0h);
            }
            ENDHLSL
        }
    }
}
