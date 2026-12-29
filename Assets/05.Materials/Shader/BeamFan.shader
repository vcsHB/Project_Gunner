// 건설 드론 부채꼴 광선(U-3). 가산 투명, 텍스처 없음 — 모양은 uv로만.
// uv.y = 꼭짓점(드론) 0 → 끝(건물 위 쓸기 선) 1, uv.x = 끝 폭 0~1(꼭짓점은 0.5). 끝 선이 가장 밝고 몸통은 옅다.
// 색은 정점색 × _Color. 모든 드론이 이 재질 하나를 같이 쓴다(드론마다 메시만 다름).
// LightMode 태그 없음 = SRPDefaultUnlit → 2D 렌더러가 그린다(PlanetUnlit과 같다).
Shader "Gunner/BeamFan"
{
    Properties
    {
        _Color("Color", Color) = (0.4, 0.9, 1, 1)
        _Body("Body Alpha", Range(0, 1)) = 0.22
        _Edge("Scan Line Alpha", Range(0, 2)) = 1
        _EdgeWidth("Scan Line Width (uv)", Range(0.005, 0.3)) = 0.06
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Blend SrcAlpha One
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Body;
                half _Edge;
                half _EdgeWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float y = saturate(i.uv.y);
                // 옆 가장자리로 갈수록 옅게 — 꼭짓점 쪽은 폭이 좁아 uv.x를 y로 나눠 0~1로 편다.
                float x = y > 1e-3 ? (i.uv.x - 0.5) / y + 0.5 : 0.5;
                half side = smoothstep(0.0, 0.18, x) * smoothstep(1.0, 0.82, x);
                half body = _Body * (0.35 + 0.65 * y);
                half scan = _Edge * smoothstep(1.0 - _EdgeWidth, 1.0, y);
                half a = saturate((body + scan) * side) * i.color.a;
                return half4(i.color.rgb, a);
            }
            ENDHLSL
        }
    }
}
