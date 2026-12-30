// 유닛·월드 물체 공용 스프라이트 셰이더 (2D Lit). 셰이더 그래프 CommonUnitShader를 HLSL로 옮기고 두께를 더했다(2026-11-30).
// 두께 원리는 Include/SpriteExtrude.hlsl. 두께는 머티리얼 값 — 물체 종류마다 머티리얼을 나눈다(배칭 유지).
Shader "Gunner/CommonUnit"
{
    Properties
    {
        [MainTexture] _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}

        [Header(Hit Blink)]
        _HitBlinkColor("Hit Blink Color", Color) = (1,1,1,1)
        _HitBlinkLevel("Hit Blink Level", Range(0, 1)) = 0

        [Header(Thickness)]
        _Thickness("Thickness (world units)", Range(0, 2)) = 0
        _Steps("Steps", Range(1, 16)) = 8
        _SideColor("Side Tint", Color) = (1,1,1,1)
        _SideShadeTop("Side Shade (top)", Range(0, 1)) = 0.75
        _SideShadeBottom("Side Shade (bottom)", Range(0, 1)) = 0.45
        _PixelsPerUnit("Pixels Per Unit", Float) = 16
        [HideInInspector] _SpriteRect("Sprite UV Rect", Vector) = (0,0,1,1)
        // 윗면 올림(V-2a). 음수 = 두께만큼(옆면 아래 끝이 발자국 아래 끝). 두께 0인 덧그림은 밑그림 두께를 적는다.
        _Lift("Lift (world units, <0 = thickness)", Float) = -1

        [Header(Faction Glow)]
        _GlowColor("Glow Color", Color) = (1,1,1,1)
        _GlowStrength("Glow Strength (0 = off)", Range(0, 1)) = 0
        _GlowIntensity("Glow Intensity", Range(0, 4)) = 1.3
        _GlowSatMin("Glow Saturation Min", Range(0, 1)) = 0.45
        _GlowValMin("Glow Value Min", Range(0, 1)) = 0.3
        _GlowOutline("Glow Outline (silhouette edge)", Range(0, 1)) = 0
        [NoScaleOffset] _Emission("Emission Mask (sprite secondary)", 2D) = "red" {}

        // 0 = 끔(다 지음). 기본 0인 쪽이 안전 — 값이 빠지거나 0으로 읽혀도 건물이 다 보인다(INCIDENTS).
        [HideInInspector] _BuildRemaining("Build Remaining (U-3, 0 = off)", Range(0, 1)) = 0
        [HideInInspector] _BuildRect("Build Rect (center xy, half size zw)", Vector) = (0,0,0.5,0.5)

        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        // 스프라이트 렌더러가 기대하는 것들.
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
        ZWrite [_ZWrite]

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex LitVertex
            #pragma fragment LitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half2  lightingUV : TEXCOORD1;
                float2 stepUV     : TEXCOORD2;
                float4 buildPos   : TEXCOORD3;
                half4  color      : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"
            #include "Include/SpriteExtrude.hlsl"

            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);

            Varyings LitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float2 downOS;
                ExtrudeVertex(input.positionOS, input.uv, unity_SpriteProps.xy, o.stepUV, downOS);

                o.positionCS = TransformObjectToHClip(input.positionOS + ExtrudeLiftOS());
                o.buildPos = float4(input.positionOS.xy, downOS);
                o.uv = input.uv;
                o.lightingUV = half2(ComputeScreenPos(o.positionCS / o.positionCS.w).xy);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                half isSide;
                float2 hitUV;
                half4 raw = ExtrudedColor(input.uv, input.stepUV, input.buildPos, isSide, hitUV);
                half4 main = raw;
                main.rgb = ApplyHitBlink(main.rgb);
                main *= input.color;

                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, hitUV);

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(main.rgb, main.a, mask, half3(0, 0, 1), surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

                half4 lit = CombinedShapeLightShared(surfaceData, inputData);
                lit.rgb = ApplyAccentGlow(lit.rgb, raw.rgb, input.color, hitUV, isSide);
                return lit;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex NormalsVertex
            #pragma fragment NormalsFragment

            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                float4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                half3  normalWS    : TEXCOORD1;
                half3  tangentWS   : TEXCOORD2;
                half3  bitangentWS : TEXCOORD3;
                float2 stepUV      : TEXCOORD4;
                half2  sideDirTS   : TEXCOORD5;
                float4 buildPos    : TEXCOORD6;
                half4  color       : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/NormalsRenderingShared.hlsl"
            #include "Include/SpriteExtrude.hlsl"

            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            Varyings NormalsVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float2 downOS;
                ExtrudeVertex(input.positionOS, input.uv, unity_SpriteProps.xy, o.stepUV, downOS);

                o.positionCS = TransformObjectToHClip(input.positionOS + ExtrudeLiftOS());
                o.buildPos = float4(input.positionOS.xy, downOS);
                o.uv = input.uv;
                o.normalWS = TransformObjectToWorldDir(input.normal);
                o.tangentWS = TransformObjectToWorldDir(input.tangent.xyz);
                o.bitangentWS = cross(o.normalWS, o.tangentWS) * input.tangent.w;
                o.sideDirTS = (half2)(dot(downOS, downOS) > 0 ? normalize(downOS) : float2(0, -1));
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 NormalsFragment(Varyings input) : SV_Target
            {
                half isSide;
                float2 hitUV;
                half4 main = ExtrudedColor(input.uv, input.stepUV, input.buildPos, isSide, hitUV);
                main *= input.color;

                // 옆면은 화면 아래를 본다 — 조명이 위에서 오면 어둡고, 아래에서 오면 밝게.
                half3 topNormal = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, hitUV));
                half3 sideNormal = normalize(half3(input.sideDirTS, 1.0));
                half3 normalTS = normalize(lerp(topNormal, sideNormal, isSide));

                return NormalsRenderingShared(main, normalTS, input.tangentWS.xyz, input.bitangentWS.xyz, input.normalWS.xyz);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" "Queue" = "Transparent" "RenderType" = "Transparent" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment

            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float2 stepUV     : TEXCOORD1;
                float4 buildPos   : TEXCOORD2;
                half4  color      : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "Include/SpriteExtrude.hlsl"

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float2 downOS;
                ExtrudeVertex(input.positionOS, input.uv, unity_SpriteProps.xy, o.stepUV, downOS);

                o.positionCS = TransformObjectToHClip(input.positionOS + ExtrudeLiftOS());
                o.buildPos = float4(input.positionOS.xy, downOS);
                o.uv = input.uv;
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                half isSide;
                float2 hitUV;
                half4 raw = ExtrudedColor(input.uv, input.stepUV, input.buildPos, isSide, hitUV);
                half4 main = raw;
                main.rgb = ApplyHitBlink(main.rgb);
                main *= input.color;
                main.rgb = ApplyAccentGlow(main.rgb, raw.rgb, input.color, hitUV, isSide);
                return main;
            }
            ENDHLSL
        }
    }

    Fallback "Sprites/Default"
}
