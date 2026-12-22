Shader "Custom/MagicWorld/StylizedViscousSpell"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.30, 0.19, 0.10, 1)
        _ShadowColor ("Shadow Color", Color) = (0.14, 0.08, 0.04, 1)
        [HDR] _HighlightColor ("Wet Specular / Gloss Color", Color) = (0.9, 0.78, 0.65, 1)
        [HDR] _RimColor ("Rim / Glow Color", Color) = (0.45, 0.32, 0.18, 1)
        _WobbleAmp ("Wobble Amplitude", Range(0, 0.25)) = 0.08
        _NoiseScale ("Noise Scale", Float) = 5.0
        _ScrollSpeed ("Scroll Speed", Float) = -2.2
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 viewDirWS  : TEXCOORD1;
                float3 posOS      : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowColor;
                half4 _HighlightColor;
                half4 _RimColor;
                float _WobbleAmp;
                float _NoiseScale;
                float _ScrollSpeed;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float t = _Time.y * (abs(_ScrollSpeed) + 2.5);
                float wave1 = sin(IN.positionOS.x * 7.5 + t * 2.1) * cos(IN.positionOS.y * 6.5 - t * 1.7);
                float wave2 = sin(IN.positionOS.z * 8.0 + t * 2.8);
                float disp = (wave1 * 0.6 + wave2 * 0.4) * _WobbleAmp;

                float3 displacedOS = IN.positionOS.xyz + normalize(IN.normalOS) * disp;
                VertexPositionInputs posInputs = GetVertexPositionInputs(displacedOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceViewDir(posInputs.positionWS);
                OUT.posOS = displacedOS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);

                Light mainLight = GetMainLight();
                float3 lDir = normalize(mainLight.direction);
                float ndl = dot(nWS, lDir);
                float celBand = smoothstep(-0.15, 0.25, ndl);

                // Ondulação viscosa na superfície
                float flow = sin(IN.posOS.z * _NoiseScale + _Time.y * _ScrollSpeed * 2.5) * 0.5 + 0.5;
                half3 bodyCol = lerp(_ShadowColor.rgb, _BaseColor.rgb, celBand) * lerp(0.88, 1.12, flow);

                // Brilho úmido (especular anime estilo gota de lama/água/veneno)
                float3 hDir = normalize(lDir + vWS);
                float spec = smoothstep(0.84, 0.94, saturate(dot(nWS, hDir)));
                half3 wetSpec = _HighlightColor.rgb * spec * 0.85;

                // Rim úmido / tóxico
                float fresnel = pow(1.0 - saturate(dot(nWS, vWS)), 2.6);
                half3 rim = _RimColor.rgb * fresnel * 0.55;

                return half4(bodyCol + wetSpec + rim, 1.0);
            }
            ENDHLSL
        }
    }
}
