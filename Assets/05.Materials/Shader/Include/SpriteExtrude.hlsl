#ifndef GUNNER_SPRITE_EXTRUDE
#define GUNNER_SPRITE_EXTRUDE

// 스프라이트 두께 — 탑뷰 그림을 탑다운처럼 보이게, 화면 아래(카메라 아래)로 실루엣을 밀어 옆면을 만든다(2026-11-30).
//
// 정점: 사각형의 "아래쪽" 꼭짓점을 두께만큼 아래로 늘린다. UV는 같은 비율(PPU / 텍스처 크기)로 늘려 그림이 일그러지지 않는다.
//       기체처럼 도는 물체도, 카메라가 돌아도 두께는 늘 화면 아래로 나온다 — 방향을 카메라에서 정해 오브젝트 공간으로 돌린다.
// 조각: 윗면이 비었으면 위로 거슬러 올라가며(_Steps번) 처음 걸리는 불투명 픽셀이 옆면이다. 깊을수록 어둡다.
//
// _SpriteRect — 스프라이트의 UV 영역. 시트에서 잘라 쓴 스프라이트는 영역 밖이 이웃 그림이라 꼭 막아야 한다.
//               기본 (0,0,1,1) = 텍스처 하나가 스프라이트 하나. 시트 스프라이트는 SpriteExtrusion 컴포넌트가 넣는다.
// 메시는 Full Rect를 전제한다 — Tight 메시는 실루엣에 붙어 있어 늘릴 꼭짓점이 엉뚱할 수 있다.
//
// 올림(V-2a): 그린 자리 전체를 화면 위로 _Lift만큼 올린다 → 옆면 아래 끝 = 발자국 아래 끝, 윗면은 발자국 위로 선다.
//             _Lift < 0(기본 -1) = 두께만큼. 판정·충돌·디졸브 칸(buildPos)은 올리기 전 자리(발자국) 그대로.
//             두께 0인 덧그림(건물 Work, 기체 평면 파츠)은 _Lift를 따로 줘서 밑그림과 같이 올린다.

TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);

CBUFFER_START(UnityPerMaterial)
    half4  _Color;
    half4  _HitBlinkColor;
    half   _HitBlinkLevel;
    float  _Thickness;
    float  _Steps;
    half4  _SideColor;
    half   _SideShadeTop;
    half   _SideShadeBottom;
    float  _PixelsPerUnit;
    float4 _SpriteRect;
    half4  _GlowColor;
    half   _GlowStrength;
    half   _GlowIntensity;
    half   _GlowSatMin;
    half   _GlowValMin;
    half   _GlowOutline;
    float  _BuildRemaining;
    float4 _BuildRect;
    float  _Lift;
CBUFFER_END

// 진영 강조색 발광 마스크(E-4). 스프라이트 보조 텍스처 _Emission(흰 = 빛남)이 있으면 그것, 없으면 채도 높은 픽셀을 고른다.
// 기본 텍스처 "red"(1,0,0) = 마스크 없음 표시 — 마스크 그림은 흑백이라 r == g.
TEXTURE2D(_Emission);
SAMPLER(sampler_Emission);

// 오브젝트 1유닛당 uv. 뒤집힘(flip)은 위치만 뒤집으니 부호를 같이 뒤집는다.
// 텍스처 크기는 GetDimensions로 — _MainTex_TexelSize를 머티리얼에 두면 2D SRP Batcher가 꺼진다.
float2 ExtrudeSlope(float2 flip)
{
    float w, h;
    _MainTex.GetDimensions(w, h);
    return _PixelsPerUnit / float2(w, h) * flip;
}

