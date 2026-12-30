# 렌더링 — 두께(탑다운 입체감)

## 두께 셰이더 — `Gunner/CommonUnit` (2026-11-30)

탑뷰 그림을 탑다운처럼 보이게, **스프라이트 하나로** 옆면을 만든다. SpriteRenderer를 겹쳐 쌓지 않는다.
셰이더 그래프 `CommonUnitShader`를 HLSL(`05.Materials/Shader/CommonUnit.shader` + `Include/SpriteExtrude.hlsl`)로 옮겼다. 피격 깜빡임(`_HitBlinkColor`·`_HitBlinkLevel`, Negation 블렌드)은 그대로. 옛 그래프 파일은 지웠다(2026-12-01).

- **정점** — 사각형을 "원래 + 두께만큼 민 것"을 감싸는 상자로 **축마다** 늘린다(오브젝트 공간 x·y 각각, 두께 방향 쪽 변만). UV도 같은 비율(PPU / 텍스처 크기)로 늘려 그림이 일그러지지 않는다. 방향을 카메라에서 정하므로 **도는 기체도, 도는 카메라(마우스 시점)에서도 두께는 늘 화면 아래**
  - 2026-12-06 고침: 예전에는 "가운데에서 아래쪽 꼭짓점"만 통째로 밀어서, 비스듬할 때 옆 꼭짓점 하나가 안 밀려 옆면 모서리가 대각선으로 잘리고 각도가 문턱을 넘을 때마다 튀었다. 축별로 미는 양은 각도에 따라 연속으로 변한다
- **조각** — 윗면이 비었으면 위로 거슬러 올라가며(`_Steps`번) 처음 걸리는 불투명 픽셀이 옆면. 깊을수록 어둡다(`_SideShadeTop→Bottom`, `_SideColor`). 반투명 가장자리는 옆면 위에 얹는다
- **노멀 패스** — 옆면은 화면 아래를 향한 노멀. 아래에서 오는 2D 조명에 옆면이 밝아진다
- 패스 셋: `Universal2D`(조명) · `NormalsRendering` · `UniversalForward`(2D 렌더러 밖)
- **올림(V-2a)** — `_Lift`(월드, <0 = `_Thickness`) = 클립 위치에만 `positionOS + ExtrudeLiftOS()`(뷰 위쪽 × lift, 오브젝트 공간으로). 윗면이 두께만큼 올라가 옆면 아래 끝 = 발자국 아래 끝(물체가 발자국 위에 선다). 충돌·소켓은 발자국 그대로. `buildPos`는 올리기 전 값 → 디졸브 칸 그대로. 두께 0 재질이 같은 물체의 두께 재질과 맞추려면 `_Lift`를 그 두께로(아래 표)
- **건설 디졸브(U-3)** — `_BuildRemaining`(= 1 − 진행률, 기본 0 = 끔 — 빠지거나 0으로 읽혀도 다 보임, 균일 분기로 빠짐)·`_BuildRect`(오브젝트 공간 가운데 xy·반 크기 zw). `BuildMask(posOS)`: 칸 = `floor(posOS × PPU)`(텍셀 아님 → Sliced 그림도 월드 픽셀 격자), 문턱 = (1 − 가장자리 거리(체비셰프))×0.85 + 해시×0.15 → 가장자리부터. 옆면 단계도 `posOS − downOS·t`로 판정 → 사라진 윗면은 옆면도 없음. 안 지은 칸 = 청사진(알파 0.14, `BuildTint`), 막 지은 칸(문턱 0.05 안) = 밝게. varying `buildPos`(posOS, downOS) 패스마다 TEXCOORD 하나. 값은 `Building`이 렌더러별 MPB로

### 두께는 머티리얼 값

물체 종류마다 머티리얼을 나눈다 — 같은 머티리얼끼리 묶어 그리기(2D SRP Batcher)가 유지된다.

