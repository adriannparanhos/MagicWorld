Shader "MagicWorld/CuratedVFX/SG_RunicGroundDecal"
{
    Properties
    {
        [HDR] _MainColor ("Primary Rune Color (HDR)", Color) = (2.8, 0.85, 0.15, 1)
        [HDR] _AccentColor ("Inner Ring Color (HDR)", Color) = (3.5, 1.8, 0.45, 1)
        _OuterRotSpeed ("Outer Ring Rotation Speed", Float) = 0.55
        _InnerRotSpeed ("Inner Ring Rotation Speed", Float) = -0.95
        _PulseSpeed ("Pulse Speed", Float) = 3.2
        _Alpha ("Overall Alpha", Range(0, 1)) = 0.92
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "RunicDecalAdditive"
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _MainColor;
                half4 _AccentColor;
                float _OuterRotSpeed;
                float _InnerRotSpeed;
                float _PulseSpeed;
                float _Alpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 p = IN.uv * 2.0 - 1.0;
                float r = length(p);
                if (r > 1.0) discard;

                float angle = atan2(p.y, p.x);
                float t = _Time.y;
                float pulse = 0.80 + 0.25 * sin(t * _PulseSpeed);

                // Anel externo preciso delimitando o raio exato da habilidade (r = 0.94)
                float outerBorder = smoothstep(0.055, 0.008, abs(r - 0.94));
                float outerInner  = smoothstep(0.032, 0.006, abs(r - 0.80));

                // Marcas rúnicas rotacionando no sentido horário entre r = 0.80 e r = 0.94
                float outerAngle = angle + t * _OuterRotSpeed;
                float runeBand = smoothstep(0.79, 0.82, r) * (1.0 - smoothstep(0.91, 0.94, r));
                float runeGlyphs = step(0.35, sin(outerAngle * 18.0)) * step(-0.2, cos(outerAngle * 9.0 + r * 28.0));
                float outerRunes = runeBand * runeGlyphs * 0.95;

                // Anel interno + geometria hexagonal girando no sentido oposto
                float innerAngle = angle + t * _InnerRotSpeed;
                float innerRing = smoothstep(0.035, 0.006, abs(r - 0.56));
                float hexWave = cos(innerAngle * 6.0) * 0.06;
                float innerGeo = smoothstep(0.030, 0.005, abs(r - (0.44 + hexWave)));

                // Fendas radiais brilhando do centro para a borda
                float cracks = smoothstep(0.94, 0.995, abs(sin(angle * 4.0 + sin(r * 10.0) * 0.35))) * smoothstep(0.95, 0.15, r) * 0.65;

                float outerMask = saturate(outerBorder + outerInner * 0.7 + outerRunes + cracks);
                float innerMask = saturate(innerRing + innerGeo);

                half3 col = (_MainColor.rgb * outerMask + _AccentColor.rgb * innerMask) * pulse;
                half alpha = saturate((outerMask + innerMask) * _Alpha * (1.0 - smoothstep(0.97, 1.0, r)));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
