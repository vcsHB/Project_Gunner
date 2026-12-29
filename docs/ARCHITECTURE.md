# 아키텍처

시스템별 구조와 **왜 그렇게 했는지**. 구현 현황은 [STATUS.md](STATUS.md)를 보세요.

> **이 문서들은 지금 코드를 설명합니다.** 2026-10-25에 메카로 기획이 바뀌었고([PIVOT.md](PIVOT.md)) 일부 절은 전환 대상입니다. 해당 절 머리에 ⚠ 로 표시해 두었습니다.

**본문은 시스템별 파일로 나뉘어 있습니다. 건드리는 시스템의 파일만 읽으세요.** 새 절을 쓸 때도 맞는 파일에 넣고, 아래 표의 "절" 칸을 갱신합니다. 어느 파일에도 맞지 않으면 새 파일을 만들고 표에 한 줄 추가합니다.

| 파일 | 절 | 이럴 때 읽기 |
|---|---|---|
| [arch/combat-core.md](arch/combat-core.md) | Agent 컴포지션 · 타게팅과 전투 판정 · 스탯 · 데미지 · 상태이상 · 오브젝트 풀 · 편 가르기 | 컴포넌트 추가, 피격·데미지, 레이어, 풀링 |
| [arch/items.md](arch/items.md) | 아이템 데이터(Id 대역, 이름 세 겹, 로컬라이제이션, 툴팁 수치, 재료 구성과 분해, 아이콘, 개체 상태) · 특수 부품(`SalvageDataSO`) · 내구도와 아이템 사용 | 아이템 SO, Id, 표시명, 인벤토리, 툴팁, 재료 |
| [arch/mecha.md](arch/mecha.md) | 기체 파츠(장착→스탯, 진입 시 채우기, 프로토타입 칸·`MechaBonusController`) · 기체 자원(전력·연료) · 실드(원 판정) · 부위파괴 · 필드 수리 | 파츠 장착, 로드아웃, 생존 수치, 피해 경로, 히트박스 |
| [arch/weapon.md](arch/weapon.md) | 무기 모딩(개량 vs 모듈, 개량 에셋·Id) · 탄약(StatDelta, 잔탄) · 과열 | 무기 수치, 모듈, 탄, 열 |
| [arch/projectile.md](arch/projectile.md) | 발사와 투사체(+X 규칙, 리소스 방향, CastPower, 발사 모드, 프리팹 구조) | 발사·투사체, 스프라이트 방향 |
| [arch/enemy.md](arch/enemy.md) | 적(머리/다리, 상태 클래스, 선딜, 적도 메카다, 단일 기체, 떠 있는 적, 편대, 소대, 보스, 미사일, AI 방아쇠, 구경 표) | 적 AI, 적 로드아웃, 드론 편대, 보스 |
| [arch/input.md](arch/input.md) | 조준(회전 무게·보정, 팔 `MechaArmAim`) · 카메라 · 팔에 달린 것이 입력을 해석한다 · 입력 차단 · 입력 · 조종권/기체 분리(`PlayerPilot`) · 이동(착륙/활공) | 입력, 조준점, 카메라 흔들림 |
| [arch/feedback.md](arch/feedback.md) | 진입점(`EffectPlayer`·`SoundManager`) · 핸들 · `ParticleEffect` · `SoundPlayer` 풀과 거르기 · 귀(`AudioListenerFollow`) · 피드백 컴포넌트 위치 | 이펙트·소리 재생, 새 이펙트 등록 |
| [arch/run.md](arch/run.md) | 죽음 = 비상탈출(조종 상실 → 추락 → 부서짐) · 잔해 적재함(탐색·상호작용) · 새 판(`RunController`) · 판 밖 상태(`PlayerProfile`·`MechaRecord`) · 씬 건너기(`SceneFlow`) · 탈출·결과(`ExtractionZone`·`RunResult`) · 주둔지(조립기·격납·창고) · 안전 슬롯 · 착지 불가 지역 | 사망·리스폰, 사망 연출, 잔해 루팅, 판 사이에 남는 것, 활공 착륙 규칙 |
| [arch/sandbox.md](arch/sandbox.md) | 도구(`ToolDataSO`·`ToolHandAction` — 무기와 판정 분리) · 자원 블록(`ResourceNode`, 잔해) · 자원 6종 · 흩어 놓기(`ResourceFieldGenerator`, 시드·주둔지 저장) | 드릴, 채굴, 자원 배치 |
| [arch/map.md](arch/map.md) | 필드 맵(`.gmap` → `SortieMap` → `MapDataSO` → `FieldMap`) · 맵 파일(`.gmap`, `MapFile`·`MapFileConvert`·`MapLibrary`·`MapRefCatalogSO`) · 검사·시험 출격(`MapValidator`·`MapIssue`) · 맵 편집 핵심(`MapDocument` 층 넷·도구·되돌리기·크기 바꾸기) · 맵 에디터 화면(`MapEditorScene`, `MapEditorController`·`PanelMapEditor`) · 지형 enum 표 · 바닥 종류(`FloorDefSO`·`FloorDatabaseSO`, 칸 텍스처) · `MapGrid` 판정(충돌체 없음) · 청크 그림 · 적 자리·길 지도·시야 · 하이브 경계(`HiveAlert`, 판 시간 → 증원·위협) · 탄·폭발과 벽 · 설치 블록(`MapBlocks`) · 드릴 파괴·설치기 · 필드 미니맵·광석 · 맵 치트 | 맵·지형, 벽 판정, 새 맵 그리기, 블록 |
| [arch/region.md](arch/region.md) | 지역 데이터(`RegionDataSO`·`RegionDatabaseSO`) · 위협 주기(`RegionThreat` — 시각으로 굴림, 출격 때 고정, 적 수·체력·피해·개량·부품 등급) · 탐사 기록(`BaseState.Regions`, 미니맵 비트셋) · 행성 지도(`PlanetView` 아이코스피어 → RT, `PanelPlanetMap`) | 지역 추가, 위협 효과, 탐사도, 행성 UI |
| [arch/contract.md](arch/contract.md) | 의뢰 SO·DB · 상태(`BaseState.Contracts` — 칸 3, 메인 자동, 분기 묶음, 잡다한 것 주기 굴림, 평판 ±100) · `ContractService`(보상 `StorageRoute`, 판 로그) · 필드 `ContractTracker`(탐사·처치율·거점·통신 지점 `ContractUplink`) · 행성 지도 의뢰 탭·결과 화면 | 의뢰 추가, 목표 종류, 평판, 의뢰 UI |
| [arch/support.md](arch/support.md) | 출격 지원(`SupportDataSO` — 보급 투하·지원 포격) · `SupportService`(담기·출격 때 값·환불·컨소 할인) · 필드 `SupportCaller`·`SupplyCrate`·`SupportStrike` · 기지 통신 창 `HudComms`(C) | 지원 추가, 필드에서 부르는 것 |
| [arch/project.md](arch/project.md) | 대형 프로젝트(`ProjectDataSO`·`BaseState.Projects` — 단계, 게으른 완료) · `ProjectService`(위협 상한·지역 잠금) · 위협 4·5 · 게이트 탭 | 프로젝트 추가, 지역 열기, 위협 상한 |
| [arch/base.md](arch/base.md) | 절대 시각(`WorldClock` — 꺼도 흐름, 끝 시각을 데이터에) · 기지 상태(`BaseState` — 공유, 건설 타이머) · 격자(`BuildGrid` — 칸당 int) · 건물(`BuildingDataSO`·`Building`·`BaseBuilder`)·건물 표 · 지휘 모드(주둔지 기본 시점, 기체·센터타워 창, 가장자리 스크롤) · 건설 모드 조작 · 건물 창 · 내구도 | 실제 시간 타이머, 건물 배치, 건설 UI, 기지 저장 |
| [arch/defense.md](arch/defense.md) | 건물 피격·부서짐(`BuildingBody`) · 드론 고치기 · 포탑(`DefenseTurret`) · 길 지도(`RaidFlowField`) · 습격(`RaidDirector`·`RaidTableSO`) · 적 지시(`IEnemyDirector`) · 기체 대파 · 전초기지(`OutpostSite`) | 습격·포탑·건물 내구도, 부서지면 꺼져야 하는 새 시설 |
| [arch/production.md](arch/production.md) | 파츠 제작소·가공소(반복, 자원 분리·제작법 표) · 작업장(`Workshop`·`WorkshopState`) · 비용 지갑(`CostWallet`) · 수리 시설(`RepairBay`) · 출고함(`OutputBin`) · 센터타워(`CenterTower`) · 자동 채굴기(`AutoMiner`·`MinerState`) · 벨트(`Conveyor`·`ConveyorNetwork`·`BeltLine`) | 새 생산·물류 시설, 자원 흐름 |
| [arch/net.md](arch/net.md) | 멀티 패키지 · 세션(`NetSession` — 호스트/참가 코드/끊기, Relay, UGS 로그인, NM 지연 생성) · 전송(`NetChannel`) · 개인 프로필(`ProfileService`·`NetProfileTransport` — 호스트 사본이 정본, 판 번호 편집) · 주둔지 비춤(`NetBaseTransport`·`BaseAuthority` — 호스트 기지 통째, 게스트는 계산 안 함) · 기지 명령(`BaseCommands` — 짓기·연구·제작… 게스트는 호스트로) · 기체(`NetMechaTransport`·`NetMechaView` — 주인 시뮬, 남의 기체 비춤, 피해 넘김) · 적·월드(`NetWorldTransport`·`NetEnemyView` — 호스트 AI, 적 비춤·맞음 연출, 전리품 거울·줍기 명령, 시드) · 디버그 판(`HudNetDebug`, F8) | 협동·넷코드, NetworkManager, 참가 코드, 게스트 프로필, 기지 조작을 새로 만들 때(명령으로) |
| [arch/save.md](arch/save.md) | 정식 저장(`SaveSystem`·`SaveDriver`) — 슬롯 1·타이틀 이어 하기·타이틀로·시각 안 밂·출격 중 종료 = 손실·버전·새 게임 · 개인 프로필 나누기·게스트 저장 막기·되읽기 | 저장할 것 추가(스냅샷 담기·풀기 + `Version` 올리기), 저장 시점 |
| [arch/economy.md](arch/economy.md) | 경제 표 — 자원 목록 · 들어옴(드롭·채굴·보상) · 나감(건설·연구·제작·수리·탄·습격) · 1출격 수입·길이 · 파생 수치 · 문제 | 밸런싱, 드롭·비용 조정, 출격 길이 |
| [arch/research.md](arch/research.md) | 테크트리(`TechNodeSO`·효과·배리어·무한 노드) · 연구 상태(`ResearchState`, 기지 공용) · 잠금·수치(`TechEffects`) · 연구소(`ResearchLab`)·연구 창 · 편집기(`TechTreeWindow`) | 연구 노드 추가, 제작법·건물 잠금, 상시 강화 |
| [arch/rendering.md](arch/rendering.md) | 두께 셰이더(`Gunner/CommonUnit` — 정점 늘리기 + 거슬러 읽기, 머티리얼별 두께, Full Rect·`SpriteExtrusion` 조건) · 바닥 격자(`Gunner/GridBackground`) · 아트 슬롯(`ArtSlotTableSO`·`ArtSlotCatalogSO`·`ArtSlotWindow`·`ArtSlotImporter`·`ArtSlotSprite`) | 스프라이트 입체감, 유닛 셰이더, 새 스프라이트 임포트, 그린 그림 넣기 |
| [arch/tutorial.md](arch/tutorial.md) | 안내(`TutorialDirector` — 숨긴 DDOL·상태 판정) · 단계·목록 SO · 조건(`[SerializeReference]` `TutorialCondition`) · 진행(`PlayerProfile.Tutorial`, 저장) · 통신 상자(`HudTutorialComms`) · 강조(`TutorialMarker`·`HighlightType.Tutorial`) | 안내 단계·조건 추가, 강조 자리 추가 |
| [arch/ui.md](arch/ui.md) | 타이틀(`PanelTitle`)·프롤로그(`PanelPrologue`) · 목표 줄·안내 화살표(`HudObjective`·`FieldGuide`) · 강조(`Highlight` — 찍기·관측, `HighlighterBase`·`YellowDot`) · 결과 화면(`PanelRunResult`, 읽기 전용 칸·붉은 덮개) · 애니메이션(`UIAnimationPlayer` — 레거시 Animation, 멈춤에도 돎) · 주둔지 창 지연 생성·놓기(`GarrisonUILoader`) · UI 틀(`UIWindowFrame`·창 자리·`UIPaletteSO`·`UIButtonStyle`·`UIListRow`) · 센터타워 창(`PopupCenterTower`) · 비용 칸(`CostStrip`) · 토스트(`Toast`/`ToastView`) · 아이템 도감(`PopupItemCodex`, `ItemIconLink`) · 지도 핑(`MapPings`·`HudMapPings`·`PopupMapPing`) · UI 확인 씬(`UICheckController`, Dev) | 새것 점·배지, 결과 화면, UI 애니메이션, 새 창 만들기, 지도 핑, UI 확인 씬 |

