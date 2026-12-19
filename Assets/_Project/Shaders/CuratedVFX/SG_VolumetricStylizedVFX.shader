Shader "MagicWorld/CuratedVFX/SG_VolumetricStylizedVFX"
{
    Properties
    {
        [HDR] _BaseColor ("Base Color (HDR)", Color) = (1, 1, 1, 0.85)
        [HDR] _RimColor ("Rim / Volume Color (HDR)", Color) = (1.6, 1.6, 1.6, 1)
        _NoiseScale ("3-Way Noise Scale", Float) = 3.5
        _ScrollSpeed ("Scroll Speed (XY)", Vector) = (0.25, 0.65, 0, 0)
        _DissolveAmount ("Dissolve Amount", Range(0, 1)) = 0.18
        _DepthFadeDistance ("Depth Fade Distance", Float) = 1.25
        _RimPower ("Rim Power", Float) = 2.2
        _UseRadialMask ("Use Radial Billboard Mask (1=Billboard, 0=3D Mesh)", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "VolumetricTransparent"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _RimColor;
                float _NoiseScale;
                float4 _ScrollSpeed;
                float _DissolveAmount;
                float _DepthFadeDistance;
                float _RimPower;
                float _UseRadialMask;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 worldPos    : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float2 uv          : TEXCOORD2;
                float4 screenPos   : TEXCOORD3;
                half4  color       : COLOR;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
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
                OUT.screenPos = ComputeScreenPos(posInputs.positionCS);
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Máscara radial suave para partículas billboard OU fade axial suave para malhas 3D (cones/domos)
                float2 centered = IN.uv * 2.0 - 1.0;
                float radialMask = saturate(1.0 - dot(centered, centered));
                float meshEndFade = smoothstep(0.0, 0.15, IN.uv.y) * smoothstep(1.0, 0.78, IN.uv.y);
                float radial = lerp(meshEndFade, radialMask, _UseRadialMask);

                // 3-way pan procedural noise dissolve
                float t = _Time.y;
                float n1 = Noise2D(IN.uv * _NoiseScale + _ScrollSpeed.xy * t);
                float n2 = Noise2D(IN.uv * (_NoiseScale * 1.7) - float2(_ScrollSpeed.y, -_ScrollSpeed.x) * t * 0.7);
                float n3 = Noise2D((IN.worldPos.xz + IN.worldPos.y) * 0.45 + _ScrollSpeed.xy * t * 0.4);
                float combinedNoise = n1 * 0.45 + n2 * 0.35 + n3 * 0.20;

                float dissolve = smoothstep(_DissolveAmount, _DissolveAmount + 0.35, combinedNoise * radial * 1.45);

                // URP Depth Fade para não cortar bruscamente o terreno
                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float rawSceneDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawSceneDepth, _ZBufferParams);
                float fragEyeDepth = IN.screenPos.w;
                float depthFade = saturate((sceneEyeDepth - fragEyeDepth) / max(0.05, _DepthFadeDistance));

                // Rim / Fresnel estilizado para dar volume de fumaça/vapor denso
                float3 viewDir = normalize(GetCameraPositionWS() - IN.worldPos);
                float rim = pow(1.0 - saturate(abs(dot(normalize(IN.worldNormal), viewDir))), _RimPower);
                float puffShade = saturate(0.55 + radial * 0.45);

                half3 col = (_BaseColor.rgb * IN.color.rgb * puffShade) + (_RimColor.rgb * IN.color.rgb * rim * 0.45);
                half alpha = saturate(dissolve * depthFade * _BaseColor.a * IN.color.a);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
