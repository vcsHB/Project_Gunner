# 맵 (필드, 단계 8)

필드 = 손으로 그린 고정 맵(`.gmap` 파일). 저장 없음 — 출격마다 파일에서 만든 `MapDataSO`에서 처음 상태로.

## 데이터 흐름

```
맵 에디터(MapEditorScene) ─저장→ persistentDataPath/Maps/<이름>.gmap   내장 = StreamingAssets/Maps/<이름>.gmap
RegionDataSO._mapFile("OuterRuins") ─SortieMap.BuiltIn→ MapFile.Load → ToMap → MapValidator(오류면 null) → MapDataSO(캐시)
FieldMap.Awake: PickRegion(지역 맵) → PickChosen(고른 파일·시험 출격, 한 번) → 없으면 _fallbackMapFile
FieldMap.Load(map) → Lay(): MapGrid 새로 + MapBlocks 새로 + MapChunkView.Bind + 탈출 지점 + 상자(FieldCrate, 굴림) + OnLoadedEvent
  구독: FieldEnemySpawner(적 자리), ResourceFieldGenerator.PlaceFromMap(광석), HudFieldMinimap(안개)
```

- 옛 타일맵 저작(MapAuthoring·MapBaker·*Tile·팔레트·맵 프리팹·`Map_OuterRuins.asset`) M-5b에서 지움. `MapDataSO`는 에셋 메뉴 없음 — 런타임 그릇만
- 그림: `MapTileSetSO`(`TileSet_Temp`) — 지형별 스프라이트 묶음·mapColor(미니맵)
- 바닥 종류: `MapDataSO._floor` byte[](칸 Id, 행 우선, 길이 ≠ 칸 수면 `HasFloor` false → 전부 0). `Write(..., floor:)` 선택 인자 — null이면 같은 크기일 때 기존 바닥 유지, 크기 바뀌면 비움
- 시험 맵 `OuterRuins.gmap`(외곽 폐허, 160×120, 지역 `Region_OuterRuins`·IngameScene 대체 맵). 실제 맵은 사용자가 그림. 출발점 (24,24), 반경 60 안 약한 무리 3(R-4), 첫 상자 (38,30). 시험 적(9000) 자리 없음

### 출격 맵 — SortieMap (`Map/File/SortieMap.cs`, static)

- `BuiltIn(fileName)` 내장 파일 → 검사 통과 맵, 이름별 캐시(`DontUnloadUnusedAsset`, 지우지 않음). 실패 = 경고 + null(캐시). 무거움(전체 읽기+검사)
- `HasBuiltIn(fileName)` = 파일 있음 + 헤더(`MapFile.PeekName`)만, 캐시 `s_present` → `RegionDataSO.HasMap`(false = 잠긴 지역). 전체 검사는 `PreloadRegions()` — 주둔지 로드마다(`SceneFlow.HandleSceneLoaded`, `mode != Additive` — 첫 씬 mode 4) 캐시(`s_builtIn`·`s_present`) 버리고 다시 읽음 = 에디터에서 고친 파일 반영
- 출격 `SceneFlow.ResolveDestination` — 고른 지역 Map null이면 `SelectedRegion`(FirstOpen) 다시, 바뀌면 토스트 `ui.sortie.regionFallback`, 남은 지역 없음 = `ui.sortie.noRegion`·출격 안 함. `CanSortie`도 SelectedRegion null 검사
- 필드에서 맵 못 깔면 `FieldMap._failed`(밖에 안 냄) — 안 깖(Grid·`MapGrid.Current` null) → Start(-200, 다른 Start보다 먼저) 토스트 `ui.map.fieldFail` + `ReturnToGarrison(true)`(기체 먼저 떠남). 적 자리·광석·하이브 경계·미니맵 = Grid null이면 건너뜀
- `CanSortie` — 고른 파일(`PendingName`) 있으면 열린 지역 없어도 통과
- `LoadChecked(path, out error)`/`Check(map, out error)` — 오류면 맵 버림
- `ChooseFile(path)` 다음 출격 한 번(치트 "다음 출격 맵"). 실패 = 토스트. 시험 출격 중 거부(`ui.map.chooseInTest`, 치트도 막음) — IsTest 안 건드림. 고른 맵은 지역 비움(탐사·의뢰 기록 안 섞임)·위협은 지역 것
- 시험 출격 `SetTest(map)`/`EndTest()`/`IsTest` — `SceneFlow.TestSortie` → FieldScene, 위협 1, 저장 꺼짐(에디터 시작이라 SaveSystem.Enabled false + TestSortie가 `CloseSession` → `SaveSystem.SessionOpen` false = SaveGarrison·SaveBeforeSortie 건너뜀), 안내 끔(`TutorialDirector`), 일시정지 "에디터로". `ReturnToGarrison`(탈출·파괴) → `ReturnToMapEditor`(기체 버림, `CloseSession`, MapEditorScene, 씬 없으면 TitleScene + `MapEditorController.ClearStash`). 에디터 문서·경로·dirty·카메라는 `MapEditorController` static 보관 → Start에서 복원
- 고른/시험 맵 = FieldMap `_owned` → OnDestroy·Load에서 `Discard`. 내장 캐시는 주둔지 로드 때만 지움
- 실제 출격 맵 고르기 UI 없음(PanelPlanetMap = GarrisonScene 프리팹) — 치트만

## 바닥 — FloorDefSO / FloorDatabaseSO (그림만, 판정 없음)

