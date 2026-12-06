# 렌더링 — 두께(탑다운 입체감)

## 두께 셰이더 — `Gunner/CommonUnit` (2026-11-30)

탑뷰 그림을 탑다운처럼 보이게, **스프라이트 하나로** 옆면을 만든다. SpriteRenderer를 겹쳐 쌓지 않는다.
셰이더 그래프 `CommonUnitShader`를 HLSL(`05.Materials/Shader/CommonUnit.shader` + `Include/SpriteExtrude.hlsl`)로 옮겼다. 피격 깜빡임(`_HitBlinkColor`·`_HitBlinkLevel`, Negation 블렌드)은 그대로. 옛 그래프 파일은 지웠다(2026-12-01).

- **정점** — 사각형에서 가운데보다 화면 아래쪽에 있는 꼭짓점을 두께만큼 **화면 아래(카메라 아래)** 로 늘린다. UV도 같은 비율(PPU / 텍스처 크기)로 늘려 그림이 일그러지지 않는다. 방향을 카메라에서 정하므로 **도는 기체도, 도는 카메라(마우스 시점)에서도 두께는 늘 화면 아래**
- **조각** — 윗면이 비었으면 위로 거슬러 올라가며(`_Steps`번) 처음 걸리는 불투명 픽셀이 옆면. 깊을수록 어둡다(`_SideShadeTop→Bottom`, `_SideColor`). 반투명 가장자리는 옆면 위에 얹는다
- **노멀 패스** — 옆면은 화면 아래를 향한 노멀. 아래에서 오는 2D 조명에 옆면이 밝아진다
- 패스 셋: `Universal2D`(조명) · `NormalsRendering` · `UniversalForward`(2D 렌더러 밖)

### 두께는 머티리얼 값

물체 종류마다 머티리얼을 나눈다 — 같은 머티리얼끼리 묶어 그리기(2D SRP Batcher)가 유지된다.

| 머티리얼 | 두께 | 쓰는 곳 |
|---|---|---|
| `Unit_Common` | 0.12, 6단계 | 기체 파츠 |
| `World_Block` | 0.45, 12단계 | 자원 블록, 건물 |

건설 드론은 떠 있는 물체라 기본 `Sprite-Lit-Default`(두께 없음).

### 조건

- **메시는 Full Rect.** Tight 메시는 실루엣에 붙어 늘릴 꼭짓점이 엉뚱해진다. `Unit_Common`을 쓰던 스프라이트 6개(Unit_Drill_1·Unit_Weapon_1·Unit_Booster_1·Unit_Core·Block_Placeholder·Circle_64)를 Full Rect로 바꿨다. 새 스프라이트도 그렇게
- **피벗은 스프라이트 안에.** "가운데보다 아래쪽 꼭짓점"을 고를 때 쓴다
- **시트에서 잘라 쓴 스프라이트(Multiple)** 는 영역 밖이 이웃 그림이다 → `SpriteExtrusion` 컴포넌트가 UV 영역·PPU를 넣는다(MaterialPropertyBlock). 이 렌더러들은 배칭에서 빠진다 — 파츠 정도의 수에만. 블록·건물처럼 많은 것은 **텍스처 하나 = 스프라이트 하나**로(셰이더 기본 영역 0~1이 맞는다). `SpriteExtrusion._thicknessOverride`로 그 렌더러만 두께를 바꿀 수 있다
- 텍스처 크기는 셰이더의 `GetDimensions`로 읽는다 — `_MainTex_TexelSize`를 머티리얼 상수에 두면 2D SRP Batcher가 꺼진다([INCIDENTS](../INCIDENTS.md))
- **회전이 클수록 옆면 가장자리가 조금 잘린다** — 아래쪽 두 꼭짓점만 늘리기 때문. 두께가 작은 기체는 눈에 안 띈다

### 아직

- Y 정렬(아래 물체가 앞) — 옆면이 아래 물체와 겹칠 때 필요. 정렬 레이어 구성 전체에 걸리는 일이라 따로
- 격자 블록(M6)은 구역별 메시(윗면+앞면)가 더 싸다 — 그때 다시