// 정점을 늘린다. stepUV = 두께 끝까지의 uv 차이(조각에서 거슬러 올라갈 양). downOS = 오브젝트 공간의 아래 방향(두께 길이).
void ExtrudeVertex(inout float3 positionOS, inout float2 uv, float2 flip, out float2 stepUV, out float2 downOS)
{
    float2 slope = ExtrudeSlope(flip);
    // 크기·회전이 섞인 역행렬 그대로 — 두께는 월드 유닛이라 크기도 되돌려야 한다.
    // 화면 아래 = 카메라의 아래(뷰 역행렬의 둘째 열). 카메라가 조준을 따라 돌아도 두께는 늘 화면 아래로(2026-12-06).
    float3 viewUpWS = float3(UNITY_MATRIX_I_V._m01, UNITY_MATRIX_I_V._m11, UNITY_MATRIX_I_V._m21);
    viewUpWS.z = 0.0;
    viewUpWS = dot(viewUpWS, viewUpWS) > 1e-6 ? normalize(viewUpWS) : float3(0.0, 1.0, 0.0);
    downOS = mul((float3x3)GetWorldToObjectMatrix(), -viewUpWS * _Thickness).xy;
    stepUV = downOS * slope;

    float2 rectCenter = (_SpriteRect.xy + _SpriteRect.zw) * 0.5;
    float2 centerOS = positionOS.xy + (rectCenter - uv) / slope;

    // 축마다 따로 늘린다 — 사각형을 "원래 + 두께만큼 민 것"을 감싸는 상자로(2026-12-06).
    // 예전에는 가운데에서 아래쪽을 향한 꼭짓점만 통째로 밀었다. 비스듬하면(물체나 카메라가 돌면) 옆 꼭짓점 하나가
    // 안 밀려서 옆면 모서리가 대각선으로 잘렸고, 각도가 문턱을 넘을 때마다 어느 꼭짓점을 밀지가 바뀌어 튀었다.
    // 축별로 미는 양은 그 축의 두께 성분이라 각도에 따라 연속으로 변한다.
    if (_Thickness > 0.0)
    {
        float2 rel = positionOS.xy - centerOS;
        float2 push = float2(rel.x * downOS.x > 0.0 ? downOS.x : 0.0,
                             rel.y * downOS.y > 0.0 ? downOS.y : 0.0);

        positionOS.xy += push;
        uv += push * slope;
    }
}

// 화면 위 방향으로 올릴 양(오브젝트 공간). 정점 위치에 더해 그리기만 옮긴다 — buildPos 등 판정은 올리기 전 자리.
float3 ExtrudeLiftOS()
{
    float lift = _Lift < 0.0 ? _Thickness : _Lift;
    if (lift <= 0.0) return float3(0.0, 0.0, 0.0);
    float3 viewUpWS = float3(UNITY_MATRIX_I_V._m01, UNITY_MATRIX_I_V._m11, UNITY_MATRIX_I_V._m21);
    viewUpWS.z = 0.0;
    viewUpWS = dot(viewUpWS, viewUpWS) > 1e-6 ? normalize(viewUpWS) : float3(0.0, 1.0, 0.0);
    return float3(mul((float3x3)GetWorldToObjectMatrix(), viewUpWS * lift).xy, 0.0);
}

half4 SampleSpriteMasked(float2 uv)
{
    bool inside = all(uv >= _SpriteRect.xy) && all(uv <= _SpriteRect.zw);
    return inside ? SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0) : half4(0, 0, 0, 0);
}

// 피격 번쩍임 — _HitBlinkColor 쪽으로 _HitBlinkLevel만큼 섞는다. HitFlashFeedback이 렌더러별 MaterialPropertyBlock으로 올린다.
half3 ApplyHitBlink(half3 rgb)
{
    return lerp(rgb, _HitBlinkColor.rgb, _HitBlinkLevel);
}

half AccentMask(half3 rgb, float2 uv)
{
    half4 e = SAMPLE_TEXTURE2D(_Emission, sampler_Emission, uv);
    if (e.r - e.g < 0.5) return e.g;

    half mx = max(rgb.r, max(rgb.g, rgb.b));
    half mn = min(rgb.r, min(rgb.g, rgb.b));
    half sat = mx > 0.001 ? (mx - mn) / mx : 0.0;
    return smoothstep(_GlowSatMin, _GlowSatMin + 0.1, sat) * smoothstep(_GlowValMin, _GlowValMin + 0.1, mx);
}

// 조명 뒤에 강조색 자리를 진영색으로 덮는다 — 어두운 곳에서도 보인다. raw = 번쩍임·틴트 전 그림 색.
// 번쩍이는 동안(_HitBlinkLevel)은 빠져 번쩍임이 이긴다. 틴트(vcol — 부서진 부위 어둡게 등)는 발광에도 곱한다. 옆면은 반만.
// 실루엣 가장자리(R-5) — 불투명 픽셀인데 상하좌우 한 텍셀 중 하나라도 비었으면 1. 강조색 픽셀이 없는 어두운 그림도 진영색 테두리로 읽힌다.
half SilhouetteEdge(float2 uv)
{
    if (_GlowOutline <= 0.0) return 0.0;
    float w, h;
    _MainTex.GetDimensions(w, h);
    float2 t = float2(1.0 / w, 1.0 / h);
    half a = min(min(SampleSpriteMasked(uv + float2(t.x, 0)).a, SampleSpriteMasked(uv - float2(t.x, 0)).a),
                 min(SampleSpriteMasked(uv + float2(0, t.y)).a, SampleSpriteMasked(uv - float2(0, t.y)).a));
    return a < 0.5 ? _GlowOutline : 0.0;
}

