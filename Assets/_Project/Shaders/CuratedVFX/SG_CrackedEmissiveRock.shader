Shader "MagicWorld/CuratedVFX/SG_CrackedEmissiveRock"
{
    Properties
    {
        _RockColor ("Base Basalt / Stone Color", Color) = (0.24, 0.21, 0.19, 1)
        _ShadowColor ("Shadow Stone Color", Color) = (0.10, 0.09, 0.12, 1)
        [HDR] _CrackColor ("Emissive Crack Color (HDR)", Color) = (3.2, 0.85, 0.12, 1)
        _CrackScale ("Voronoi Crack Scale", Float) = 3.2
        _CrackWidth ("Crack Width", Range(0.01, 0.35)) = 0.10
        _PulseSpeed ("Crack Pulse Speed", Float) = 2.6
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "CrackedRockForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RockColor;
                half4 _ShadowColor;
                half4 _CrackColor;
                float _CrackScale;
                float _CrackWidth;
                float _PulseSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 worldPos    : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 objPos      : TEXCOORD2;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float VoronoiEdge(float2 uv)
            {
                float2 g = floor(uv);
                float2 f = frac(uv);
                float d1 = 8.0;
                float d2 = 8.0;
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 lat = float2(x, y);
                        float h = Hash21(g + lat);
                        float2 off = float2(h, frac(h * 19.19)) * 0.78 + 0.11;
                        float d = length(lat + off - f);
                        if (d < d1) { d2 = d1; d1 = d; }
                        else if (d < d2) { d2 = d; }
                    }
                }
                return d2 - d1;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.worldPos = posInputs.positionWS;
                OUT.worldNormal = TransformObjectToWorldNormal(IN.normalOS);
                OUT.objPos = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                Light mainLight = GetMainLight();
                float3 n = normalize(IN.worldNormal);
                float ndl = saturate(dot(n, normalize(mainLight.direction)) * 0.5 + 0.5);
                half3 stone = lerp(_ShadowColor.rgb, _RockColor.rgb, smoothstep(0.25, 0.78, ndl));

                // Triplanar-like crack sampling from object space so 3D rocks never stretch UVs
                float e1 = VoronoiEdge(IN.objPos.xz * _CrackScale);
                float e2 = VoronoiEdge(IN.objPos.xy * _CrackScale + float2(5.2, 1.7));
                float edge = min(e1, e2);
                float crackMask = 1.0 - smoothstep(_CrackWidth * 0.35, _CrackWidth, edge);
                float pulse = 0.78 + 0.28 * sin(_Time.y * _PulseSpeed + IN.objPos.y * 4.0);

                float3 viewDir = normalize(GetCameraPositionWS() - IN.worldPos);
                float rim = pow(1.0 - saturate(dot(n, viewDir)), 3.2);

                half3 col = stone + _CrackColor.rgb * (crackMask * pulse) + _CrackColor.rgb * rim * 0.18;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