| 머티리얼 | 두께 | `_Lift` | 쓰는 곳 |
|---|---|---|---|
| `Unit_Common` | 0.15 | −1(=0.15) | 기체 파츠 |
| `Unit_Flat` | 0 | 0.15 | 기체 평면 파츠·FactionGlow 평면 복사본 — Unit_Common 두께와 손으로 맞춤 |
| `World_Block` | 0.4375(7px), 16단계 | −1 | 자원 블록, 건물 |
| `World_Overlay` | 0 | 0.4375 | 건물 `Work` 작동 시트 — World_Block 두께와 손으로 맞춤 |
| `World_Flat` | 0 | 0 | 컨베이어(물건 그림 Effect_Front가 발자국에 그려져 평면) |
| `M_HitFlash` | 0 | −1 | CommonUnit 아닌 렌더러 번쩍임(올림 없음 — 원래도 평면) |

건설 드론은 떠 있는 물체라 기본 `Sprite-Lit-Default`(두께 없음).

### 조건

- **메시는 Full Rect.** Tight 메시는 실루엣에 붙어 늘릴 꼭짓점이 엉뚱해진다. `Unit_Common`을 쓰던 스프라이트 6개(Unit_Drill_1·Unit_Weapon_1·Unit_Booster_1·Unit_Core·Block_Placeholder·Circle_64)를 Full Rect로 바꿨다. 새 스프라이트도 그렇게
- **피벗은 스프라이트 안에.** "가운데보다 아래쪽 꼭짓점"을 고를 때 쓴다
- **시트에서 잘라 쓴 스프라이트(Multiple)** 는 영역 밖이 이웃 그림이다 → `SpriteExtrusion` 컴포넌트가 UV 영역·PPU를 넣는다(MaterialPropertyBlock). 이 렌더러들은 배칭에서 빠진다 — 파츠 정도의 수에만. 블록·건물처럼 많은 것은 **텍스처 하나 = 스프라이트 하나**로(셰이더 기본 영역 0~1이 맞는다). `SpriteExtrusion._thicknessOverride`로 그 렌더러만 두께를 바꿀 수 있다
- 텍스처 크기는 셰이더의 `GetDimensions`로 읽는다 — `_MainTex_TexelSize`를 머티리얼 상수에 두면 2D SRP Batcher가 꺼진다([INCIDENTS](../INCIDENTS.md))

