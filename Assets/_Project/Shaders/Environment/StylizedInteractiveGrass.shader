Shader "Custom/Environment/StylizedInteractiveGrass"
{
    Properties
    {
        _BaseRootColor ("Normal Root Color", Color) = (0.180, 0.420, 0.141, 1)
        _BaseTipColor ("Normal Tip Color", Color) = (0.557, 0.831, 0.220, 1)
        _FrozenRootColor ("Frozen Root Color", Color) = (0.608, 0.796, 1.000, 1)
        _FrozenTipColor ("Frozen Tip Color", Color) = (0.847, 0.953, 1.000, 1)
        _BurnRootColor ("Burning Root Color", Color) = (0.110, 0.065, 0.045, 1)
        _BurnTipColor ("Burning Tip Color (HDR)", Color) = (2.100, 0.700, 0.140, 1)
        _MudColor ("Muddy Color", Color) = (0.290, 0.231, 0.157, 1)
        _WindSpeed ("Wind Speed", Float) = 2.4
        _WindStrength ("Wind Strength", Float) = 0.22
        _PlayerBendRadius ("Player Bend Radius", Float) = 1.65
        _PlayerBendStrength ("Player Bend Strength", Float) = 0.65
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Cull Off

        Pass
        {
            Name "ForwardLitGrass"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float4 _PlayerWorldPos;

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseRootColor;
                half4 _BaseTipColor;
                half4 _FrozenRootColor;
                half4 _FrozenTipColor;
                half4 _BurnRootColor;
                half4 _BurnTipColor;
                half4 _MudColor;
                float _WindSpeed;
                float _WindStrength;
                float _PlayerBendRadius;
                float _PlayerBendStrength;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _SurfaceTint)
                UNITY_DEFINE_INSTANCED_PROP(float, _SurfaceStateId)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv         : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float bendFactor = IN.uv.y * IN.uv.y; // Base fixa (uv.y == 0), ponta flexível

                // 1. Onda senoidal de vento baseada na posição mundial + tempo
                float phase = posWS.x * 0.45 + posWS.z * 0.35 + _Time.y * _WindSpeed;
                float windWave = sin(phase) + 0.35 * sin(phase * 2.3 + 1.1);
                posWS.x += windWave * _WindStrength * bendFactor;
                posWS.z += cos(phase * 0.85) * (_WindStrength * 0.55) * bendFactor;

                // 2. Reação à proximidade do jogador: inclina a grama para fora onde o mago pisa
                float2 toBlade = posWS.xz - _PlayerWorldPos.xz;
                float dist = length(toBlade);
                if (dist < _PlayerBendRadius && dist > 0.001)
                {
                    float push = (1.0 - saturate(dist / _PlayerBendRadius)) * _PlayerBendStrength * bendFactor;
                    float2 dirOut = toBlade / dist;
                    posWS.xz += dirOut * push;
                    posWS.y -= push * 0.45;
                }

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float4 surfTint = UNITY_ACCESS_INSTANCED_PROP(Props, _SurfaceTint);
                float stateId = UNITY_ACCESS_INSTANCED_PROP(Props, _SurfaceStateId);
                half h = saturate(IN.uv.y);

                // Gradiente base (Normal): raiz verde-escura -> ponta verde-amarelada luminosa
                half3 grassCol = lerp(_BaseRootColor.rgb, _BaseTipColor.rgb, h);

                // Flores pontuais (~5% das instâncias têm surfTint.a > 0.5 em estado Normal)
                if (stateId < 0.5 && surfTint.a > 0.5)
                {
                    half flowerMask = smoothstep(0.62, 0.92, h);
                    grassCol = lerp(grassCol, surfTint.rgb, flowerMask);
                }
                else if (stateId > 0.5 && stateId < 1.5)
                {
                    // Wet (1): verde mais saturado e escuro com leve brilho especular na ponta
                    grassCol = lerp(_BaseRootColor.rgb * 0.72, _BaseTipColor.rgb * 0.82, h) + half3(0.08, 0.14, 0.18) * (h * h);
                }
                else if (stateId >= 1.5 && stateId < 2.5)
                {
                    // Frozen (2): branco-gelo e azul cristalino
                    grassCol = lerp(_FrozenRootColor.rgb, _FrozenTipColor.rgb, h);
                }
                else if ((stateId >= 2.5 && stateId < 3.5) || (stateId >= 4.5 && stateId < 5.5))
                {
                    // Burning (3) / Molten (5): base chamuscada escura + pontas incandescentes HDR
                    half flicker = 0.85 + 0.15 * sin(_Time.y * 18.0 + IN.positionWS.x * 3.0);
                    grassCol = lerp(_BurnRootColor.rgb, _BurnTipColor.rgb * flicker, smoothstep(0.25, 0.95, h));
                }
                else if (stateId >= 3.5 && stateId < 4.5)
                {
                    // Muddy (4): marrom-oliva escuro
                    grassCol = lerp(_MudColor.rgb * 0.75, _MudColor.rgb * 1.15, h);
                }
                else if (stateId >= 5.5)
                {
                    // Obsidian (6): cinza-roxo escuro petrificado
                    grassCol = lerp(half3(0.10, 0.08, 0.14), half3(0.22, 0.18, 0.28), h);
                }

                // Iluminação estilizada com sombras suaves e azuladas
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half shadowFactor = lerp(0.55, 1.0, mainLight.shadowAttenuation);
                half3 ambient = SampleSH(float3(0, 1, 0));
                half3 lit = grassCol * (mainLight.color * shadowFactor * 0.85 + ambient * 0.55);

                lit = MixFog(lit, IN.fogFactor);
                return half4(lit, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
