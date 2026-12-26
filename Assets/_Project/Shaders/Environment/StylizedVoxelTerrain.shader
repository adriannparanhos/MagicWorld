Shader "Custom/Environment/StylizedVoxelTerrain"
{
    Properties
    {
        [Header(Poly Haven PBR Albedo and Normal Maps)]
        _GrassMap ("Grass PBR Albedo (Poly Haven)", 2D) = "white" {}
        _GrassBump ("Grass PBR Normal", 2D) = "bump" {}
        _RockMap ("Cliff Rock PBR Albedo (Poly Haven)", 2D) = "white" {}
        _RockBump ("Cliff Rock PBR Normal", 2D) = "bump" {}
        _DirtMap ("Dirt Path PBR Albedo (Poly Haven)", 2D) = "white" {}
        _DirtBump ("Dirt Path PBR Normal", 2D) = "bump" {}

        [Header(World UV Tiling and Splatmap Tuning)]
        _GrassTiling ("Grass World Tiling", Float) = 0.14
        _RockTiling ("Rock World Tiling", Float) = 0.12
        _DirtTiling ("Dirt World Tiling", Float) = 0.18
        _BumpStrength ("Normal Map Strength", Range(0.0, 1.5)) = 0.65

        [Header(Stylized Anime Color Grading)]
        _GrassColorA ("Lush Meadow Tint A", Color) = (0.34, 0.66, 0.24, 1)
        _GrassColorB ("Sunlit Meadow Tint B", Color) = (0.48, 0.74, 0.28, 1)
        _DirtColor ("Warm Dirt Path Tint", Color) = (0.58, 0.45, 0.32, 1)
        _RockColor ("Mossy Cliff Rock Tint", Color) = (0.52, 0.56, 0.60, 1)
        _ShadowTint ("Cool Anime Shadow Tint", Color) = (0.34, 0.44, 0.62, 1)
        _SlopeThreshold ("Cliff Slope Threshold", Range(0.45, 0.90)) = 0.73
        _VertexColorBlend ("Biome Vertex Blend", Range(0.0, 0.5)) = 0.12
        _NoiseScale ("Macro Splat Noise Scale", Range(0.005, 0.15)) = 0.035
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_GrassMap); SAMPLER(sampler_GrassMap);
            TEXTURE2D(_GrassBump); SAMPLER(sampler_GrassBump);
            TEXTURE2D(_RockMap); SAMPLER(sampler_RockMap);
            TEXTURE2D(_RockBump); SAMPLER(sampler_RockBump);
            TEXTURE2D(_DirtMap); SAMPLER(sampler_DirtMap);
            TEXTURE2D(_DirtBump); SAMPLER(sampler_DirtBump);

            CBUFFER_START(UnityPerMaterial)
                float _GrassTiling;
                float _RockTiling;
                float _DirtTiling;
                half  _BumpStrength;
                half4 _GrassColorA;
                half4 _GrassColorB;
                half4 _DirtColor;
                half4 _RockColor;
                half4 _ShadowTint;
                half  _SlopeThreshold;
                half  _VertexColorBlend;
                float _NoiseScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                half4  vertexColor : COLOR;
                float  fogFactor   : TEXCOORD2;
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            half3 SampleTriplanarAlbedo(TEXTURE2D_PARAM(tex, samp), float3 posWS, float3 blend, float tiling)
            {
                half3 cx = SAMPLE_TEXTURE2D(tex, samp, posWS.zy * tiling).rgb;
                half3 cy = SAMPLE_TEXTURE2D(tex, samp, posWS.xz * tiling).rgb;
                half3 cz = SAMPLE_TEXTURE2D(tex, samp, posWS.xy * tiling).rgb;
                return cx * blend.x + cy * blend.y + cz * blend.z;
            }

            float3 PerturbNormalTriplanar(TEXTURE2D_PARAM(bumpTex, samp), float3 posWS, float3 nWS, float3 blend, float tiling, half strength)
            {
                float3 tx = UnpackNormalScale(SAMPLE_TEXTURE2D(bumpTex, samp, posWS.zy * tiling), strength);
                float3 ty = UnpackNormalScale(SAMPLE_TEXTURE2D(bumpTex, samp, posWS.xz * tiling), strength);
                float3 tz = UnpackNormalScale(SAMPLE_TEXTURE2D(bumpTex, samp, posWS.xy * tiling), strength);
                float3 nx = float3(nWS.x, tx.y + nWS.y, tx.x + nWS.z);
                float3 ny = float3(ty.x + nWS.x, nWS.y, ty.y + nWS.z);
                float3 nz = float3(tz.x + nWS.x, tz.y + nWS.y, nWS.z);
                return normalize(nx * blend.x + ny * blend.y + nz * blend.z);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.vertexColor = IN.color;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 triBlend = pow(abs(nWS), 4.0);
                triBlend /= max(0.0001, triBlend.x + triBlend.y + triBlend.z);

                float2 worldXZ = IN.positionWS.xz;

                // 1. Poly Haven PBR Grass + stylized sunlit meadow variation (eliminates bare yellow hills!)
                half3 grassTex = SAMPLE_TEXTURE2D(_GrassMap, sampler_GrassMap, worldXZ * _GrassTiling).rgb;
                half3 grassTexMacro = SAMPLE_TEXTURE2D(_GrassMap, sampler_GrassMap, worldXZ * (_GrassTiling * 0.37) + 4.3).rgb;
                half3 grassDetail = lerp(grassTex, grassTexMacro, 0.42h);
                float meadowNoise = valueNoise(worldXZ * _NoiseScale);
                float detailNoise = valueNoise(worldXZ * (_NoiseScale * 2.8) + 19.4);
                half3 grassTint = lerp(_GrassColorA.rgb, _GrassColorB.rgb, saturate(meadowNoise * 0.68 + detailNoise * 0.32));
                half3 grassCol = grassTint * lerp(half3(0.76h, 0.78h, 0.74h), grassDetail * 1.48h, 0.65h);

                // 2. Subtle organic meandering dirt paths (smooth splatmap ribbon, NOT giant beige bald patches!)
                float pathField = valueNoise(worldXZ * 0.022 + float2(3.7, 11.2));
                float pathRibbon = 1.0 - abs(pathField * 2.0 - 1.0);
                float dirtMask = smoothstep(0.84, 0.96, pathRibbon) * smoothstep(7.5, 11.5, IN.positionWS.y) * 0.78;
                half3 dirtTex = SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, worldXZ * _DirtTiling).rgb;
                half3 dirtCol = _DirtColor.rgb * lerp(half3(0.82h, 0.80h, 0.76h), dirtTex * 1.40h, 0.70h);

                half3 flatCol = lerp(grassCol, dirtCol, (half)dirtMask);

                // 3. Triplanar Poly Haven Cliff Rock + mossy crevices on steeper slopes & high peaks
                half3 rockTex = SampleTriplanarAlbedo(TEXTURE2D_ARGS(_RockMap, sampler_RockMap), IN.positionWS, triBlend, _RockTiling);
                half3 rockCol = _RockColor.rgb * lerp(half3(0.72h, 0.74h, 0.78h), rockTex * 1.45h, 0.78h);
                // Mossy tint near grass-to-rock transition
                half mossBand = smoothstep(_SlopeThreshold - 0.18h, _SlopeThreshold + 0.02h, (half)nWS.y);
                rockCol = lerp(rockCol, lerp(rockCol, _GrassColorA.rgb * 0.85h, 0.42h), mossBand * (half)detailNoise);

                // Height-based mountain rock cap above Y=18 blended smoothly
                half highMountainRock = smoothstep(17.5h, 23.0h, (half)IN.positionWS.y) * 0.65h;
                half flatMask = smoothstep(_SlopeThreshold - 0.14h, _SlopeThreshold + 0.08h, (half)nWS.y) * (1.0h - highMountainRock);
                half3 albedo = lerp(rockCol, flatCol, flatMask);

                // Subtle biome accent from voxel vertex colors (preserves snow/ice/crater scorch hints without turning hills yellow)
                half vLum = dot(IN.vertexColor.rgb, half3(0.299h, 0.587h, 0.114h));
                if (vLum > 0.05h)
                {
                    albedo = lerp(albedo, albedo * lerp(half3(1,1,1), IN.vertexColor.rgb * 1.35h, 0.55h), _VertexColorBlend);
                }

                // 4. Triplanar PBR Normal perturbation for crisp ground & cliff relief
                float3 grassN = PerturbNormalTriplanar(TEXTURE2D_ARGS(_GrassBump, sampler_GrassBump), IN.positionWS, nWS, triBlend, _GrassTiling, _BumpStrength * 0.55h);
                float3 rockN  = PerturbNormalTriplanar(TEXTURE2D_ARGS(_RockBump, sampler_RockBump), IN.positionWS, nWS, triBlend, _RockTiling, _BumpStrength);
                float3 shadedN = normalize(lerp(rockN, grassN, flatMask));

                // 5. Vibrant Soft Anime Lighting + Cool Blue Shadow Ramp
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndotl = dot(shadedN, mainLight.direction);
                half rawLit = ndotl * mainLight.shadowAttenuation;
                half toonRamp = smoothstep(-0.20h, 0.52h, rawLit);

                half3 ambient = SampleSH(shadedN);
                half3 warmLit = mainLight.color * 1.06h + ambient * 0.48h;
                half3 coolShadow = _ShadowTint.rgb * 0.76h + ambient * 0.58h;
                half3 finalLit = albedo * lerp(coolShadow, warmLit, toonRamp);

                half skyBounce = saturate((half)shadedN.y * 0.5h + 0.5h) * 0.05h;
                finalLit += half3(0.55h, 0.78h, 1.0h) * skyBounce;

                finalLit = MixFog(finalLit, IN.fogFactor);
                return half4(finalLit, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}
