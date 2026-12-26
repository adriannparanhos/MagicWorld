Shader "Custom/MagicWorld/StylizedSolidSpell"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.48, 0.36, 0.24, 1)
        _ShadowColor ("Shadow Color", Color) = (0.20, 0.14, 0.10, 1)
        [HDR] _CrackColor ("Crack Glow Color", Color) = (4.0, 1.0, 0.1, 1)
        _CrackIntensity ("Crack Intensity", Range(0, 2)) = 0.0
        [HDR] _RimColor ("Rim Color", Color) = (0.6, 0.45, 0.3, 1)
        _NoiseScale ("Noise Scale", Float) = 6.0
        _ScrollSpeed ("Scroll Speed", Float) = 0.0
        _DissolveAmount ("Height Dissolve Amount", Range(0, 1)) = 0.0
        _DissolveRange ("MinY, MaxY, EdgeWidth, Unused", Vector) = (-5.6, 4.2, 0.18, 0.0)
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
                half4 _CrackColor;
                half _CrackIntensity;
                half4 _RimColor;
                float _NoiseScale;
                float _ScrollSpeed;
                half _DissolveAmount;
                float4 _DissolveRange;
            CBUFFER_END

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceViewDir(posInputs.positionWS);
                OUT.posOS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);

                Light mainLight = GetMainLight();
                float ndl = dot(nWS, normalize(mainLight.direction));
                float celBand = smoothstep(-0.08, 0.14, ndl);

                // Variação orgânica de superfície rochosa + rachaduras estilizadas
                float3 samplePos = IN.posOS * max(1.0, _NoiseScale) + float3(0.0, 0.0, _Time.y * _ScrollSpeed * 0.25);
                float n1 = ValueNoise3D(samplePos);
                float n2 = ValueNoise3D(samplePos * 2.15 + 4.7);
                float surfaceVar = lerp(0.84, 1.12, n1);

                half3 litCol = lerp(_ShadowColor.rgb, _BaseColor.rgb, celBand) * surfaceVar;

                // Rachaduras incandescentes (Magma, Sismo, Obsidiana)
                float ridge = 1.0 - abs(n2 * 2.0 - 1.0);
                float crackMask = smoothstep(0.76, 0.94, ridge) * saturate(_CrackIntensity);
                half3 crackGlow = _CrackColor.rgb * crackMask;

                // Rim estilizado sutil
                float fresnel = pow(1.0 - saturate(dot(nWS, vWS)), 3.2);
                half3 rim = _RimColor.rgb * fresnel * 0.35;

                // Dissolução opcional de baixo para cima em brasas (ex: Espada Celestial queimando da ponta ao pomo!)
                if (_DissolveAmount > 0.001)
                {
                    float minY = _DissolveRange.x;
                    float maxY = max(minY + 0.1, _DissolveRange.y);
                    float edgeW = max(0.03, _DissolveRange.z);
                    float normY = saturate((IN.posOS.y - minY) / (maxY - minY));
                    float dissolveField = normY + (n2 - 0.5) * 0.18;
                    float threshold = _DissolveAmount * 1.24 - 0.10;
                    if (dissolveField < threshold) discard;
                    float burnBand = 1.0 - smoothstep(threshold, threshold + edgeW, dissolveField);
                    crackGlow += (_CrackColor.rgb + _RimColor.rgb) * burnBand * 2.6;
                }

                return half4(litCol + crackGlow + rim, 1.0);
            }
            ENDHLSL
        }
    }
}
