Shader "MagicWorld/VFX/StylizedSmoke"
{
    Properties
    {
        _BaseMap ("Smoke Puff Texture", 2D) = "white" {}
        _MainTex ("Main Tex Alias", 2D) = "white" {}
        _BaseColor ("Lit Smoke Color", Color) = (0.34, 0.32, 0.36, 0.88)
        _ShadowColor ("Volumetric Shadow Belly", Color) = (0.10, 0.09, 0.13, 1.0)
        [HDR] _RimColor ("Rim Backlight / Ember Tint", Color) = (0.62, 0.56, 0.72, 1.0)
        _ScrollSpeed ("Billow Drift Speed", Float) = 0.65
        _NoiseScale ("Billow Noise Scale", Float) = 3.2
        _SoftParticlesFade ("Soft Particle Depth Fade", Range(0.1, 4.0)) = 1.15
        _FresnelPower ("Fresnel Rim Power", Range(1.0, 6.0)) = 2.6
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "StylizedSmokePass"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadowColor;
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

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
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
                // Slow billowing UV drift + soft erosion dissolve
                float n1 = ValueNoise(IN.uv * _NoiseScale + float2(0.18 * _Time.y, -_Time.y * _ScrollSpeed));
                float n2 = ValueNoise(IN.uv * (_NoiseScale * 2.1) - float2(0.22 * _Time.y, _Time.y * _ScrollSpeed * 0.7));
                float billow = n1 * 0.65 + n2 * 0.35;

                float2 warpUV = IN.uv + (billow - 0.5) * 0.08;
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, warpUV);

                // Smooth stylized alpha erosion across lifetime
                half life = saturate(IN.color.a * _BaseColor.a);
                half eroded = smoothstep(lerp(0.75h, 0.12h, life), lerp(0.95h, 0.42h, life), tex.a * (0.82h + (half)billow * 0.36h));

                // Soft Particles depth fade
                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float partEye = LinearEyeDepth(IN.positionCS.z, _ZBufferParams);
                half softFade = saturate((sceneEye - partEye) / max(0.08, _SoftParticlesFade));
                half alpha = eroded * softFade;
                clip(alpha - 0.015h);

                // Directional painterly billow volume shading (sunlit crest + cool shadow belly)
                Light mainLight = GetMainLight();
                half shadeBand = smoothstep(0.28h, 0.78h, tex.r * 0.68h + (half)IN.uv.y * 0.32h + (half)(billow - 0.5) * 0.18h);
                half3 litCol = _BaseColor.rgb * IN.color.rgb * (mainLight.color * 0.75h + half3(0.32h, 0.36h, 0.44h));
                half3 shadCol = _ShadowColor.rgb * IN.color.rgb;
                half3 col = lerp(shadCol, litCol, shadeBand);

                // Subtle Fresnel backlight rim
                float3 n = normalize(IN.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(IN.positionWS));
                half fresnel = pow(saturate(1.0h - abs(dot(n, v))), _FresnelPower);
                col += _RimColor.rgb * fresnel * 0.35h;

                col = MixFog(col, IN.fogFactor);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
