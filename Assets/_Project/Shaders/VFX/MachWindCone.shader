Shader "MagicWorld/VFX/MachWindCone"
{
    Properties
    {
        _BaseColor ("Tint Color", Color) = (0.78, 0.94, 1.0, 1.0)
        _RimColor ("Edge Wind Color", Color) = (0.92, 0.98, 1.0, 1.0)
        _Alpha ("Opacity", Range(0.0, 0.5)) = 0.22
        _FresnelPower ("Fresnel Power", Range(0.5, 6.0)) = 2.2
        _ScrollSpeed ("Wind Scroll Speed", Float) = 6.5
        _StreakFreq ("Streak Density", Float) = 14.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+20"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "MachWindConePass"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _RimColor;
                half  _Alpha;
                half  _FresnelPower;
                float _ScrollSpeed;
                float _StreakFreq;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.12);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                // Subtle high-speed aerodynamic flutter along cone shell
                float3 posOS = IN.positionOS.xyz;
                float flutter = sin(_Time.y * 28.0 + IN.uv.y * 12.0 + IN.uv.x * 6.28318) * 0.015 * IN.uv.y;
                posOS += IN.normalOS * flutter;

                VertexPositionInputs posInputs = GetVertexPositionInputs(posOS);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 n = normalize(IN.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // Soft Fresnel edge mask so the center stays crystal clear and NEVER blocks vision
                half ndotv = abs(dot(n, v));
                half fresnel = pow(saturate(1.0h - ndotv), _FresnelPower);

                // Scrolling wind-streak ribbons flowing backward along the cone
                float2 streakUV1 = float2(IN.uv.x * _StreakFreq, IN.uv.y * 2.2 - _Time.y * _ScrollSpeed);
                float2 streakUV2 = float2(IN.uv.x * (_StreakFreq * 0.55) + 1.7, IN.uv.y * 3.4 - _Time.y * (_ScrollSpeed * 1.35));
                float n1 = ValueNoise(streakUV1);
                float n2 = ValueNoise(streakUV2);
                float streaks = smoothstep(0.32, 0.82, n1 * 0.62 + n2 * 0.38);

                // Soft axial fade at both tip (uv.y = 0) and trailing rim (uv.y = 1)
                half tipFade = smoothstep(0.02h, 0.24h, (half)IN.uv.y);
                half tailFade = smoothstep(1.00h, 0.38h, (half)IN.uv.y);
                half axialMask = tipFade * tailFade;

                // Subtle shock-ring band near nose of cone
                half ringBand = smoothstep(0.28h, 0.16h, abs((half)IN.uv.y - 0.22h)) * 0.55h;

                half finalMask = saturate((fresnel * 0.85h + ringBand) * (0.45h + streaks * 0.75h)) * axialMask;
                half alpha = clamp(finalMask * _Alpha * 1.35h, 0.0h, 0.30h);

                // Strictly LDR clamped colors (NO HDR Bloom blowout!)
                half3 col = lerp(_BaseColor.rgb, _RimColor.rgb, saturate(fresnel + ringBand));
                col = min(col, half3(0.96h, 0.99h, 1.0h));

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