## 파일 사이의 연결

한 파일만 읽고 고치면 놓치기 쉬운 곳입니다.

- **스탯 흐름** — 파츠 장착([mecha](arch/mecha.md))과 무기 개량([weapon](arch/weapon.md))은 모두 [combat-core의 스탯](arch/combat-core.md#스탯) modifier로 들어갑니다.
- **무기 = 아이템** — 모듈·개량의 주인은 `WeaponItemInstance`([weapon](arch/weapon.md#모듈개량의-주인은-weaponiteminstance))이고, 이는 [items의 개체 상태](arch/items.md#개체-상태)(`ItemInstance`, `instanceId`) 구조 위에 있습니다. 잔탄은 적재함(인벤토리)에 있습니다.
- **발사 경로** — 입력([input](arch/input.md)) → 팔 → 무기 과열·탄([weapon](arch/weapon.md)) → 투사체([projectile](arch/projectile.md)) → 판정·데미지([combat-core](arch/combat-core.md)).
- **적은 플레이어와 같은 길** — 조립은 [mecha](arch/mecha.md), 방아쇠만 AI가 당깁니다([enemy](arch/enemy.md#방아쇠는-ai가-민다)).
- **죽음 두 단계** — `Health.OnDeadEvent`(조종 상실)와 `OnWreckedEvent`(부서짐) 사이에 활공 추락(`IDeathCrash`, [run](arch/run.md#죽음--비상탈출))이 낍니다. 사망 연출·잔해·새 판 타이머는 뒤쪽을 듣습니다. 잔해 적재함(`WreckLoot`)도 부서짐에서 생깁니다.
- **편 가르기** — 캐스터가 때릴 편(`_hitFactions`)을 고르는 규칙은 [combat-core](arch/combat-core.md#편-가르기-faction)에 있습니다. 투사체나 적의 판정을 고칠 때 같이 보세요.
