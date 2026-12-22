// 출격 지도 행성(PlanetView). 정점색 + 고정 방향광 램버트 — 면마다 정점을 따로 두어 면 단위로 평평하게 칠해진다(로우폴리).
// 빛은 월드 공간 고정이라 행성을 돌려도 밝은 쪽이 그대로다. LightMode 태그 없음 = SRPDefaultUnlit → 2D 렌더러가 그린다.
Shader "Gunner/PlanetUnlit"
{
    Properties
    {
        _LightDir("Light Dir (world)", Vector) = (-0.5, 0.6, -0.65, 0)
        _Ambient("Ambient", Range(0, 1)) = 0.42
        _RimColor("Rim", Color) = (0.45, 0.7, 1, 1)
        _RimPower("Rim Power", Range(0.5, 8)) = 3
    }

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Cull Back
        ZWrite On
        ZTest LEqual

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _LightDir;
                half _Ambient;
                half4 _RimColor;
                half _RimPower;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewWS : TEXCOORD1;
                half4 color : COLOR;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                half lambert = saturate(dot(n, normalize(_LightDir.xyz)));
                half3 col = i.color.rgb * (_Ambient + (1 - _Ambient) * lambert);
                half rim = pow(1 - saturate(dot(n, normalize(i.viewWS))), _RimPower);
                col += _RimColor.rgb * rim * 0.35;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