half3 ApplyAccentGlow(half3 lit, half3 raw, half4 vcol, float2 uv, half isSide)
{
    if (_GlowStrength <= 0.0) return lit;
    half edge = SilhouetteEdge(uv) * (1.0 - isSide);
    half m = max(AccentMask(raw, uv), edge) * _GlowStrength * (1.0 - _HitBlinkLevel) * (1.0 - 0.5 * isSide);
    half mx = max(raw.r, max(raw.g, raw.b));
    half3 glow = _GlowColor.rgb * _GlowIntensity * (0.55 + 0.45 * mx) * vcol.rgb;
    return lerp(lit, glow, saturate(m));
}

// 건설 디졸브(U-3) — 짓는 중 건물의 그림이 PPU 픽셀 칸 단위로 가장자리부터 가운데로 채워진다.
// _BuildRemaining 0~1(남은 양 = 1 - 진행률. 0 = 끔, 기본 — 값이 빠져 0으로 읽혀도 다 보인다), _BuildRect = 오브젝트 공간 (가운데 xy, 반 크기 zw). Building이 렌더러별 MaterialPropertyBlock으로 넣는다.
// 칸은 오브젝트 공간 자리로 정한다(텍스처 텍셀이 아니라) — Sliced로 늘린 그림도 월드 픽셀 격자에 맞는다.
// 아직 안 지은 칸은 옅은 청사진(BuildGhost), 막 지어지는 칸은 밝게(BuildFront).
static const half3 BuildTint = half3(0.45, 0.85, 1.0);
static const half BuildGhostAlpha = 0.14;
static const half BuildFrontWidth = 0.05;

float BuildHash(float2 c)
{
    return frac(sin(dot(c, float2(12.9898, 78.233))) * 43758.5453);
}

// x = 지어졌나(0/1), y = 막 지어지는 칸(0/1).
half2 BuildMask(float2 posOS)
{
    if (_BuildRemaining <= 0.0) return half2(1, 0);
    float progress = 1.0 - _BuildRemaining;
    float2 cell = floor(posOS * _PixelsPerUnit);
    float2 rel = abs((cell + 0.5) / _PixelsPerUnit - _BuildRect.xy) / max(_BuildRect.zw, 1e-3);
    float edge = saturate(max(rel.x, rel.y));                   // 0 = 가운데, 1 = 가장자리
    float th = saturate((1.0 - edge) * 0.85 + BuildHash(cell) * 0.15);
    half built = th < progress ? 1.0 : 0.0;
    return half2(built, built * (th > progress - BuildFrontWidth ? 1.0 : 0.0));
}

half4 BuildFinish(half4 c, half4 rawTop, half2 topMask)
{
    if (_BuildRemaining <= 0.0) return c;
    if (topMask.y > 0.0) c.rgb = lerp(c.rgb, BuildTint, 0.65);
    half ghost = rawTop.a * (1.0 - topMask.x) * BuildGhostAlpha;
    if (c.a < ghost) c = half4(lerp(rawTop.rgb, BuildTint, 0.6), ghost);
    return c;
}

// 이 픽셀의 색. isSide = 옆면인가. hitUV = 색을 가져온 uv(마스크·노멀맵을 같은 자리에서 읽게).
// buildPos = (오브젝트 자리 xy, 두께 방향 downOS) — 건설 디졸브용. 옆면은 거슬러 올라간 자리의 칸으로 판정해 윗면과 같이 사라진다.
half4 ExtrudedColor(float2 uv, float2 stepUV, float4 buildPos, out half isSide, out float2 hitUV)
{
    half4 rawTop = SampleSpriteMasked(uv);
    half2 topMask = BuildMask(buildPos.xy);
    half4 top = rawTop * topMask.x;
    isSide = 0;
    hitUV = uv;

    if (top.a >= 0.99 || _Thickness <= 0.0) return BuildFinish(top, rawTop, topMask);

    half4 side = half4(0, 0, 0, 0);
    float2 sideUV = uv;
    int steps = clamp((int)_Steps, 1, 16);

    [loop]
    for (int i = 1; i <= steps; i++)
    {
        float t = (float)i / steps;
        float2 suv = uv - stepUV * t;
        half4 s = SampleSpriteMasked(suv);
        s.a *= BuildMask(buildPos.xy - buildPos.zw * t).x;

        if (s.a > 0.5)
        {
            half shade = lerp(_SideShadeTop, _SideShadeBottom, t);
            side = half4(s.rgb * _SideColor.rgb * shade, 1.0);
            sideUV = suv;
            break;
        }
    }

    // 반투명 윗면(가장자리)은 옆면 위에 얹는다.
    if (side.a <= 0.0) return BuildFinish(top, rawTop, topMask);

    isSide = 1.0 - top.a;
    hitUV = top.a > 0.5 ? uv : sideUV;
    return BuildFinish(half4(lerp(side.rgb, top.rgb, top.a), max(top.a, side.a)), rawTop, topMask);
}

#endif
