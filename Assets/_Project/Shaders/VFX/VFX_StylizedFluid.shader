Shader "MagicWorld/VFX/StylizedFluid"
{
    Properties
    {
        _BaseMap ("Fluid Splash Texture", 2D) = "white" {}
        _MainTex ("Main Tex Alias", 2D) = "white" {}
        _BaseColor ("Fluid Body Color", Color) = (0.14, 0.72, 0.96, 0.90)
        _DeepColor ("Fluid Shadow / Core Color", Color) = (0.04, 0.28, 0.56, 1.0)
        [HDR] _RimColor ("Foam / Magma Rim Glow", Color) = (0.85, 0.96, 1.0, 1.0)
        _ScrollSpeed ("Flow Ripple Speed", Float) = 2.2
        _NoiseScale ("Voronoi Fluid Scale", Float) = 5.0
        _SoftParticlesFade ("Soft Particle Depth Fade", Range(0.05, 3.0)) = 0.60
        _FresnelPower ("Wet Fresnel Power", Range(1.0, 6.0)) = 2.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+5"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "StylizedFluidPass"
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
                half4 _DeepColor;
                half4 _RimColor;
                float _ScrollSpeed;
                float _NoiseScale;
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
                float md = 1.0;
                [unroll]
                for (int y = -1; y <= 1; y++)
                {
                    [unroll]
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 nb = float2(x, y);
                        float2 pt = Hash22(i + nb);
                        pt = 0.5 + 0.45 * sin(_Time.y * 3.0 + 6.2831 * pt);
                        float2 d = nb + pt - f;
                        md = min(md, dot(d, d));
                    }
                }
                return sqrt(md);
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
                // Scrolling liquid Voronoi caustics + glossy surface refraction warp
                float vor = Voronoi(IN.uv * _NoiseScale + float2(_Time.y * _ScrollSpeed * 0.45, -_Time.y * _ScrollSpeed));
                float2 flowUV = IN.uv + (vor - 0.5) * 0.075;
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, flowUV);

                // Crisp anime liquid edge clipping + lifetime fade
                half life = saturate(IN.color.a * _BaseColor.a);
                half alpha = smoothstep(lerp(0.72h, 0.16h, life), lerp(0.86h, 0.34h, life), tex.a * (0.95h + (half)(0.5 - vor) * 0.25h));

                // Soft Particles depth intersection fade
                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float partEye = LinearEyeDepth(IN.positionCS.z, _ZBufferParams);
                half softFade = saturate((sceneEye - partEye) / max(0.05, _SoftParticlesFade));
                alpha *= softFade;
                clip(alpha - 0.02h);

                // Caustic/vein highlight band + wet glossy rim (works for Aqua, Lutum, Vulcan & Miasma!)
                half causticBand = smoothstep(0.55h, 0.85h, (half)vor);
                half3 col = lerp(_DeepColor.rgb, _BaseColor.rgb, saturate(tex.r * 0.75h + 0.25h)) * IN.color.rgb;
                col = lerp(col, _RimColor.rgb, causticBand * 0.48h);

                float3 n = normalize(IN.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(IN.positionWS));
                half fresnel = pow(saturate(1.0h - abs(dot(n, v))), _FresnelPower);
                col += _RimColor.rgb * fresnel * 0.52h;

                col = MixFog(col, IN.fogFactor);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