### 땅 물체 정렬 — `StructureSort` (V-2a)
- 맵 벽 줄 덮개(V-2b)도 같은 대역·같은 `OrderFor` — [map](map.md#벽-높이-v-2b)

- 대상 = `ApplyFootprint(root, center, 한 변)`: 건물(`BaseBuilder.Spawn`, size·칸)·광석(`ResourceNode.Setup` footprint — 기지 `_nodeCells`×칸 = 2, 필드 1)·`FieldCrate.Start`(1)·`ContractUplink.Start`(1)·`OutpostSite.Build` 본체(Size·칸)·`SupplyCrate` 착지 순간(1). 렌더러 중 Background·Object 층 것 → Object 층, 순서 = `BaseOrder`(−20000) + clamp(−round(아래끝×4), ±10000) + 물체 안 순서. 아래 끝 낮을수록 앞. 발자국 안 겹치면 늘 맞음
- 물체 안 순서(0~3): Background 것(원래 − 최소 Bg) 먼저, Object 것은 그 뒤(Bg 폭 + 원래 − 최소 Obj). 넘치면 3 + LogWarning. 이미 대역(≤ −10000+4)이면 대역 안 차이 그대로(멱등). static 캐시 SubsystemRegistration 리셋
- 대역 밖(늘 위): `WorldItem`(떨어진 아이템)·`SupportStrike`·놓기 미리보기·보급 상자 떨어질 자리 표시. Effect_Back은 늘 아래
- 새 정렬 레이어 ✗ — 2D 조명(Light2D)의 대상 레이어 목록에 안 들어 까맣게 나옴(V-2a에서 겪음)
- Unit·Effect_Front(포탑 머리·내구도 줄·드론)는 안 건드림. 포탑 Plate = Sprite-Lit-Default(올림 0) → 머리(Unit, 올림 0)와 맞음, 공사 그림만 World_Block
- 연출 기준점 `Lifted(p, LiftOf(go))` — LiftOf = 렌더러 재질 최대 올림(`_Lift`<0 → `_Thickness`, 꺼진 것 포함, 인스턴스별 캐시). AutoMiner 빔 양 끝·ConstructionDrone 쓸기 중심. 내구도 막대(로컬 +y)는 안 옮김
- 확인 값: AutoMiner (5,13) −20048/Work −20047, 구리 광석 (3,13) −20050, 센터타워 −19988

### 아직

- 기체(Unit 층)는 건물(Object 층) 뒤에 있어도 늘 앞. 기체 머즐 소켓은 올린 그림보다 0.15 아래
- 격자 블록(M6)은 구역별 메시(윗면+앞면)가 더 싸다 — 그때 다시

## 진영 발광 — `FactionGlow` + CommonUnit Faction Glow (E-4, 2026-12-28)

- 셰이더(`SpriteExtrude.hlsl`): `AccentMask` — `_Emission` 기본값 "red"(1,0,0) = 마스크 없음 → 채도·명도 smoothstep(`_GlowSatMin` .45, `_GlowValMin` .3). 마스크 있으면 g 채널. `ApplyAccentGlow(lit, raw, vcol, uv, isSide)` = 조명 뒤 `lerp(lit, _GlowColor·_GlowIntensity(1.3)·(.55+.45·max(raw)), m)`, m = mask·`_GlowStrength`·(1-`_HitBlinkLevel`)·(옆면 .5). Universal2D·UniversalForward 둘 다. `_GlowStrength` 기본 0 → 안 건 재질은 그대로
- `FactionGlow`(유닛 루트): `_color`·`_strength`·`_flatMaterial`(Unit_Flat = Unit_Common 두께 0). Start·`MechaAssembler.OnAssembledEvent`에서 밑 SpriteRenderer 재질을 런타임 복사본(DontSave, (원본,색,세기)마다 하나 — 배칭 유지)으로. CommonUnit → 그 복사본, Sprite-Lit-Default → Unit_Flat 복사본, 그 밖 셰이더 그대로. `Shadow`·`ShieldHitArea`(깨짐 잔상 `ShieldBreakGhost` 포함) 밑·이름 `PartShield.VisualName`(파츠 실드 껍질) 제외. static 캐시 = `SubsystemRegistration`에서 복사본 Destroy + 비움, 에디터는 `playModeStateChanged` ExitingPlayMode에서도 DestroyImmediate(도메인 리로드가 DontSave 복사본을 안 지움 — 전엔 플레이마다 쌓였다). `SourceOf(m)` = 복사본이면 원본(발광 0). 조준점 = Sprite-Unlit, 기체 밖 → 안 바뀜. 번쩍임 중(`HitFlashFeedback.OriginalMaterial(r) != sharedMaterial`) 건너뜀
- 외곽선: 셰이더 `_GlowOutline`·`SilhouetteEdge`는 남았지만 꺼짐 — U-1에서 `FactionGlow._outline` 삭제, 변형은 늘 `_GlowOutline`=0(강조색 부분만 빛남). 변형 키 (원본,색,세기). 적 붉은 테두리는 별도 `HostileRim`(그림자 복제)
- 붙은 곳: `PlayerMecha`(시안 .25,.9,1) · `03.Prefabs` Agent 루트 적 전부(붉은 1,.22,.16; 변형 `Enemy_Test`는 `TestEnemy` 상속). 건물·블록 안 붙임
- 번쩍임: CommonUnit은 재질 안 바꾸고 MPB `_HitBlinkLevel` → 발광 빠짐. 끝나면 `SetPropertyBlock(null)`(SRP 배처 복귀), `SpriteExtrusion` 달린 렌더러만 블록 두고 0. 부위 파괴 조각(`PartBreakFeedback.CopyInto`)은 `FactionGlow.SourceOf` 원본 재질(발광 0, 블록 없음 → 배칭) → 안 빛남
- 확인(플레이): 거미 CommonUnit 20·Flat 1 발광, 그림자 2 제외 · 플레이어 시안 5+1 · 맞은 뒤 재질 유지·blink .55

## 아트 슬롯 — `ArtSlotTableSO` (결정 I)

- 원본 = 표 `art` 참조(창에서 이음, 어느 폴더든, 복사 X). 대체 폴더 `Assets/02.Sprites/Art/`(PixelLab 출력) — 파일 이름(확장자 뺀) = 슬롯 이름, 칸이 비었을 때만 채움
- 목록 원본 = `ArtSlotCatalogSO`(`Effect/Art/Editor/`, 에셋 `Assets/08.SO/Editor/ArtSlotCatalog.asset`, 에디터 전용): `Entry{slot, category(ArtSlotCategory — int 저장, 뒤에만 추가), usedBy, sizePx, frames, directions, linked, placeholder(미리보기), placeholderNote, notes}`. 새 슬롯 = 여기에 더함(ART.md 아님). 상태 `StatusOf` = 표 `GetArt` 있으면 완료(폴더 무관) / placeholder·placeholderNote 있으면 임시 / 빈칸
- 창 `ArtSlotWindow`(`Tools/Art Slots`): 분류·상태 필터·검색, 줄 = 미리보기(art 없으면 placeholder 흐리게)·상태·크기·쓰는 곳·Sprite ObjectField(끌어 놓기·고르기, 서브 스프라이트 OK)·파일 보기(ping). `Link(slot, sprite)` = 표 entry.art에 참조만(Undo·SaveAssetIfDirty, null = 끊기), 파일·임포트 설정 안 건드림. 툴바 Sync·카탈로그 선택
- `ArtSlotImporter`(AssetPostprocessor, `Effect/Art/Editor/`): 그 폴더 텍스처 = Sprite Single · Point · Uncompressed · mip 끔 · **Full Rect**(두께 셰이더·Sliced 늘이기 조건) · PPU `ArtSlotTableSO.PixelsPerUnit`(16). 들여올 때마다 덮어씀. 넣기·지우기·옮기기·카탈로그 저장 → `delayCall` `Sync`(창 툴바 Sync도) — 런타임 표 줄 = 카탈로그 슬롯(이름·순서 다르면 다시 지음, art는 슬롯 이름으로 옮겨 담음), art 있으면 그대로 / 비었으면 Art/<슬롯>.png로 채움 / 빠진 참조는 비움, Art 폴더의 카탈로그에 없는 이름 경고
- `ArtSlotTableSO`(`Resources/ArtSlotTable`): `Entry{slot, art}`만(메타는 카탈로그 — 빌드에 안 실음, `#if UNITY_EDITOR` 필드는 직렬화 배치가 갈려 안 씀). art는 창 `Link`로(YAML 직접 X). `GetArt(slot)` → 없으면 null
- `ArtSlotSprite`(SpriteRenderer 옆): `Awake`에서 `GetArt` 있으면 교체, 없으면 그대로. `_fitPlaceholderBox`(기본 켬) = drawMode Sliced + size = 임시 그림 크기 → Transform·콜라이더 그대로. 꺼진 오브젝트(약점)는 처음 켜질 때 바뀜. 렌더러를 베끼는 곳(`PartBreakFeedback.CopyInto` 파편·잔해, `ShieldFeedback` 잔상)은 `ArtSlotSprite.CopyShape`(sprite + drawMode + size) — sprite만 베끼면 그린 크기로 나옴. `_clearTint` = 바꿀 때 color 흰색(임시 구분 색 제거). `_hideWithArt[]` = 바꾸면 끄는 임시 조각(그림 없으면 그대로)
- `BuildingWorkAnim`(`Effect/Art/`): 작동 시트 `Building_*_Work`(가로 정사각 칸 N, 임포터가 Multiple 슬라이스). 표는 시트의 한 칸만 → 그 sprite의 texture에서 칸 = rect.height, N = width/칸으로 `Sprite.Create`(칸 x = i×칸, 텍스처 왼쪽부터 — 표의 칸이 몇 번째든 같은 시트. 가정: 텍스처 = 시트 한 장, 아틀라스 금지, 어긋나면 경고. PPU 16, 피벗 가운데, FullRect, DontSave), 슬롯별 static 캐시 — SubsystemRegistration·에디터 ExitingPlayMode에 DestroyImmediate. 쉼 = 0칸, `IBuildingActivity.IsBusy` && `Building.IsOperational` = 1..N-1 반복 `_fps` 8, deltaTime(표현 전용). Animator 없음
- 대체 파일은 `.png`만(`FindSlotSprite`). 폴더의 psd·aseprite 등은 Sync 때 경고. Sync는 넣기·지우기 + 도메인 리로드마다(`SyncOnLoad`). 지운 파일 칸 = 빠진 참조(== null이지만 진짜 null 아님) → `ReferenceEquals`로 잡아 비워 저장
- 연결됨(건물, 2026-12-28): BuiltVisual 스케일 1 + Sliced size = 칸(3 / 센터타워 6 / 자동 채굴기 2) + `ArtSlotSprite` `Building_<이름>`(fit 끔, clearTint) + 자식 `Work`(order +1, `BuildingWorkAnim` `Building_<이름>_Work`). 조립기 슬롯 = `Building_Assembler`. 포탑 둘: Plate(2×2 Sliced) = `Building_TurretBase`, hide Base. Head/Gun(rz 90 — 그림 +X를 머리 +Y로, scale 1/머리 스케일 → 원래 32px = 2칸) = `Building_GunTurret_Barrel`/`Building_GrenadeTurret_Barrel`, hide Body·Barrel(셋 다 SR만 — 무기·콜라이더 없음). 포신 그림 = 둥근 머리 가운데(32px 중 x10~21·y10~21, 피벗 가운데 그대로), 끝 x30 → GunSocket 머리 로컬 y = 0.9/머리 스케일(월드 0.9, 끝 ≈1.0). 작동 시트 칸 = 껍데기 크기(3/6/2) 확인. 벽·벨트는 슬롯 없음
- 연결됨: `Enemy_Boss_Spider` Head/Visual = `Boss_Spider_Body`, Leg_0~5 = `Boss_Spider_Leg`, WeakPoint = `Boss_Spider_WeakPoint`. 공용 프리팹(Enemy_Test·드론)은 안 붙임 — 붙이면 같은 프리팹 쓰는 적 전부 바뀜
- 확인(2026-12-23): Circle_128 복사 → PPU 16·Point·FullRect, 표 채움, 약점 Sliced size 4(임시와 같음), 엉뚱한 이름 경고, 지우면 표 비움. (2026-12-25) 슬롯 30(옛 ART.md 표 28 + 맵 타일 2), 더미 슬롯 → 완료·PPU 16·표 채움 → 지움. (2026-12-26) 복사 → 참조로 바꿈: `Boss_Spider_Body` = `02.Sprites/Unit_SpiderType_Body.png`(Art/ 복사본 지움), Sync 뒤 유지·완료

## 바닥 격자 — `Gunner/GridBackground` (2026-12-08)

주둔지 바닥(`Environment/Background`, `Garrison_Grid.mat`). 2D Lit, 월드 좌표로 선을 긋는다.

- 원점·칸 크기는 머티리얼 값(`_GridOrigin`·`_CellSize`) — 기지 격자(`BaseGrid`)와 맞춘다. 격자를 옮기면 같이 바꿀 것
- 선 굵기는 **화면 픽셀**(`fwidth`) — 셰이더 그래프의 월드 단위 굵기(0.026)는 1픽셀보다 가늘어 줌에 따라 선이 사라지거나 두 줄씩 보였다
- `_MajorEvery`칸마다 굵은 선(0 = 끔)
- `HLSL`에서 `line`은 예약어 — 변수 이름으로 못 쓴다
