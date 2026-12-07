// 바닥 격자 (2D Lit). 셰이더 그래프 GridBackgroundShader를 대신한다(2026-12-08).
// 선 굵기가 화면 픽셀 단위라(fwidth) 줌을 바꿔도 선이 끊기거나 두 줄씩 굵어 보이지 않는다.
// 격자는 월드 좌표 — 기지 격자(BaseGrid)와 같은 원점·칸 크기를 머티리얼에 넣는다.
Shader "Gunner/GridBackground"
{
    Properties
    {
        [MainTexture] _MainTex("Sprite", 2D) = "white" {}
        _BackgroundColor("Background", Color) = (0.51, 0.698, 0.598, 1)
        _GridColor("Grid", Color) = (0.231, 1, 0.671, 1)
        _GridOrigin("Grid Origin (world)", Vector) = (0, 0, 0, 0)
        _CellSize("Cell Size", Float) = 1
        _LineWidthPx("Line Width (px)", Range(0.5, 4)) = 1
        _MajorEvery("Major Line Every (cells, 0 = off)", Float) = 5
        _MajorWidthPx("Major Line Width (px)", Range(0.5, 6)) = 2

        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            half4 _BackgroundColor;
            half4 _GridColor;
            float4 _GridOrigin;
            float _CellSize;
            float _LineWidthPx;
            float _MajorEvery;
            float _MajorWidthPx;
            half4 _Color;
        CBUFFER_END

        // 0..1 — 이 픽셀이 선 위인 정도(가장자리는 부드럽게).
        half LineAmount(float2 p, float widthPx)
        {
            float2 w = max(fwidth(p), 1e-5);
            float2 d = abs(frac(p - 0.5) - 0.5) / w; // 가장 가까운 선까지 픽셀 수
            float px = min(d.x, d.y);
            return (half)saturate(widthPx * 0.5 + 0.5 - px);
        }

        half4 GridColor(float2 worldXY)
        {
            float2 p = (worldXY - _GridOrigin.xy) / max(_CellSize, 1e-4);
            half lineAmt = LineAmount(p, _LineWidthPx);

            if (_MajorEvery >= 1)
                lineAmt = max(lineAmt, LineAmount(p / _MajorEvery, _MajorWidthPx));

            half4 c = _BackgroundColor;
            c.rgb = lerp(c.rgb, _GridColor.rgb, lineAmt * _GridColor.a);
            return c;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex LitVertex
            #pragma fragment LitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #pragma multi_compile_instancing

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half2  lightingUV : TEXCOORD1;
                float2 worldXY    : TEXCOORD2;
                half4  color      : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            Varyings LitVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.positionCS = TransformObjectToHClip(input.positionOS);
                o.worldXY = TransformObjectToWorld(input.positionOS).xy;
                o.uv = input.uv;
                o.lightingUV = half2(ComputeScreenPos(o.positionCS / o.positionCS.w).xy);
                o.color = input.color * _Color;
                return o;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                half4 main = GridColor(input.worldXY) * input.color;

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(main.rgb, main.a, half4(1, 1, 1, 1), half3(0, 0, 1), surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

                return CombinedShapeLightShared(surfaceData, inputData);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 worldXY    : TEXCOORD0;
                half4  color      : COLOR;
            };

            Varyings UnlitVertex(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS);
                o.worldXY = TransformObjectToWorld(input.positionOS).xy;
                o.color = input.color * _Color;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                return GridColor(input.worldXY) * input.color;
            }
            ENDHLSL
        }
    }

    Fallback "Sprites/Default"
}
