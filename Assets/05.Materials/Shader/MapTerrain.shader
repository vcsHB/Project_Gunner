// 필드 지형 청크(MapChunkView) — 바닥 종류·경계 흐리기. 그림만, 판정(MapGrid)은 격자 그대로.
// 칸 텍스처 _MapCells(R 바닥 Id, G TerrainType, B 벽 모양 Id, 칸 하나 = 텍셀 하나)를 읽어
//  - 바닥 칸: 노이즈로 흔든 위치의 칸이 바닥이면 그 칸의 바닥 종류로 그린다 → 바닥끼리 경계가 격자가 아니다
//  - 바닥↔벽·구렁: 작게 흔든 위치가 벽이면 그림자 턱, 구렁이면 어둡게. 벽 칸 쪽은 흔든 위치가 바닥이면 바닥이 파고든다
//  - 벽 그림자: 3×3 이웃 벽까지 거리(픽셀 단위로 끊음)로 어둡게 — 예전 정점 색 그림자 대신
//  - 외벽·약한 벽 칸: 벽 모양(B)의 그림 × 색. 그림 없는 모양(장 수 0) = 지형 스프라이트(_MainTex, _SolidRects 표) × 색
//  - 벽 높이(V-2b, _WallLift): 단단한 칸은 화면 위로 올린 자리의 무늬. 가장자리 벽은 줄 덮개(_WallOverlay = 1, Object 층 줄마다)가 윗면·옆면을 그린다
// 그림 = _FloorArray(Texture2DArray, 칸 크기 한 장 = 한 층), _FloorInfo(256×4: 0줄 바닥 색·노이즈, 1줄 바닥 첫 층·장 수, 2·3줄 벽 모양 같은 것) — FloorAtlas가 만든다.
// 테두리 바닥(_FloorInfo 1줄 a > 0): 흐리지 않고 8방향 이웃이 같은 바닥인지로 판 조각을 고른다(FloorBorder.cs와 같은 규칙). 다른 바닥은 테두리 바닥 칸으로 파고들지 않는다.
// 위치는 텍셀(_PixelsPerCell)로 끊어서 경계가 픽셀아트처럼 계단진다.
Shader "Gunner/MapTerrain"
{
    Properties
    {
        [MainTexture] _MainTex("Sheet", 2D) = "white" {}
        _WarpScale("Warp Noise Scale (per cell)", Float) = 1.6
        _FloorWarp("Floor-Floor Warp (cells)", Range(0, 0.5)) = 0.42
        _EdgeWarp("Floor-Wall Warp (cells)", Range(0, 0.5)) = 0.2
        _ShadeWidth("Wall Shade Width (cells)", Range(0.05, 1)) = 0.45
        _ChasmColor("Chasm Edge", Color) = (0.02, 0.027, 0.047, 1)
        _WallLift("Wall Height (cells)", Range(0, 1)) = 0.5
        _WallSideTop("Wall Side Shade Top", Range(0, 1)) = 0.7
        _WallSideBottom("Wall Side Shade Bottom", Range(0, 1)) = 0.4

        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        // _MapCellsRect·_PixelsPerCell·_WallShade·_MapCells·_FloorArray·_FloorInfo = MapChunkView가 블록(MPB)으로만 — 머티리얼 속성 아님(SRP Batcher)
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
        TEXTURE2D(_MapCells);
        TEXTURE2D(_FloorInfo);
        TEXTURE2D_ARRAY(_FloorArray);

        // 블록으로만 덮는 값 — UnityPerMaterial 밖
        float4 _MapCellsRect;
        float _PixelsPerCell;
        float _WallShade;
        float _WallOverlay;      // 1 = 벽 줄 덮개(MapChunkView 줄 렌더러), 0 = 지형 청크
        float4 _SolidRects[8];   // 단단한 칸(외벽·약한 벽·블록) 지형 스프라이트 uv 사각형(xy 최소, zw 최대) — MapTileSetSO.Pick과 같은 해시로 고름
        float4 _SolidRange[3];   // 0 외벽 · 1 약한 벽 · 2 블록: x 첫 칸, y 장 수

        CBUFFER_START(UnityPerMaterial)
            float _WarpScale;
            float _FloorWarp;
            float _EdgeWarp;
            float _ShadeWidth;
            half4 _ChasmColor;
            half4 _Color;
            float _WallLift;
            half _WallSideTop;
            half _WallSideBottom;
        CBUFFER_END

        #define TERRAIN_FLOOR 1
        #define TERRAIN_CHASM 4
        #define TERRAIN_OUTER 2
        #define TERRAIN_WEAK 3
        #define TERRAIN_BLOCK 5

        struct Attributes
        {
            float3 positionOS : POSITION;
            float2 uv         : TEXCOORD0;
            half4  color      : COLOR;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv         : TEXCOORD0;
            float2 cellPos    : TEXCOORD1; // 맵 칸 좌표(원점 = 칸 0,0 왼쪽 아래)
            half4  color      : COLOR;
        };

        Varyings TerrainVertex(Attributes input)
        {
            Varyings o;
            o.positionCS = TransformObjectToHClip(input.positionOS);
            o.cellPos = TransformObjectToWorld(input.positionOS).xy - _MapCellsRect.xy;
            o.uv = input.uv;
            o.color = input.color * _Color;
            return o;
        }

        // (바닥 Id, 지형, 벽 모양 Id). 맵 밖 = 기본 외벽.
        uint3 CellAt(int2 c)
        {
            if (c.x < 0 || c.y < 0 || c.x >= (int)_MapCellsRect.z || c.y >= (int)_MapCellsRect.w) return uint3(0, TERRAIN_OUTER, 0);
            float3 v = LOAD_TEXTURE2D(_MapCells, c).rgb;
            return (uint3)round(v * 255.0);
        }

        // 블록 없이 그려도(0) NaN 안 나게
        float PixelsPerCell() { return max(_PixelsPerCell, 1.0); }

        bool IsWallType(uint t) { return t == 0 || t == 2 || t == 3 || t == 5; }

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float ValueNoise(float2 x)
        {
            float2 i = floor(x), f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i), b = Hash21(i + float2(1, 0)), c = Hash21(i + float2(0, 1)), d = Hash21(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        float2 Warp(float2 p)
        {
            float2 q = p * _WarpScale;
            return float2(ValueNoise(q), ValueNoise(q + float2(17.3, 5.9))) * 2.0 - 1.0;
        }

        uint CellHash(int2 c)
        {
            uint h = ((uint)c.x * 73856093u) ^ ((uint)c.y * 19349663u);
            return h ^ (h >> 13);
        }

        // 칸 해시 밝기 흔들기(노이즈 0 = 1).
        half Jitter(half infoA, uint h)
        {
            half noise = infoA * 0.3;
            return 1.0 + noise * ((half)((h >> 3) & 1023u) / 511.5 - 1.0);
        }

        // 배열 층에서 칸 좌표 p(텍셀로 끊은 것)의 픽셀. slices = (첫 층, 장 수), 칸 해시로 고름.
        half4 ArrayTile(uint2 slices, uint h, float2 p)
        {
            uint slice = slices.x + (slices.y > 0 ? h % slices.y : 0);
            float ppcf = PixelsPerCell();
            int ppc = (int)ppcf;
            int2 texel = clamp((int2)floor(frac(p) * ppcf), 0, ppc - 1);
            return LOAD_TEXTURE2D_ARRAY(_FloorArray, texel, slice);
        }

        // 칸 c의 바닥 종류 id로, 칸 좌표 p(텍셀로 끊은 것)의 색.
        half3 FloorColor(uint id, int2 c, float2 p)
        {
            half4 info = LOAD_TEXTURE2D(_FloorInfo, int2(id, 0));
            uint2 slices = (uint2)round(LOAD_TEXTURE2D(_FloorInfo, int2(id, 1)).rg * 255.0);
            uint h = CellHash(c);
            return ArrayTile(slices, h, p).rgb * info.rgb * Jitter(info.a, h);
        }

        bool IsBorderFloor(uint id) { return LOAD_TEXTURE2D(_FloorInfo, int2(id, 1)).a > 0.5; }

        // 설치 블록 칸도 그 칸 바닥 Id로 — 판 위에 블록을 놓아도 판이 이어진다
        bool SameFloor(int2 c, uint id) { uint3 n = CellAt(c); return (n.y == TERRAIN_FLOOR || n.y == TERRAIN_BLOCK) && n.x == id; }

        // 사분면 조각 — C# 짝 FloorBorder.PieceAt(Map/Floor/FloorBorder.cs, MapTests가 시험). 바꾸면 둘 다. 0 판TL 1 판TR 2 안쪽 모서리 3 판BL 4 판BR.
        uint BorderPiece(int2 c, uint id, bool right, bool top)
        {
            int sx = right ? 1 : -1, sy = top ? 1 : -1;
            bool sameX = SameFloor(c + int2(sx, 0), id);
            bool sameY = SameFloor(c + int2(0, sy), id);
            if (sameX && sameY && !SameFloor(c + int2(sx, sy), id)) return 2u;
            uint cx = right != sameX ? 1u : 0u;
            uint cy = top != sameY ? 1u : 0u;
            return cy == 1u ? cx : 3u + cx;
        }

        // 테두리 바닥 칸 c의 색 — 텍셀은 칸 안 좌표 그대로, 사분면마다 조각만 바뀐다.
        half3 BorderColor(uint id, int2 c, float2 p)
        {
            half4 info = LOAD_TEXTURE2D(_FloorInfo, int2(id, 0));
            uint first = (uint)round(LOAD_TEXTURE2D(_FloorInfo, int2(id, 1)).b * 255.0);
            float ppcf = PixelsPerCell();
            int ppc = (int)ppcf;
            int2 texel = clamp((int2)floor(frac(p) * ppcf), 0, ppc - 1);
            int halfCell = (int)((uint)ppc >> 1);
            uint piece = BorderPiece(c, id, texel.x >= halfCell, texel.y >= halfCell);
            half4 tile = LOAD_TEXTURE2D_ARRAY(_FloorArray, texel, first + piece);
            return tile.rgb * info.rgb * Jitter(info.a, CellHash(c));
        }

        bool IsSolidType(uint t) { return t == TERRAIN_OUTER || t == TERRAIN_WEAK || t == TERRAIN_BLOCK; }

        bool InMap(int2 c) { return c.x >= 0 && c.y >= 0 && c.x < (int)_MapCellsRect.z && c.y < (int)_MapCellsRect.w; }

        // 단단한 칸 c의 지형 스프라이트(_MainTex) 픽셀 — 칸 해시로 고르는 것이 MapTileSetSO.Pick과 같다(메시 uv 대신: 올린 자리는 다른 칸을 읽는다)
        half4 SolidSprite(uint t, int2 c, float2 p)
        {
            int idx = t == TERRAIN_OUTER ? 0 : (t == TERRAIN_WEAK ? 1 : 2);
            float4 range = _SolidRange[idx];
            uint count = (uint)range.y;
            if (count == 0) return half4(0, 0, 0, 0);
            float4 r = _SolidRects[min((uint)range.x + CellHash(c) % count, 7u)];
            return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, lerp(r.xy, r.zw, frac(p)), 0);
        }

        // 벽 칸 c(모양 id)의 색. 그림 없는 모양 = 지형 스프라이트 × 색.
        half4 WallColor(uint id, int2 c, float2 p, half4 sprite)
        {
            half4 info = LOAD_TEXTURE2D(_FloorInfo, int2(id, 2));
            uint2 slices = (uint2)round(LOAD_TEXTURE2D(_FloorInfo, int2(id, 3)).rg * 255.0);
            uint h = CellHash(c);
            half4 tile = sprite;
            if (slices.y > 0) tile = ArrayTile(slices, h, p);
            return half4(tile.rgb * info.rgb * Jitter(info.a, h), tile.a);
        }

        // 단단한 칸(u = CellAt(c)) 윗면 색 — 블록 = 스프라이트 그대로, 벽 = 모양 색
        half4 SolidColor(uint3 u, int2 c, float2 p)
        {
            half4 sprite = SolidSprite(u.y, c, p);
            return u.y == TERRAIN_BLOCK ? sprite : WallColor(u.z, c, p, sprite);
        }

        // 벽 높이(V-2b) — 칸 좌표의 화면 위 방향 × _WallLift. 두께 셰이더처럼 카메라가 돌아도 늘 화면 위
        float2 WallLiftVector()
        {
            float2 up = float2(UNITY_MATRIX_I_V._m01, UNITY_MATRIX_I_V._m11);
            up = dot(up, up) > 1e-6 ? normalize(up) : float2(0.0, 1.0);
            return up * _WallLift;
        }

        // q가 단단한 칸의 발자국인가 — 지형 청크와 같은 규칙(작게 흔든 자리가 바닥이면 바닥이 파고듦). 맵 밖 = 아님
        bool SolidAt(float2 q, out int2 c, out uint3 u)
        {
            c = (int2)floor(q);
            u = CellAt(c);
            if (!InMap(c) || !IsSolidType(u.y)) return false;
            int2 ec = (int2)floor(q + Warp(q) * _EdgeWarp);
            uint3 e = CellAt(ec);
            return !(e.y == TERRAIN_FLOOR && !IsBorderFloor(e.x));
        }

        // 3×3 이웃 벽까지 거리(칸) → 그림자.
        half WallShadeAt(float2 p, int2 c)
        {
            float d = 2.0;
            [unroll] for (int dy = -1; dy <= 1; dy++)
            [unroll] for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                int2 n = c + int2(dx, dy);
                if (!IsWallType(CellAt(n).y)) continue;
                float2 dd = max(max((float2)n - p, p - ((float2)n + 1.0)), 0.0);
                d = min(d, length(dd));
            }
            return (half)lerp(_WallShade, 1.0, saturate(d / _ShadeWidth));
        }

        half4 TerrainFragment(Varyings input)
        {
            float2 p = input.cellPos;
            float ppc = PixelsPerCell();
            float2 pq = (floor(p * ppc) + 0.5) / ppc; // 텍셀 가운데로 끊음
            int2 cell = (int2)floor(p);
            uint3 own = CellAt(cell);
            float2 w = Warp(pq);

            int2 edgeCell = (int2)floor(pq + w * _EdgeWarp);
            uint3 edge = CellAt(edgeCell);

            if (own.y == TERRAIN_FLOOR)
            {
                // 테두리 바닥 = 흐리지 않음(벽 그림자만, 흔들지 않고)
                half3 col;
                if (IsBorderFloor(own.x))
                {
                    col = BorderColor(own.x, cell, pq) * WallShadeAt(pq, cell);
                }
                else
                {
                    int2 blendCell = (int2)floor(pq + w * _FloorWarp);
                    uint3 blend = CellAt(blendCell);
                    bool take = blend.y == TERRAIN_FLOOR && !IsBorderFloor(blend.x); // 테두리 바닥으로는 안 흐린다
                    int2 src = take ? blendCell : cell;
                    uint id = take ? blend.x : own.x;

                    // 흔든 위치가 벽 = 벽 턱(그림자 한 번만 — 거리 그림자와 겹쳐 곱하지 않는다)
                    half shade = IsWallType(edge.y) ? (half)_WallShade : WallShadeAt(pq + w * _EdgeWarp * 0.5, cell);
                    col = FloorColor(id, src, pq) * shade;
                    if (edge.y == TERRAIN_CHASM) col = lerp(col, _ChasmColor.rgb, 0.8);
                }
                return half4(col, 1) * input.color;
            }

            // 벽·구렁 칸: 흔든 위치가 바닥이면 바닥이 파고든다(그 바닥 칸 기준, 벽 바로 옆이라 그림자 진하게).
            // 테두리 바닥은 안 파고든다. 반환은 한 번(이른 return은 초기화 안 된 변수 경고)
            // 단단한 칸 = 올린 자리(pq − 높이)의 칸 무늬(V-2b) — 둘레가 다 벽인 칸은 줄 덮개가 안 그려서 여기가 윗면. 올린 자리가 단단한 칸이 아니면(가장자리, 덮개가 덮음) 제자리
            half4 res = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
            if (edge.y == TERRAIN_FLOOR && !IsBorderFloor(edge.x))
                res = half4(FloorColor(edge.x, edgeCell, pq) * WallShadeAt(pq, edgeCell), 1);
            else if (IsSolidType(own.y))
            {
                float2 q = pq - WallLiftVector();
                int2 cq = (int2)floor(q);
                uint3 u = CellAt(cq);
                bool lifted = InMap(cq) && IsSolidType(u.y);
                res = lifted ? SolidColor(u, cq, q) : SolidColor(own, cell, pq);
            }
            return res * input.color;
        }

        // 벽 줄 덮개(V-2b) — 맵 줄 하나(uv.y = 줄)의 가장자리 벽 칸만. 윗면 = 발자국을 높이만큼 화면 위로, 옆면 = 그 사이를 쓸고 간 자리(깊을수록 어둡게).
        // 옆면은 발자국 경계 바로 아래 칸이 벽이면 안 그림(그 벽 윗면이 앞에서 덮음) → 벽끼리 정렬 순서에 안 기댄다. 정렬 = 줄마다(StructureSort 규칙)
        half4 WallOverlayFragment(Varyings input)
        {
            float ppc = PixelsPerCell();
            float2 pq = (floor(input.cellPos * ppc) + 0.5) / ppc;
            int row = (int)round(input.uv.y);
            float2 lift = WallLiftVector();
            float2 q = pq - lift;

            int2 c;
            uint3 u;
            half4 res = half4(0, 0, 0, 0);
            if (SolidAt(q, c, u) && c.y == row)
            {
                res = SolidColor(u, c, q);
            }
            else
            {
                int steps = max(1, (int)round(_WallLift * ppc));
                float2 prev = q;
                [loop] for (int k = 1; k <= 32; k++)
                {
                    if (k > steps) break;
                    float t = (float)k / steps;
                    float2 qk = q + lift * t;
                    if (SolidAt(qk, c, u) && c.y == row)
                    {
                        int2 pc = (int2)floor(prev);
                        bool hidden = any(pc != c) && IsWallType(CellAt(pc).y);
                        if (!hidden)
                        {
                            half4 col = SolidColor(u, c, qk);
                            res = half4(col.rgb * lerp(_WallSideTop, _WallSideBottom, (half)t), col.a);
                        }
                        break;
                    }
                    prev = qk;
                }
            }
            return res * input.color;
        }

        half4 MapFragment(Varyings input)
        {
            half4 res;
            [branch] if (_WallOverlay > 0.5) res = WallOverlayFragment(input);
            else res = TerrainFragment(input);
            return res;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex TerrainVertex
            #pragma fragment Frag2D
            half4 Frag2D(Varyings input) : SV_Target { return MapFragment(input); }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex TerrainVertex
            #pragma fragment FragForward
            half4 FragForward(Varyings input) : SV_Target { return MapFragment(input); }
            ENDHLSL
        }
    }

    Fallback "Sprites/Default"
}
