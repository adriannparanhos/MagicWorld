Shader "MagicWorld/VoxelAnimeWater"
{
    Properties
    {
        _ShallowColor ("Shallow Turquoise", Color) = (0.18, 0.82, 0.88, 0.72)
        _DeepColor ("Deep Teal", Color) = (0.06, 0.36, 0.58, 0.86)
        _FoamColor ("Shore Foam Color", Color) = (0.92, 0.98, 1.0, 0.95)
        _WaveSpeed ("Wave Speed", Float) = 2.0
        _WaveHeight ("Wave Height", Float) = 0.08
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
                float _WaveSpeed;
                float _WaveHeight;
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

                // Ondulação sutil estilo anime na superfície superior
                float wave = sin(posWS.x * 1.4 + _Time.y * _WaveSpeed) * cos(posWS.z * 1.2 + _Time.y * (_WaveSpeed * 0.85));
                posWS.y += wave * _WaveHeight * step(0.5, IN.normalOS.y);

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(IN.normalOS));
                OUT.color = IN.color; // color.a = shoreFoam mask (1 perto da margem)
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 normalWS = normalize(IN.normalWS);
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                Light mainLight = GetMainLight();

                // Reflexo Fresnel estilizado do céu
                half fresnel = pow(1.0h - saturate(dot(normalWS, viewDirWS)), 2.5h);
                half3 waterCol = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(0.45h + fresnel * 0.7h));

                // Faixas suaves de brilho na superfície + reflexo solar/lunar
                float ripple = sin(IN.positionWS.x * 2.8 + _Time.y * 2.2) * sin(IN.positionWS.z * 2.6 - _Time.y * 1.8);
                half shimmer = step(0.72, ripple) * 0.18h;
                waterCol += mainLight.color * (shimmer + fresnel * 0.28h);

                // Espuma clara animada onde encosta nos blocos da margem (IN.color.a > 0.5)
                float foamWave = 0.08 + 0.04 * sin(_Time.y * 3.0 + IN.positionWS.x + IN.positionWS.z);
                float2 edge = min(IN.uv, 1.0 - IN.uv);
                half borderFoam = step(min(edge.x, edge.y), foamWave) * IN.color.a;
                waterCol = lerp(waterCol, _FoamColor.rgb, borderFoam * 0.85h);

                // Leve brilho bioluminescente turquesa à noite
                waterCol += half3(0.04h, 0.14h, 0.18h) * (half)_NightGlowFactor;

                half alpha = lerp(_DeepColor.a, _FoamColor.a, borderFoam);
                waterCol = MixFog(waterCol, IN.fogFactor);
                return half4(waterCol, alpha);
            }
            ENDHLSL
        }
    }
}