- `Map/Floor/`. 에셋 `08.SO/Map/Floors/Floor_<키>`, 표 `Resources/Map/FloorDatabase`(`FloorDatabaseSO.Instance`)
- `FloorDefSO`: `_id` byte · `_key`(맵 파일용, 불변) · `_displayName` · `_sprites`(선택, Floor 타일과 같은 크기·형식) · `_tint` · `_noise`(칸 해시 밝기 ±) · `_mapColor`(아직 미니맵 안 씀). 칸별 고르기·색은 셰이더가
- 표: `_default`(Id 0) + `_floors` + `_nextId` 커서. OnValidate → `ReconcileIds(guidOf)` = `MapDefIds.Reconcile<T>`(바닥·벽 공용, `IMapDefId`)(테스트는 guidOf 대신 넣음): 커서 ≥ 목록 최대 Id + 1로 올림(Undo·git 되돌리기 대비) → GUID 다른 것(`FloorDefSO._idGuid` ≠ 실제 GUID — Ctrl+D는 기록까지 복사) 미루고 맞는 것이 먼저 Id 잡음 → GUID 다른 것 중 Id 안 겹치면(.meta 재생성) Id 유지·GUID만 다시 적음, 겹치면 복제본 → 복제본·Id 0·겹친 것(GUID 기록 없는 것끼리는 뒤쪽)에 커서 Id + GUID 기록. 기록 없는 원본은 Id 그대로 GUID만 적음. 테스트에서 SerializedObject.Apply는 OnValidate를 부르니(에셋 GUID 없음) 표 필드는 리플렉션으로 채움. `_id`는 `[ReadOnly]`. `Find(byte)` 모르는 Id → 기본. `FindByKey`. `s_instance` SubsystemRegistration에서 비움
- Id: 0 Concrete · 1 Dirt · 2 Metal · 3 Sand · 4 Moss · 5 Rubble · 6 Gravel · 7 CrackedRock · 8 HiveMembrane · 9 TreadPlate · 10 RivetPanel* · 11 PerforatedPlate · 12 Grating* · 13 HexTile · 14 GroovedPlate · 15 RustPlate · 16 HazardYellow* · 17 HazardRed* · 18 AngledPanel*, 커서 19 (* = 테두리). 에셋·슬롯 이름 = `Floor_<키>`. F-3 그림 19장 연결(`Art/Floor_<키>.png`, 보통 = `_sprites` 1장, 테두리 = `_borderSheet`), 그림에 색이 있어 `_tint` 전부 흰색. GroovedPlate 지도 색 회색(0.35,0.37,0.42). `FloorBorder_Temp`는 쓰는 곳 없음(임시 남김)
- 임시 그림 밝기: Floor 타일 평균 ~0.22, `FloorBorder_Temp` 판 평균 ~0.23로 맞춤(같은 `_tint`가 같은 밝기). 슬롯 그림은 `linked` 꺼짐 — Art/ 폴더 PNG는 표(`ArtSlotTable`)까지만 채움, `_sprites`/`_borderSheet`는 손으로 잇기. 48×32 Art/ PNG = Single·Full Rect·PPU 16으로 들어와 `FloorAtlas`가 조각 5로 받음(확인 ✅)
- `MapGrid.GetFloor(x,y)` byte(맵 밖 0). 게임 중 안 바뀜
- `FloorAtlas.Build(db, tileSet)`(Bind에서, Clear에서 Destroy, null 안 줌): `Texture2DArray` R8G8B8A8_SRGB(조각 0.. = TileSet Floor 스프라이트(기본·대체), 뒤로 def별 스프라이트). CopyTexture는 실패해도 안 던짐 → 미리 검사(`CanCopyDirect`: 형식 = ArrayFormat·정수 좌표·텍스처 안쪽) 맞으면 `Graphics.CopyTexture`, 아니면 임시 RT Blit → CopyTexture(RTToTexture 필요). RT 형식은 원본 sRGB 여부 따라 SRGB/UNorm(바이트 그대로 — linear 원본 감마 이중 방지). Blit 전후 `RenderTexture.active` 복원. 크기 다르면 경고 후 뺌, 255장 넘으면 경고 후 뺌. Basic 없음·Blit 필요한데 RTToTexture 없음·예외 = `ColorOnly`(흰 한 층, 색·노이즈만) + 경고 한 번(static) + `Info` 256×4 RGBA32 linear(줄0 바닥 색 rgb(0~1 clamp)·노이즈/0.3, 줄1 첫 조각·개수 — 모르는 Id는 기본 def, 줄2·3 = 벽 같은 꼴 — 개수 0 = 메시 `_MainTex` × 색). 첫 조각 byte라 조각 합 ≤ 255. Info는 읽기 불가(Apply makeNoLongerReadable). Destroy = 플레이 중 Destroy, 에디터 DestroyImmediate. 경고 플래그 SubsystemRegistration 리셋. 셰이더 `_PixelsPerCell`은 max(1) — 블록 없이 그려도 NaN 없음
- 칸 텍스처 `MapChunkView.CellTexture` RGBA32(stride 4: R 바닥 Id, G TerrainType, B 벽 Id(풀린 값, 벽 아니면 0), A 0 = 예약(안 씀), Point·Clamp, w×h) → 블록 `_MapCells`·`_MapCellsRect`(원점 xy·폭·높이) + `_FloorArray`·`_FloorInfo`·`_PixelsPerCell`·`_WallShade`. `OnCellChangedEvent`면 G·B 고치고 프레임에 한 번 통째 Apply. 블록은 맵이 바뀌어도 재사용 — Create마다 바닥 값 전부 다시 넣음
- 셰이더 `05.Materials/Shader/MapTerrain.shader`(`Gunner/MapTerrain`, 머티리얼 `World_Terrain`): 위치를 그림 픽셀(1/`_PixelsPerCell`) 가운데로 끊고 2채널 값 노이즈(`_WarpScale`)로 흔듦. Floor 칸 = `_FloorWarp`(0.42)만큼 흔든 칸이 바닥이면 그 칸 Id·좌표로 색(바닥끼리 섞임) × 그림자 하나(`_EdgeWarp`(0.2) 흔든 칸이 벽 = `_WallShade`, 아니면 3×3 벽 거리 그림자 `_ShadeWidth`), 구렁이면 `_ChasmColor` 쪽. 벽·구렁 칸 = 흔든 칸이 바닥이면 바닥이 파고듦(× 정점 색), 아니면 벽 = `WallColor`(B Id 줄2·3: 조각 있으면 배열, 없으면 `_MainTex` × 색·노이즈) × 정점 색, 구렁 `_MainTex`. 판정 영향 없음. `_MapCellsRect`·`_PixelsPerCell`·`_WallShade`·텍스처는 블록 전용이라 Properties·UnityPerMaterial 밖
- 메시: 칸 사각형 + TileSet 스프라이트 UV, 정점 그림자는 구렁만(바닥 그림자는 셰이더). 청크 한 번 다시 만들기 ≈ 0.26ms(16×16, 1024정점)
- 아트 슬롯 `Floor_<키>` 6줄(임시 = Floor 타일 × 색)

### 테두리 바닥 (F-1)

