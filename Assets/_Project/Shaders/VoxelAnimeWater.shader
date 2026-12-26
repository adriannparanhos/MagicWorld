Shader "MagicWorld/VoxelAnimeWater"
{
    Properties
    {
        _ShallowColor ("Shallow Crystal Turquoise", Color) = (0.16, 0.88, 0.94, 0.62)
        _DeepColor ("Deep Azure Teal", Color) = (0.04, 0.38, 0.64, 0.82)
        _FoamColor ("Shore Foam Color", Color) = (0.96, 0.99, 1.0, 0.96)
        _CausticColor ("Caustic Sparkle Color", Color) = (0.72, 0.97, 1.0, 1.0)
        _WaveSpeed ("Wave Speed", Float) = 2.2
        _WaveHeight ("Wave Height", Float) = 0.07
        _ElectricIntensity ("Electric Charge (Fulgur)", Range(0.0, 2.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                half4 _CausticColor;
                float _WaveSpeed;
                float _WaveHeight;
                half _ElectricIntensity;
            CBUFFER_END

            float _NightGlowFactor;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);

                float wave = sin(posWS.x * 1.15 + _Time.y * _WaveSpeed) * cos(posWS.z * 1.05 + _Time.y * (_WaveSpeed * 0.82));
                posWS.y += wave * _WaveHeight * step(0.5, IN.normalOS.y);

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(IN.normalOS));
                OUT.color = IN.color;
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 normalWS = normalize(IN.normalWS);
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                Light mainLight = GetMainLight();

                // Reflexo Fresnel cristalino do ceu estilizado
                half fresnel = pow(1.0h - saturate(dot(normalWS, viewDirWS)), 2.4h);
                half3 waterCol = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(0.55h + fresnel * 0.65h));

                // Causticas estilizadas animadas em 2 camadas cruzadas
                float2 wp = IN.positionWS.xz;
                float c1 = sin(wp.x * 1.9 + _Time.y * 1.8) * cos(wp.y * 1.7 - _Time.y * 1.4);
                float c2 = sin((wp.x + wp.y) * 1.3 - _Time.y * 2.1) * cos((wp.x - wp.y) * 1.5 + _Time.y * 1.6);
                half caustic = smoothstep(0.58, 0.84, (c1 + c2) * 0.5 + 0.5);
                waterCol += _CausticColor.rgb * (caustic * 0.28h) + mainLight.color * (fresnel * 0.34h);

                // Espuma clara animada na margem
                float foamWave = 0.09 + 0.04 * sin(_Time.y * 3.0 + wp.x + wp.y);
                float2 edge = min(IN.uv, 1.0 - IN.uv);
                half borderFoam = step(min(edge.x, edge.y), foamWave) * IN.color.a;
                waterCol = lerp(waterCol, _FoamColor.rgb, borderFoam * 0.88h);

                // Descarga eletrica visivel quando conduzindo Fulgur!
                if (_ElectricIntensity > 0.01h)
                {
                    float bolt = smoothstep(0.72, 0.92, abs(sin(wp.x * 3.4 + _Time.y * 24.0) * cos(wp.y * 3.8 - _Time.y * 20.0)));
                    waterCol += half3(0.45, 0.92, 2.8) * (_ElectricIntensity * (0.35 + bolt * 1.4));
                }

                waterCol += half3(0.04h, 0.16h, 0.22h) * (half)_NightGlowFactor;

                half alpha = lerp(_ShallowColor.a, _FoamColor.a, max(borderFoam, fresnel * 0.35h));
                waterCol = MixFog(waterCol, IN.fogFactor);
                return half4(waterCol, alpha);
            }
            ENDHLSL
        }
    }
}
