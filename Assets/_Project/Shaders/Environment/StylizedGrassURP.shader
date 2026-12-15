Shader "MagicWorld/Environment/StylizedGrassURP"
{
    Properties
    {
        _RootColor ("Cor da Raiz", Color) = (0.14, 0.36, 0.14, 1)
        _TipColorA ("Cor da Ponta (Verde Vivo)", Color) = (0.48, 0.78, 0.20, 1)
        _TipColorB ("Cor da Ponta (Verde Dourado)", Color) = (0.72, 0.85, 0.24, 1)
        _FlowerColorA ("Cor da Flor A", Color) = (0.35, 0.65, 1.0, 1)
        _FlowerColorB ("Cor da Flor B", Color) = (1.0, 0.92, 0.45, 1)
        _PatchScale ("Escala das Manchas de Cor", Range(0.01, 0.5)) = 0.08
        _BladeVariation ("Variacao por Lamina", Range(0.0, 0.4)) = 0.12
        _WindSpeed ("Velocidade do Vento", Range(0.0, 6.0)) = 2.2
        _WindStrength ("Forca do Vento", Range(0.0, 0.6)) = 0.16
        _WindFrequency ("Frequencia da Onda de Vento", Range(0.05, 1.0)) = 0.25
        _WindDirection ("Direcao do Vento (XZ)", Vector) = (1.0, 0.0, 0.4, 0.0)
        _ShadowStrength ("Intensidade da Sombra", Range(0.0, 1.0)) = 0.55
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RootColor;
                half4 _TipColorA;
                half4 _TipColorB;
                half4 _FlowerColorA;
                half4 _FlowerColorB;
                float _PatchScale;
                half _BladeVariation;
                float _WindSpeed;
                float _WindStrength;
                float _WindFrequency;
                float4 _WindDirection;
                half _ShadowStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 color : TEXCOORD2;
                float4 shadowCoord : TEXCOORD3;
                float fogFactor : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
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
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                float3 worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                float heightWeight = IN.color.r * IN.color.r;

                float2 windDir = normalize(_WindDirection.xz + float2(0.0001, 0.0));
                float wavePhase = dot(worldPos.xz, windDir) * _WindFrequency - _Time.y * _WindSpeed + IN.color.b * 3.14159;
                float gust = sin(wavePhase) * 0.65 + sin(wavePhase * 2.13 + 1.4) * 0.35;

                float displacement = gust * _WindStrength * heightWeight;
                worldPos.x += windDir.x * displacement;
                worldPos.z += windDir.y * displacement;
                worldPos.y -= abs(displacement) * 0.25;

                OUT.worldPos = worldPos;
                OUT.positionHCS = TransformWorldToHClip(worldPos);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.color = IN.color;
                OUT.shadowCoord = TransformWorldToShadowCoord(worldPos);
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);

                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float patchNoise = ValueNoise(IN.worldPos.xz * _PatchScale);
                half3 tipColor = lerp(_TipColorA.rgb, _TipColorB.rgb, patchNoise);
                half3 grassColor = lerp(_RootColor.rgb, tipColor, saturate(IN.color.r));

                half bladeTint = 1.0 + (IN.color.b - 0.5) * _BladeVariation;
                grassColor *= bladeTint;

                half3 flowerColor = lerp(_FlowerColorA.rgb, _FlowerColorB.rgb, step(0.5, patchNoise));
                half3 albedo = lerp(grassColor, flowerColor, saturate(IN.color.g));

                float3 normalWS = normalize(IN.normalWS);
                Light mainLight = GetMainLight(IN.shadowCoord);

                half ndotl = saturate(dot(normalWS, mainLight.direction) * 0.5 + 0.5);
                half shadowAtten = lerp(1.0, mainLight.shadowAttenuation, _ShadowStrength);
                half3 directLight = mainLight.color * ndotl * shadowAtten;
                half3 ambientLight = SampleSH(normalWS);

                half3 finalColor = albedo * (directLight + ambientLight);
                finalColor = MixFog(finalColor, IN.fogFactor);

                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }
    }
}