- `FloorDefSO._borderSheet`(Sprite 하나, 칸 3×2 = 48×32) 있으면 테두리 바닥(`HasBorder`), `_sprites` 무시. 시트: 윗줄 [판 TL][판 TR][안쪽 모서리], 아랫줄 [판 BL][판 BR][빈칸]. 판 = 2×2칸 네 변 테두리(안쪽 16px 주기 이음매 없음, 테두리 ≤ 7px), 안쪽 모서리 칸 = 채움 + 네 귀 안쪽 모서리
- 규칙 `FloorBorder`(C# 짝 — 셰이더 `BorderPiece`와 같게): 칸을 사분면으로, 쪽마다 조각 하나, 텍셀 = 칸 안 좌표 그대로. 가로 이웃(왼쪽 쪽 = W) 같으면 판 반대 칸(안쪽)·다르면 같은 쪽 칸(테두리), 세로 같게, 둘 다 같고 대각 다르면 안쪽 모서리. 같은 바닥 = 지형 Floor·Block + 같은 Id(블록 놓아도 판 이어짐. 맵 밖·벽·구렁 = 다름, 캐낸 벽 칸은 그 칸 바닥 Id대로). = 13장 세트를 사분면으로 쪼갠 것, 1칸 줄 됨. 조각 5장(13장·dual-grid 16장보다 적음, dual-grid는 그림이 남의 칸으로 넘어가 테두리 안 흐림 규칙과 안 맞음)
- `FloorAtlas`: 시트 → 조각 5층(`Piece` = 스프라이트 + 안 오프셋 `FloorBorder.SheetOffset`). 다섯 다 들어가야 테두리(크기 안 맞음·255 넘음 → 되돌리고 색만, `_sprites` 안 씀, `slicesFull`도 되돌림). 테두리 바닥 노이즈 = 0 강제(Info 0줄 a — 2×2 판 칸 밝기 계단 방지). Info 1줄 b = 테두리 첫 층, a = 255 테두리 / 0. ColorOnly면 테두리 끔
- 셰이더: 자기 칸 테두리 바닥 = 흔들지 않음(`BorderColor` × 흔들지 않은 `WallShadeAt`, 구렁 어둡게 없음). 다른 바닥이 흔든 칸이 테두리 바닥이면 자기 것(안 파고듦). 벽 칸으로도 안 파고듦. 반환 한 번씩(이른 return = 초기화 경고 — 하나는 원래 있던 것, 남음)
- 칸 텍스처만 읽으니 MapChunkView·맵 파일 형식 안 바뀜(바닥 Id 그대로). 맵 에디터 칠하기도 그대로 반영
- 임시 그림 `02.Sprites/Map/FloorBorder_Temp.png`(코드로 그린 회색 판: 테두리 3px 어둠·밝음·중간, 귀 리벳, 안쪽 모서리 = max 거리). 지금 어느 바닥에도 안 붙음(F-2가 붙임)
- 시험 `MapTests.FloorBorder_*` 3(알려진 마스크, 256마스크×4쪽 테두리 = 다른 쪽, 격자 마스크)

## 벽 종류 — WallDefSO / WallDatabaseSO (판정은 TerrainType)

- `Map/Wall/`. 에셋 `08.SO/Map/Walls/Wall_<키>`, 표 `Resources/Map/WallDatabase`(`WallDatabaseSO.Instance`, `ResourcePath`)
- `WallDefSO`: `_id`·`_idGuid`·`_key`(불변)·`_displayName`·`_terrain`(OuterWall/WeakWall만)·`_sprites`(선택)·`_tint`·`_noise`·`_mapColor`(미니맵)
- 표: `_defaultOuter`(Id 0 `DefaultOuterId`, 키 Outer)·`_defaultWeak`(Id 1 `DefaultWeakId`, 키 Weak) 고정 + `_walls` + `_nextId`(지금 2). `IsStyled(t)` 벽 판정만 · `DefaultIdFor(t)` · `ResolveId(id, t)`(모르는·판정 다름 → 기본) · `Find`·`Resolve`·`DefaultFor`·`FindByKey` · `ReconcileIds(guidOf)` = MapDefIds
- 칸 값: 벽 칸 = 벽 Id, 바닥·구렁·빈 칸 = 0. `MapDataSO._wall`(`HasWall`·`WallAt`, 없으면 기본. `Write(wall=null)` = 바닥처럼 크기 같으면 기존 층 남김, 안 맞는 Id는 그릴 때 `ResolveId`) · `MapGrid._wall`(`WriteCell(i, t, floor, wall)`·`GetWall`). `MapGrid.Set`(부숨·설치) = 그 판정 기본 Id로 되돌림
- 기본 둘 = 그림 없음·흰 색·노이즈 0 → 전과 같게 그림(OuterRuins 확인)
- 아트 슬롯 `Wall_Outer`·`Wall_Weak`(임시 = OuterWall_0·WeakWall_0)

## 맵 파일 — .gmap

맵의 주인 = 파일, `MapDataSO` = 실행 그릇. `Map/File/`. 출격도 파일(위 SortieMap).

```
파일 ─MapFile.Read→ MapFileData(안정 Id만) ─MapFileConvert.ToMap(refs)→ MapDataSO(CreateInstance, 부른 쪽 Destroy) → FieldMap.Load 그대로
MapDataSO ─FromMap(refs)→ MapFileData ─MapFile.Write/Save→ 파일
```

| 키 | 값 | 읽기 |
|---|---|---|
| `format` | `"gunner-map"` | 다르면 실패 |
| `version` | int, 지금 2(`MapFile.CurrentVersion`, v1 = 벽 층 없음 → 판정 기본) | <1 실패 · >지금 = 경고, 아는 것만 · 옛 판 `Upgrade(JMap)` |
| `name`·`width`·`height`·`origin{x,y}` | 표시 이름·칸 수·월드 원점 | 크기 1~2048 밖 실패 · 원점 ±100000(`MaxOrigin`)로 자름 · 이름 `SanitizeName`(제어·`<`·`>` 뺌, 48자, 서로게이트 안 쪼갬) + 경고 |
| `squadPatrolShape`·`squadPatrolRadius` | `PatrolShapeType` int·칸 | 모르는 값 Ring + 경고 |
| `layers.encoding` | `"deflate-base64"` | 다르면 실패 |
| `layers.terrain` | `TerrainType` 행 우선 | 길이 ≠ 칸 수 실패 · 모르는 값 → Empty + 경고 · Block(5) → Floor + 경고(내구도 없는 블록 방지) |
| `layers.floor` | 바닥 Id 행 우선, ""= 없음 | 길이 틀림 → 바닥 없이 + 경고 |
| `floors[{id,key}]` | 쓰인 바닥 Id의 `FloorDefSO.Key` | ToMap: 키로 먼저 찾음 → 없으면 Id가 표에 있으면 그대로 → 아니면 0 + 경고 |
| `layers.wall` | 벽 Id 행 우선, ""= 없음(전부 판정 기본이면 안 씀) | 길이 틀림 → 벽 층 없이 + 경고 |
| `walls[{id,key}]` | 쓰인 벽 Id의 `WallDefSO.Key` | `ResolveWalls`: (판정, Id)마다 한 번 — 키 → Id → 아니면 판정 기본 + 경고 · 판정 다른 종류 → 기본 + 경고 · 벽 아닌 칸 0 · 전부 기본이면 null |
| `spawns`·`extractions`·`strongholds`·`interacts` | `[{x,y}]` | 맵 밖 뺌 + 경고 · 목록마다 1024(`MaxSpots`) 넘침 자름 |
| `enemies[{x,y,unit,count,squad,boss}]` | unit = 유닛 아이템 Id(소대면 0), squad = 카탈로그 키 | 모르는 Id/키 뺌 + 경고 · count 1~50(`ClampEnemyCount`, ToMap/FromMap도) · 1024 |
| `ores[{x,y,item}]` | 재료 아이템 Id | 〃 |
| `crates[{x,y,crate}]` | 카탈로그 키 | 〃 |

- JSON = JsonUtility(pretty) — 모르는 필드 건너뜀 → 새 절(트리거 등)은 필드 더하고 판 올림. 필드 이름 = 형식, 바꾸지 말 것
- 층 풀기는 칸 수 + 1바이트에서 멈춤(압축 폭탄·큰 덩어리 방지)
- 신뢰 못 하는 입력(유즈맵) — 위 상한들 + `Load` 파일 32MB(`MaxFileBytes`) 넘으면 실패. 2048² 비용(에디터 Mono): 검사 ≈ 960ms(160×120 = 3ms), 필드 씬 로드 ≈ 600ms(씬 로드가 대부분), 소대 길 36개 ≈ 327ms, `FieldPathMap.Build` 7~9ms(맵 크기 무관 — 창)
- `Save(path, data, out error)` → bool. `.tmp` 쓰고 `File.Replace`(없으면 Move), 예외 = false + `.tmp` 지움. `PeekName(path)` 이름만 — 앞 4KB 정규식(format·name, JsonUtility 필드 순서 의존) + 작은 JSON으로 이스케이프 풂
- `IMapRefResolver` — 기본 `MapRefs.Default`(ItemDatabase `TryGet`·FloorDatabase·WallDatabase(`TryWall`·`TryWallByKey`·`WallKey`, 표 없으면 0·1만)·`MapRefCatalogSO`), 테스트는 가짜
- `MapRefCatalogSO` `Resources/Map/MapRefCatalog` — 아이템 Id 없는 것: 소대(Nurse·Scout·ShieldLine), 상자(FieldCrate). 키 불변, 비면 에셋 이름으로, 겹치면 경고
- `MapLibrary`: `BuiltInDir` = StreamingAssets/Maps(읽기만, File로 읽음 = PC 전용) · `UserDir` = persistentDataPath/Maps · `List(results)` 내장 먼저·이름순 · `UserPath(name)` · `UserSavePath`/`SavePathIn(dir, name)` = 같은 파일 이름에 다른 맵 이름이면 `_2`…`_32`(`MaxSuffix`, 64자 안), 같은 맵이면 그 자리, 다 남의 맵 = null(덮지 않음) · `SafeFileName`(금지·제어·짝 없는 서로게이트 '_', 앞뒤 공백·점 제거, CON 등 앞 '_', 64자 서로게이트 안 쪼갬, 비면 "Map")
- 내장 `StreamingAssets/Maps/OuterRuins.gmap`(9.5KB, v1 그대로 — 벽 전부 기본) — 옛 `Map_OuterRuins.asset`과 Write 결과 같음 확인 후 에셋 지움
- 테스트 `MapFileTests`(왕복·변환 왕복·바닥 없음·판 0/형식 틀림·새 판 모르는 절·지형/바닥 길이·모르는 지형·맵 밖·모르는 Id·바닥 키 다시 찾기·벽 왕복/v1 기본/모르는·판정 다른 벽/벽 길이·파일 이름 + 상한: 적 수·목록·Block·원점·이름·파일 크기·원자 저장·서로게이트·저장 경로 꼬리). 파일은 `Path.GetTempPath()` 임시 폴더

## 맵 편집 — MapDocument

게임 안 맵 에디터의 데이터·도구. `Map/Editing/`(폴더 이름 Editor 피함 = 유니티 특수 폴더). 화면은 아래 "맵 에디터 화면".

```
MapFileData ─FromFileData(refs)→ MapDocument ─도구→ MapEditCommand(diff) → MapEditHistory
MapDocument ─ToFileData(refs)→ MapFileData ─MapFile.Save→ 파일
```

| 층 `MapLayerType` | 저장 | 지우개 값 |
|---|---|---|
| Floor 0 | `byte[]` 칸 수, 바닥 Id(표를 모름 — 팔레트가 고름, 새 바닥 = 에셋만) | 0 |
| Terrain 1 | `byte[]` `TerrainType` + `byte[]` 벽 Id(벽 아니면 0) — Block·모르는 값 칠 불가 | Floor(벽 0) |
| Ore 2 | `Dictionary<int, uint>` 칸 색인 → 재료 Id | 0(지움) |
| Marker 3 | `Dictionary<int, MapMarker>` 칸 하나 표시 하나 — `MapMarkerType` None·Spawn·Extraction·Stronghold·Interact·Enemy(유닛 Id 또는 소대 키, 수 1~50, 보스)·Crate(키) | None |

- 칠 값 `MapPaint`(층 + 값 + `Wall`), `MapPaint.Terrain(t, wall=-1)`(-1 = 판정 기본, 벽 아니면 0), 칠할 때 `SanitizeWall` — 판정 다른 모양 → 판정 기본(`WallRefs` = FromFileData refs·새 맵은 컨트롤러가 MapRefs.Default, null이면 기본 둘만 검사), `CanPaint` — Enemy는 유닛 Id나 소대 키, Crate는 키 필수
- 붓 `MapBrush.Disc(1~7)` 두 배 좌표 원 → 1·4·9·12·21·32·37칸. `Line` 브레젠험
- 획 `BeginStroke(paint, size)` → `StrokeTo(cell)`(앞 칸부터 선으로 메움) → `EndStroke()` = 명령 하나. 표시 놓기(`PlacesMarker`)는 크기 무시·지나간 칸만, 선·사각형·채우기로는 NotSupported
- 새 맵 `new MapDocument(w, h, fill, floor)` = 맵 전체 칠(상한 없음). 칠 불가 지형 = 예외
- 획·`Line`은 선분을 `ClipStroke`(Liang-Barsky, 맵 ± `MapBrush.MaxSize`)로 잘라 기울기 유지 — 먼 좌표 넘침·긴 선 없음. 획 앞 칸은 안 자른 채 보관
- `Line`·`Rect(filled)`·`Fill`·`Resize` = 부를 때 명령 하나. 결과 `MapEditResult` Done·NoChange(기록 안 남김)·NotSupported·TooLarge·LimitReached(일부만, 기록됨)
- 채우기 = 4방향, 그 층 값 기준(바닥 채우기는 벽에 안 막힘, 지형은 `terrain | wall<<8` — 벽 종류 다르면 경계), 바닥·지형만. 먼저 모으고 `AreaLimit`(기본 1024²) 넘으면 아무것도 안 함(TooLarge). 채운 사각형도 같은 상한(테두리는 없음). 영역에 중복 없음 → `Record(unique)`로 `_touched` 건너뜀
- 상한 = 파일과 같음 — 광석·표시 종류마다 `MapFile.MaxSpots`, 적 수 `ClampEnemyCount`
- `MapEditCommand` — 층마다 `CellDiff<T>`(지형·벽 따로 `Wall`)(색인·전·후, 같은 칸 여러 번 = 처음 전 값만, 닫을 때 전=후 뺌). 크기 바꾸기는 `Snapshot` 전후 통째(복사, 문서와 배열 공유 안 함, 속성 포함). 속성 명령 = `HasProps` 전후 `MapDocProperties`
- `MapEditHistory` 200개·`MaxCells` 3200만 칸 넘으면 오래된 것부터 버림(마지막 하나는 남김). 새 명령 = 다시 쌓기 비움
- `Resize(w, h, anchor 0~2×0~2, fill, floorFill)` — 기존 (0,0)이 (ox, oy)로, 가운데는 C# 나눗셈. 원점 -= (ox, oy)(월드 자리 그대로). 크기 밖·칠 불가 fill·원점 ±MaxOrigin 밖 = NotSupported(자르지 않음). 밖으로 나간 광석·표시 빠짐
- 속성 `MapDocProperties`(Name·Origin·SquadPatrolShape·SquadPatrolRadius) 읽기 전용 — 바꾸기는 `SetProperties`(명령 하나, 이름 SanitizeName, 원점 범위 밖·모양 모름·반경<0 = NotSupported, `OnPropertiesChangedEvent`). 크기 되돌리기가 고친 원점을 조용히 되돌리지 않게
- 이벤트 `OnChangedEvent(RectInt)` 바뀐 칸 사각형(크기 바꾸면 전체) · `OnResizedEvent`
- `FromFileData` — 바닥 Id `MapFileConvert.ResolveFloor`(키 먼저, internal), Block → Floor·모르는 지형 → Empty(각각 경고), `CanPaint` 못 넘는 표시·한 칸 겹친 표시(출격·탈출·거점·상호작용·적·상자 순 앞 것)·광석 빼고 경고. 벽 = refs 있으면 `ResolveWalls`, null refs = 층 그대로 + `SanitizeWall`, 층 없음 = 기본. `ToFileData` — 칸 색인 순, 바닥 전부 0이면 바닥 층 없음, 벽 전부 기본이면 벽 층 없음(`AddWallKeys`), 키는 refs. 스포이트 = 지형 + 벽 Id
- 테스트 `MapEditTests`(붓 모양·획 하나 되돌리기·겹친 칸·다시 비움·선/사각형·채우기 경계/상한·스포이트/지우개·Block/잘못된 표시·표시 상한·기록 상한·크기 바꾸기 앵커/되돌리기·파일 왕복·바닥 다시 찾기/겹침·원점 범위/floorFill·속성 되돌리기 순서·사각형 상한/먼 좌표·잘못된 표시/모르는 지형 경고·먼 끝 선 기울기·크기 되돌리기 속성 이벤트·벽 칠/되돌리기·벽 채우기 경계/크기 바꿈·벽 파일 왕복·판정 다른 모양) 25

## 맵 에디터 화면 (M-4)

씬 `MapEditorScene`(빌드 4번째). 타이틀 "맵 에디터" 버튼 → `SceneFlow.OpenMapEditor`, 나가기 → `LeaveMapEditor`(타이틀). 판 상태·조종권 없음.

```
MapEditorController ─문서 칸 복사→ 그림용 MapGrid(원점 0, 칸=월드) ─Bind/RefreshCells(rect)→ MapChunkView
  OnChangedEvent(rect) → CopyCells + RefreshCells (크기 바뀜 → 격자 새로·Bind 다시)
PanelMapEditor ─OnStateChangedEvent→ 버튼 선택·팔레트 목록·상태 줄
MapEditorOverlay(선 메시 둘) · MapEditorCamera(WASD/가운데 끌기/휠, 커서 고정 확대, CenterOn)
OnCellsChangedEvent(rect, 문서 교체·크기 = 전체) → MapEditorMarkers(다음 LateUpdate 통째) · MapEditorMinimap(rect만 칠하고 그 픽셀만 올림)
```

- `MapGrid(w, h, origin)` + `WriteCell(i, terrain, floor)` = 에디터 전용(이벤트 없음). `MapGrid.Current` 안 건드림
- `MapChunkView.RefreshCells(rect)` — rect 칸 R/G 다시 읽기 + rect±1 청크 Dirty. 칸 텍스처는 프레임에 한 번, 바뀐 사각형만 `TextureRegionUpload`(128² 블록마다 따로 스테이징 + `Graphics.CopyTexture`, 블록 > 4·넓이 > 반이면 전체 Apply, 스테이징 = graphicsFormat 같을 때 재사용). 아틀라스는 Bind 다시 해도 재사용. 카메라 = `SetCamera` 주입(없으면 Camera.main)
- 획 중 갱신: `MapDocument.Touch`가 바뀐 칸 사각형 모음 → 컨트롤러 Update 끝 `FlushPending()` = 프레임당 OnChangedEvent 한 번. Commit 때 남은 것 보냄, 다 보냈으면 빈 rect(기록·dirty만). 크기 바꿈 = OnResizedEvent만(RebuildGrid 한 번)
- `InputBlocked`(상자 열림) = 단축키·칠하기·커서 끔, 켜는 순간 끌기 취소. 뗀 프레임 놓치면(alt-tab) 붓은 닫고 선·사각형은 취소
- 글자 전부 `Localization.Get` — 키 `ui.mapEditor.*`(layer/tool/terrain/marker 하위)·`ui.mapValid.*`·`ui.map.*`. MapFile 읽기 경고는 진단용 그대로
- 도구 `MapToolType`(화면 상태, 저장 안 함) Brush·Fill·Line·Rect·FilledRect·Picker·Eraser. 선·사각형 = 누른 칸 → 뗀 칸. 스포이트 → 그 값 고르고 `AfterPick`(`_toolBeforePicker`, 지우개면 붓). I로 끄기 = `_toolBeforePicker` 그대로(빈 광석·표시 칸 무시, 적은 수·보스도 가져옴). `Press(cell, pick:true)` = Alt+클릭 집기, 도구 그대로(스포이트 포함)·칠 안 함(`SetPaint(p, keepTool)`). 결과 NotSupported/TooLarge/LimitReached = 토스트
- 입력 테스트 길 `Press(cell)`/`Release(cell)` public. UI 위(`EventSystem.IsPointerOverGameObject`)면 누르기·휠·가운데 끌기 안 받음, 글 입력 중(`IsTyping`)이면 키 안 받음
- 단축키 Ctrl+Z / Ctrl+Y·Ctrl+Shift+Z / Ctrl+S, Ctrl+G 격자, 도구 `ToolKey` B 붓·G 채우기·L 선·E 지우개·I 스포이트 켜고 끄기(`TogglePicker`)(Alt·획/끌기 중엔 도구 키 무시)(사각형 둘 없음, 버튼 글 `ui.mapEditor.toolWithKey` "붓 (B)"), [ ] · 1~7 붓 크기, 오른쪽 클릭·Esc = 끌기 취소. 카메라 WASD·화살표(Ctrl 누르면 안 움직임)와 안 겹침
- 왼쪽 판(432) = `ToolGroup`(머리 "도구" · Tools 격자 120×48 · BrushRow) + `PaletteGroup`(머리 "팔레트" · Tabs · EnemyRow · List, 남은 높이) — 판마다 header 색 배경, 바깥 판은 어둡게. 머리 글 `_toolsHeader`·`_paletteHeader`
- 팔레트 `MapEditorPalette.Build(layer)` — 바닥 = FloorDatabase(기본+목록, Id 겹치면 앞), 벽 = 칠할 수 있는 TerrainType(벽은 판정 기본, Empty 뺌 — 스포이트로만) + 약한 벽 뒤에 WallDatabase 목록 Id>1(Sub = 판정 이름, 견본 MapColor, `Matches` = 값+Wall), 상태 줄 = 기본 아닌 벽 이름 덧붙임(`WallSuffix`), 광석 = `MaterialDataSO` 전부, 표시 = 출격·탈출·거점·상호작용 + `UnitDataSO`마다 적 + 카탈로그 소대·상자. 적 수(1~50)·보스는 화면 값, 소대 수 = 1. 그림 없으면 아이콘 자리에 색 칸
- 저장 `MapLibrary.UserSavePath(Name)` — null(꼬리 32개 다 남의 맵) = 토스트·저장 안 함. 이름 빈칸 = 토스트. 나가기·새 맵·열기: 저장 안 한 변경 있으면 같은 버튼 두 번(`ConfirmDiscard`, 상태 바뀌면 풀림)
- 열기 = `MapLibrary.List` 상자. 실패/고친 경고 첫 줄 토스트. 새 맵 상자 = 이름·가로·세로(기본 Floor·바닥 0)
- 격자: 칸 선은 카메라 크기 ≤ 40일 때만, 아니면 16칸 선. 테두리는 늘
- 정렬층 `Effect_Front`(선 100·101, 표시 90·글자 92). `Default`는 Background 뒤라 안 보임(INCIDENTS)
- `MapEditorMarkers` — `MapDocument.ForEachMarker/ForEachOre`로 정점 색 메시 하나 + 적 수>1 `×N` 월드 TMP(풀). 슬롯 `MapMarker_*`(9개, ArtSlotCatalog UI) 그림 있으면 SpriteRenderer(풀), 없으면 `ShapeOf` 임시 도형(검은 테두리). 보스 = 보라 고리. 지금 층 아니면 흐림(광석 0.45·표시 0.75)
- `ShapeOf(marker)` 색 = 팔레트 견본 = 미니맵 점 색(한 곳). 광석 색 `OreColor(id)` = Id 황금비 색조(재료에 지도 색 없음, 에디터 표시 전용)
- `MapEditorMinimap`(Content 오른쪽 아래 360) — 텍스처 한 변 ≤ 512(넘으면 `scale` 블록 왼쪽 아래 칸), 바닥 = FloorDef.MapColor, 벽 = 기본 모양은 TileSet mapColor(필드 미니맵과 같게), 새 모양만 WallDef.MapColor(`Resolve`), 그 밖 = TileSet mapColor, Empty 투명, 광석 픽셀. 표시 = `MapDots`. 카메라 틀(가장자리 Image 4). 누르기·끌기 → `CenterOn`
- 검사 버튼 → `Validate()` → `MapValidator.Validate(map, List<MapIssue>)`(`MapIssue{Error, Message, HasCell, Cell}`). 목록 상자(`_issueBox`, 오른쪽 위, 오류 먼저, 줄 Payload = 인덱스) → `FocusIssue` 카메라 CenterOn. 칸 표시 `MapEditorOverlay.AddIssues` 빨강(오류)·노랑(경고) 이중 상자 256개까지. 다음 검사까지 남음, 문서 바뀌면 비움. 저장은 안 막음. 검사·시험 출격은 "검사 중…" 한 프레임 그린 뒤 돈다(2048² ~1초). 그동안 InputBlocked·상태 줄 안 덮음, OnDisable에서 풀림
- 시험 출격 버튼 → `BuildMap`(doc → ToFileData → ToMap) → 오류면 토스트·막음 → `SceneFlow.TestSortie`
- 씬 UI: Canvas 2304×1296(타이틀과 같음), 폰트 MonaS10 SDF(새 TMP 기본은 LiberationSans — 꼭 바꿀 것), ToastView는 MainCanvas 프리팹에서 복사

## TerrainType (byte, Id 재사용 금지)

| 값 | 이름 | 이동 | 탄·조준 | 적 시야 | 부서짐 |
|---|---|---|---|---|---|
| 0 | Empty | 막힘 | 막힘 | 막힘 | - |
| 1 | Floor | ○ | ○ | ○ | - |
| 2 | OuterWall | 막힘(활공도) | 막힘 | 막힘 | ✗ |
| 3 | WeakWall | 막힘 | 막힘 | 막힘 | 드릴만 |
| 4 | Chasm | 걷기 ✗(착지 불가 규칙), 활공 ○ | ○ | ○ | - |
| 5 | Block | 막힘 | 막힘 | **보임** | 적 공격·드릴 |

`IsWall()` = 2·3·5(+0).

## MapGrid — 판정은 전부 여기

- 충돌체 없음. 기체·적·미사일 Rigidbody2D가 Kinematic → `ClampVelocity`/`PushOut`/`OverlapsWall`(플레이어 반지름 0.9, 적 0.6)
- `Raycast(from,to,[throughBlocks],out Hit{Point,Normal,Cell})` — DDA. `IsBlocked`(탄·조준·폭발), `IsSightBlocked`(적 `SeesTarget`, 블록 통과), `IsBodyHidden`(CircleCaster `CanAffect`), `ClipLine`
- `Set(cell,type)` → `Version++`, `OnCellChangedEvent(cell,전,후)` → 청크 다시 그림, 길 지도 다시 깖, 미니맵
- 정수 격자. `WorldToCell`/`CellCenter`/`Origin`

## 주둔지 맵 — `GarrisonMap` (U-7)

`GameFlow/Base/GarrisonMap.cs`, order -200. BaseCamp_0을 직접 읽어 `MapGrid.Current`·`MapChunkView`. 첫 스폰 칸 왼쪽 아래 모서리를 오브젝트 자리(내림 정수)로(`MapDataSO.SetOrigin` — 원점만, `_layoutHash` 0). 판·지역·탈출구·상자·적·MapBlocks 없음. 자세히 [base](base.md#씬-구성-주둔지)

## 그림 — MapChunkView

16×16 청크당 메시 하나, 카메라 둘레만 켬, 처음 켤 때 생성. 칸 변경 시 그 청크(+그림자 걸치는 옆)만. 바닥 종류 색·칸 텍스처는 위 "바닥" 절.

### 벽 높이 (V-2b)
- 단단한 칸(Outer·Weak·Block, `IsSolidType` 2/3/5) 윗면을 뷰 위쪽 × `_WallLift`(머티리얼 0.5칸 = 8px)만큼 올림. 옆면 = 칸 아래 끝 ~ 올린 아래 끝, 색 × lerp(`_WallSideTop` 0.7 → `_WallSideBottom` 0.4). 구렁·바닥 평평. 판정 칸 그대로
- 청크(Background 1): 단단한 칸 = 올린 자리(pq − lift)가 단단하면 그 칸 무늬, 아니면 제자리(가장자리는 덮개가 덮음). 안쪽 벽 윗면은 여기서 끝
- 줄 덮개 `_wallRows[grid.Height]` (`WallRow_<y>`, 지연 생성, 세로 거리 ≤ reach+1만 켬): 층 `StructureSort.LayerName`, 순서 `OrderFor(origin.y + y)` → 건물·광석과 줄 단위 앞뒤. 메시 = 줄의 **가장자리 단단한 칸**(8이웃 중 `!IsWall()` 하나라도, 맵 밖 무시) 연속 구간마다 사각형 하나, 사방 lift만큼 늘림, uv.y = 줄 번호. 셰이더 `_WallOverlay` 1 → `WallOverlayFragment`: 윗면 = q(pq−lift)가 이 줄 단단 칸, 아니면 k=1..round(lift·ppc) 걸음으로 이 줄 칸 첫 히트 = 옆면. 앞 걸음 칸이 다른 벽이면 숨김(벽끼리 정렬 무관)
- 블록 공용 `FillBlock` + `_SolidRects[8]`(Outer·Weak·Block 스프라이트 uv, `Pick` 해시 순)·`_SolidRange[3]`(첫·개수) — 올린 자리 칸 무늬를 셰이더가 직접 고름. 8장 넘으면 경고 후 뺌
- 칸 변경 → 줄 y±1 Dirty, `RefreshCells` → yMin−1..yMax
- 비용(주둔지 512², ortho 28): 덮개 134줄 켜짐·2532정점(청크 70개 71680정점의 3.5%), 줄 하나 다시 만들기 ≈ 0.16ms(맵 폭 512칸 훑기). 드로우 +134
- 한계: 기체(Unit 층)는 늘 앞 → 벽 북쪽 기체 발이 윗면 위에. 돈 카메라에서 줄 정렬은 월드 남북 근사

## 적 — FieldEnemySpawner / FieldPaths

- `EnemySpot{cell,unit,count}` → 기체가 가까워지면 채움, 멀면 끔(상태 유지). 출격마다 다시. `SpawnAll()` = 치트
- 잠재움 `SetHold(center, radius)`/`ReleaseHold()` — 원 안 자리 안 나옴·나온 무리 SetActive(false), 풀면 다음 검사부터 평소. `HeldSiteCount`. 안내 훈련용(`TutorialFieldSession`)
- 길: `FieldPaths` → 대상별 `FieldPathMap`(정수 거리장) 걷기·비행 한 장씩, 대상 칸 이동·`Version` 변경 시만. 맵 없으면 직진. 습격 `RaidFlowField`와 같은 방식
- `FieldPathMap` = 대상 둘레 창(`WindowRadius` 56 = SeedRadius + MaxDistance/Step + 3, 배열 113² 고정, 지역 인덱스 `_ox,_oy,_ww,_wh`) — 큰 맵도 비용 같음. 창 밖 DistanceAt = MaxValue·TryNext false. 버전·창 바뀌면 다시 읽음. `SquadPatrolRoute.Build`는 static 공용 `Scratch(grid, flying)`(SubsystemRegistration 리셋)
- 위협: `Spawn`이 `HiveAlert.ThreatFor(map)`(하이브 경계 반영, 없으면 `map.Threat`). `TotalEnemies`(처치율 분모) = 깬 자리 `Site.spawnedCount`(실제 나온 수, 경계 위협 반영) + 안 깬 자리 `spot.CountAt(HiveAlert.ThreatFor(map))`(Spawn과 같은 위협 — 맵 위협이면 경계 뒤 분모가 작아 처치율 래치가 일찍 닫힘)
- 시야: `EnemyAIController.SeesTarget` → `MapGrid.IsSightBlocked`. 블록 너머는 보고 쏨 → 탄이 블록을 깎음

## 하이브 경계 — HiveAlert

판 시계(R-3). 필드 씬 Managers 아래 하나. `IEnemyDirector`. 저장 없음
- 정적: `Current`·`OnStepRaisedEvent(int)`·`OnNoticeEvent(string)`(통신 줄, `HudComms` 구독)·`OnBossDroppedEvent(Enemy)`(드롭·기지 연결 고리)·`OnTimeUpEvent`. SubsystemRegistration·OnDestroy에서 비움. 구독(map OnLoaded·run OnRunStarted·Enemy.OnAnyDead)은 `Hook(bool)` — OnEnable/OnDisable 짝(Start에서 늦은 map 보강). Awake: `_bossUnits` 비었거나 `_exitKey` 없으면 LogError
- 시계 `ElapsedMs` = `Time.deltaTime` 누적(`_carryMs`). 멈춤 `Suppressed`: 맵/그리드 없음·`RunController.IsWaitingRespawn`·로컬 기체 없음/죽음·`TutorialFieldSession.IsTraining`(안내 ≤15)
- 협동 게스트(`NetWorldTransport.IsJoined`): 제 시계 안 셈 → `TickFromHost` = `HostHiveMs`(ms)가 앞서면 `Advance`, 뒤면 `RewindTo`(Step·`_timeUp`·`_warnedClosed` 재계산, 시간 끝 아니면 `_lastExit` 되돌림). `Mirrors`(=MirrorsWorld)면 물결·보스·추적 안 함(호스트 것이 비춰 옴). 탈출구 닫힘은 시드라 같음, 통신 줄은 각자
- `Advance(ms)` — 첫 물결 `FirstWaveMs` 40s, 단계 오르면 즉시 물결 + 이벤트 + `ApplyExits`, 최고 단계 = `BeginTimeUp`. 그 뒤 간격마다 물결. 검증·치트도 이걸
- 정적 표(테스트 `HiveAlertTests` 9): `StepMs` 165000, `MaxStep` 4, `TimeLimitMs` = StepMs×MaxStep(11:00), `ThreatBump` 0/0/1/1/2, `WaveSize` 4/6/9/14/20, `WaveIntervalMs` 45k/40k/35k/30k/25k, `LiveCapAt` 8/14/20/26/30. `EffectiveThreat(base,step,cap)` = clamp(base+bump, 1, clamp(max(base,cap),1,5)). `ThreatCap(map)` = Region.MaxThreat + `ProjectService.ThreatCapBonus`
- 물결: 로컬 기체 둘레 38~52 고리에서 Floor·`OverlapsWall(1)` 아님·걸어서 닿음(`MapGrid.FloodWalkable`, 기체 칸·`Grid.Version` 바뀔 때만)·`NoLandingZone` 아님·탈출 원(+4) 아님 24번 굴림(`GameRandom.World`). `_spawnSpread` 2. 한 마리마다 `_swarmShare` 0.75 확률로 `_swarmUnits`(버즈·드론 사수·자폭 드론), 아니면 `_units`(IngameScene 8). `SpawnAt(unit,pos,Threat)` + `SetDirector(this)`
- 디렉터: `PickTarget` = 가장 가까운 살아 있는 기체, `MarchDirection` = `ai.PathDirection`
- 물결 적은 `GrantsExclusiveReward`·`DropsPartSalvage` false. `IsReinforcement(e)` → 처치율에서 뺌
- 길 잃음: 1초마다 `DespawnStuck`(60 넘게 60초 → Destroy)
- 탈출구: `ClosedExitsAt(step,n)` = step×n/MaxStep(2개면 0/0/1/1/2 — 마지막은 제한 시간). 순서 `ExitCloseOrder(RunSession.CurrentSeed,n)`(xorshift 섞기, `ExtractionZone.Index` = FieldMap 배치 순번). `ApplyExits` 매 프레임(바뀔 때만 `SetOpen`). 판정 정적 `IsExitOpen(step,index,order,reopened)`(테스트). 여럿 한 번에 닫히면 통신 줄 하나(`ui.hive.exitsClosed` 개수·남은 수). 닫히기 `ExitWarnMs` 30s 전 통신 줄(`_warnedClosed`) — Advance 한 번이 30s 넘게 뛰면 줄 없이 `_warnedClosed`만. 다시 열기: 로컬 기체가 닫힌 탈출구 안(`IsInside`) + 인벤/안전칸에 `_exitKey`(비상 신호기 7015) → 하나 빼고 `_reopened`에 순번(ResetRun 비움). 로컬만(탈출은 각자)
- 최후 통로 `TickLastExit`(0.5s): 시간 끝·`_lastExit`<0·살아 있는 보스 못 봄(`_bossSeen`, RefreshGuide가 BossController 보면 true)·열린 탈출구 0·신호기 어디에도 없음(`WorldItem.Active`·모든 기체 인벤/안전칸) → 로컬 기체에서 가장 가까운 탈출구를 `_reopened`에 + LogWarning + `ui.hive.lastExit`. 로컬 판단(손님은 각자)
- 제한 시간: `_timeUp` → 1초마다 `HuntAll` — 원격 뷰·보스 빼고 디렉터 없는 적 전부 `SetDirector(this)`
- 보스 투하: `BossDropMs` 240s, `BossWarnMs` 20s 전부터 `PlanBossDrops(relax)` — `BossCountFor(w,h)` = min(3, 1+w×h/30000)(외곽 폐허 1). 굴림: Floor·닿음·모든 기체(`NearAnyMecha`)에서 min+·`OverlapsWall(clear)` 아님·착지 불가·탈출 원 아님·서로 spacing+. 단계 표 relax 0..3: 거리 35/22/12/6, 간격 40/25/15/8, 벽 3/2/1.5/1, 굴림 120/200/300/400. 하나도 못 찾으면 `_bossPlanned` 안 세우고 `BossPlanRetryMs` 1s 뒤 relax+1(최대 3에서 반복). 찾으면 `_bossDropAtMs` = max(240s, 지금+20s), 경고 줄. 투하 = `_bossUnits`(직조자·공성자·선회자) 무작위 `SpawnAt` at `Threat`, `CountsForContracts` false. BossController `_closeEntrance`라 투하 자리에 싸움터 생김
- 보스 처치(`Enemy.OnAnyDeadEvent`, BossController 있으면 고정·투하 다): `WorldItemSpawner.Spawn(_exitKey)` + 통신 줄. 비춤은 이벤트 안 내니 호스트만, 바닥 물건이라 게스트에 비춰 감
- 빨간 화살표: 0.5초마다 `RefreshGuide` — 예고 자리(호스트 `_drops`, 게스트 `HostBossSpots` 칸 → `s_guestSpotKeys`) + 살아 있는 BossController 적 전부 `FieldGuide.Set(…, Boss)`, 사라진 주인 Clear
- 리셋 `ResetRun`: Start·`FieldMap.OnLoadedEvent`·`RunController.OnRunStartedEvent`. 증원·투하 보스 Destroy, 투하·제한 시간·다시 연 것·닫는 순서·화살표 비움, 탈출구 전부 열기
- HUD `HudKillStreak`(R-2, `Resources/UI/Base`, 필드만) — 화면 가운데 오른쪽 (120,90) 왼쪽 정렬 30pt 노랑 "N 연속 처치", 2부터, 잡을 때 DOPunchScale, 창 끝나면 0.4초 흐림. `KillFeedback.OnStreakEvent`
- HUD `HudHiveAlert` — 미니맵 아래 (−12,−172) 208×40(글 192×30, 16pt). "경계 2/4 · 5:30 · 탈출 1/2"(시간 = 제한까지), 끝나면 "시간 끝 · 탈출 0/2". 3단계부터 bad색, 단계 오르면 3초 깜빡. 훈련 중 숨김. 닫힌 탈출구: 미니맵 회색·`PartExtractionStatus` "탈출구 닫힘…"·HudObjective 초록 화살표 안 가리킴·ExtractionZone 회색(자식 SpriteRenderer)
- 외곽 폐허 고정 보스 3곳 지움(R-3) — 보스는 투하로만. 이벤트 판 배치는 나중
- 성능(R-3): 4단계 살아 있는 적 ~40(맵 + 물결 30)에서 적 스크립트 Update/FixedUpdate 리플렉션 호출 ~0.8ms/프레임. 물리·그리기는 손 확인

## 탄·폭발

- `Projectile` Update: 이동 선분 `Raycast` → 벽이면 멈춤·`OnWallHitEvent`. 폭발 캐스터 없으면 직격 몫 `MapBlocks.Damage(wall.Cell)`
- `CircleCaster.CanAffect` = 벽 뒤 안 맞음. `AfterCast` → `MapBlocks.DamageCircle`(위력 = `Power.damage` 없으면 주인 `AgentStatus.Damage.TotalValue`)
- 플레이어 조준 보정도 벽에 막힘

## MapBlocks — 부수고 쌓기

- `FieldMap.Lay`에서 생성, `MapBlocks.Current`. 칸별 {int health, ItemStack refund}. 내구도 `FieldMap._blockHealth`(150)
- `CanPlace`(Floor, 살아 있는 TargetBase 원(≥0.6)과 안 겹침, 광석 칸 아님) / `Place(cell, refund)` / `Damage(cell, amount, attacker)` — 플레이어 편 attacker면 무시(건물과 같음), 주인 없음은 깎음 / `DamageCircle` / `Dig(cell)` → refund
- `OnBlockHealthChangedEvent(cell,hp,max)` → `MapBlockView`(`DurabilityBar`, 부서지면 FX_DefaultHit)
- 단단함 상수 `WeakWallHardness` 2.25 · `BlockHardness` 1.2 (드릴 MineRate 1.5 → 1.5초·0.8초)
- 협동(D-7c): `TryGetBlock`·`CollectBlocks`·`ApplyRemote(cell, terrain, hp, refund)`(Block이면 hp 1..BlockHealth, 아니면 기록 지우고 지형). `MapBlockDiff`(static) Stride 6 `Pack`·`CaptureFull`(처음 `Data.Terrain`과 다른 칸 + 블록 칸)·`Apply(full이면 목록 밖 바뀐 칸 처음으로, knownItem)` · `IsValidEntry`(칸·지형 byte·재료 Id·개수 ≤ `MaxRefundCount` 99) · `MapBlocks.Net`(`INetDig` — 합류 게스트 Dig가 호스트 요청으로 바뀜, 재료 Empty) → net.md 필드 블럭. 테스트 `MapTests.BlockDiff_*`

## 도구

- 드릴 `ToolHandAction`: 닿는 `ResourceNode` 먼저 → 없으면 몸→끝→+Reach 선이 처음 막힌 칸이 3·5면 진행(도구가 보유, 칸 바뀌면 0). 블록 refund는 적재함, 넘치면 `WorldItemSpawner`
- 설치기 `PlacerHandAction`(아이템 5001 `Item_Tool_Placer`, 프리팹 `Part_Tool_Placer`, 제작법 24 구리40·강철10 파츠 제작소): `PlayerAimController.PointerPosition` 쪽 `PlaceRange`(5) 안, 벽이면 앞 칸. `PlaceInterval` 0.25. 비용 `BlockCostItem`(구리)×2 적재함, refund ×1. 미리보기 = 로컬 기체만 런타임 사각형. 활공·팔 파손 시 불가
- `ToolDataSO._handPrefab` 타입 = `HandActionBase`(드릴·설치기 공용)

## 미니맵·광석

- `HudFieldMinimap`(필드, `GarrisonUILoader`), `PanelFieldMap`(M), 안개 반경 20칸, `RevealAll()`. 점 = `MapDots`
- 광석: `ResourceFieldGenerator.Field.PlaceFromMap` — OreSpot에만, 양 ×1/3(`_mapAmount` 정수 분자/분모, 반올림 — 주둔지 1배)

## 치트 "맵" (`Core/Cheat/MapCheats.cs`)

맵 전부 밝히기 · 탈출 지점으로 이동(index) · 적 자리 전부 깨우기 · 조준점 칸의 지형 바꾸기(0~5) · 랜덤 시험 맵(seed, 80×60, `SeededRandomSource`, 적·광석 없음) · 맵 파일 목록 · 다음 출격 맵(index, -1 = 비움)
