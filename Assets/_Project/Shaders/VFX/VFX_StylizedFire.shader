Shader "MagicWorld/VFX/StylizedFire"
{
    Properties
    {
        _BaseMap ("Flame Wisp Texture", 2D) = "white" {}
        _MainTex ("Main Tex Alias", 2D) = "white" {}
        [HDR] _BaseColor ("Outer Flame HDR Color", Color) = (2.8, 0.72, 0.10, 1.0)
        [HDR] _CoreColor ("Inner Flame Core HDR", Color) = (3.4, 2.5, 0.85, 1.0)
        [HDR] _RimColor ("Rim Lick Glow", Color) = (3.0, 1.2, 0.25, 1.0)
        _ScrollSpeed ("Upward Lick Speed", Float) = 2.6
        _NoiseScale ("Voronoi / Noise Scale", Float) = 4.5
        _DissolveEdge ("Dissolve Edge Sharpness", Range(0.05, 0.5)) = 0.16
        _SoftParticlesFade ("Soft Particle Depth Fade", Range(0.05, 3.0)) = 0.65
        _FresnelPower ("Fresnel Rim Power", Range(1.0, 6.0)) = 2.4
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+10"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "StylizedFirePass"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _CoreColor;
                half4 _RimColor;
                float _ScrollSpeed;
                float _NoiseScale;
                half  _DissolveEdge;
                float _SoftParticlesFade;
                half  _FresnelPower;
            CBUFFER_END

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
                float4 screenPos  : TEXCOORD3;
                float  fogFactor  : TEXCOORD4;
            };

            float2 Hash22(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453);
            }

            float Voronoi(float2 uv)
            {
                float2 i = floor(uv);
                float2 f = frac(uv);
                float minDist = 1.0;
                [unroll]
                for (int y = -1; y <= 1; y++)
                {
                    [unroll]
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 neighbor = float2(x, y);
                        float2 pt = Hash22(i + neighbor);
                        pt = 0.5 + 0.42 * sin(_Time.y * 2.5 + 6.2831 * pt);
                        float2 diff = neighbor + pt - f;
                        minDist = min(minDist, dot(diff, diff));
                    }
                }
                return sqrt(minDist);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.color = IN.color;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.screenPos = ComputeScreenPos(posInputs.positionCS);
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Upward UV scrolling Voronoi turbulence distorting flame wisps so flames lick upward!
                float2 scrollUV1 = IN.uv * _NoiseScale + float2(0.0, -_Time.y * _ScrollSpeed);
                float2 scrollUV2 = IN.uv * (_NoiseScale * 1.7) + float2(0.35 * sin(_Time.y * 1.9), -_Time.y * _ScrollSpeed * 1.45);
                float vor1 = Voronoi(scrollUV1);
                float vor2 = Voronoi(scrollUV2);
                float fireNoise = saturate(vor1 * 0.65 + vor2 * 0.35);

                float2 distortedUV = IN.uv + float2((vor1 - 0.5) * 0.16, (vor2 - 0.5) * 0.10) * saturate(IN.uv.y * 1.25);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, distortedUV);

                // Cel-stepped anime flame dissolve eroded cleanly by particle lifetime alpha (IN.color.a)
                half lifeMask = saturate(IN.color.a);
                half dissolveVal = tex.a * (1.15h - (half)fireNoise * 0.65h);
                half thresh = lerp(0.85h, 0.14h, lifeMask);
                half alpha = smoothstep(thresh, thresh + _DissolveEdge, dissolveVal);

                // Soft Particles (SceneDepth fade to avoid hard ground/wall intersections)
                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float sceneRawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(sceneRawDepth, _ZBufferParams);
                float partEyeDepth = LinearEyeDepth(IN.positionCS.z, _ZBufferParams);
                half softFade = saturate((sceneEyeDepth - partEyeDepth) / max(0.05, _SoftParticlesFade));
                alpha *= softFade;

                clip(alpha - 0.02h);

                // Layered anime flame color ramp (bright white-gold core -> vivid HDR orange -> crimson rim)
                half coreMask = smoothstep(0.45h, 0.85h, dissolveVal * (1.0h - (half)IN.uv.y * 0.45h));
                half3 tint = lerp(_BaseColor.rgb * IN.color.rgb, _CoreColor.rgb, coreMask);

                float3 n = normalize(IN.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(IN.positionWS));
                half fresnel = pow(saturate(1.0h - abs(dot(n, v))), _FresnelPower);
                tint += _RimColor.rgb * fresnel * 0.45h;

                tint = MixFog(tint, IN.fogFactor);
                return half4(tint, saturate(alpha * 0.94h));
            }
            ENDHLSL
        }
    }
}
