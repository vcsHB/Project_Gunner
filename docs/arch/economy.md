# 경제 표 (10-1 측정, 10-3 조정, 2026-12-25)

밸런싱 기준 한 장. 수치는 SO에서 뽑음. 10-3에서 바꾼 값은 `전 → 후`, 근거·결과는 5절 끝 "10-3 조정". 기대값 = 확률×평균 개수. "전멸" = 맵의 적 전부 처치. 근거 SO는 각 절 끝.

## 1. 자원 목록

| 갈래 | Id | 이름 | 스택 | 비고 |
|---|---|---|---|---|
| 원광 | 7005 Copper · 7006 Gold · 7007 Lead · 7008 Tin · 7009 Titanium · 7010 Uranium | Cu Au Pb Sn Ti U | 50 | 기지 채굴 + 필드 광석 |
| 가공재 | 7004 Steel · 7000 Circuit · 7002 Polymer · 7001 FuelCell | S C P F | 50 | 가공소 + 고철 분해(S·P) |
| 고철 | 7003 Scrap | | 50 | 분해 → S2 P1 |
| 보스 재료 | 7011 WeaverGyro · 7012 WeaverNeuralCore · 7013 SiegeBallistics | Gyro · Neural · Ball | 50 | 거미(Gyro·Neural) · 공성자(Ball) |
| 특수 부품 | 11000–11002 Core T1–3 · 11003–11005 Prop T1–3 · 11006–11008 Wpn T1–3 | CoreTn PropTn WpnTn | 50 | 필드만(+전초기지) |
| 탄 | 3001 NormalSmall · 3005 Incendiary · 3006 Piercing · 3004 EnergyCell · 3007 TurretGrenade · 3003 Rusty | | 240 | 1발 1개. Rusty는 제작법 없음(테스트) |
| 기타 | 10000 RepairKit | | 10 | |

## 2. 들어옴

### 필드 — 적 드롭 (`UnitDataSO._loot`, 모든 굴림 `GameRandom.World`)

| 적 | 드롭 (확률 × 개수) | 기대값/처치 |
|---|---|---|
| 하이브 보병 (TestEnemy·Def_* 4종·Elite) | CoreT1 1.0×1–2 · PropT1 0.6 · CoreT2 0.2 · PropT2 0.15 · CoreT3 0.05 | CoreT1 1.5 PropT1 0.6 CoreT2 0.2 PropT2 0.15 CoreT3 0.05 |
| Elite 추가 | gSalvT=1 → 무작위 갈래 1개, 등급 = 위협 | 1 |
| 드론 (Bomb·Gun)·Escort | WpnT1 0.3 | 0.3 |
| 포탑 (Cannon·Missile) | WpnT1 0.8×1–2 · WpnT2 0.15 | WpnT1 1.2 WpnT2 0.15 |
| 부표 Buoy | 없음 | — |
| 거미 보스 | Neural 첫 처치 1, 다시 잡으면 0.25 · gSalvT=2(등급=위협) · WpnT1 0.3 · 부위(`BossPart` 6개) 부술 때마다 Gyro 0.35 | Neural 1 / 0.25, Gyro 2.1, 부품 2 |
| 공성자 보스 (11-6) | Ball 첫 처치 1, 다시 0.25 · gSalvT=2 · WpnT1 0.3 · 포신 부위 드롭 없음 | Ball 1 / 0.25, 부품 2 |
| 잔해 `WreckLoot` (모든 적 프리팹) | Scrap 0–2 | Scrap 1 |
| 부위 잔해 `PartWreckLoot` (Enemy_Test 프리팹 = 보병만) | 부서진 파츠마다 0.5, 갈래 = 슬롯(코어/추진/팔→무기), **등급 = 위협** | 0.5 × 부서진 파츠 수 |

- 고정 드롭표의 등급은 위협과 무관. 위협이 올리는 건 `gSalvT`·부위 잔해 등급, 적 수·체력·피해
- 부위 잔해 가정: 처치당 파츠 1개가 부서지고, 슬롯 4개에 고르게(코어 ¼ 추진 ¼ 무기 ½). **실측 필요**

### 필드 — 맵 (OuterRuins.gmap, 지역 1, 유일한 맵)

적 자리 23곳. 위협별 수 = `RegionThreat.EnemyCount`.

| 묶음 | t1 | t2 | t3 |
|---|---|---|---|
| 보병 (Elite 포함) | 11 | 19 | 21 |
| 드론 + Escort | 23 | 40 | 47 |
| 포탑 | 5 | 10 | 10 |
| 부표 | 2 | 3 | 4 |
| 보스 | 1 | 1 | 1 |
| 적 체력 합 (보스 빼고, 위협 배율 포함) | 4,710 | ≈11,100 | ≈14,000 |

- 소대 Squad_Scout(Elite + Escort 2 + DroneGun 3): t1은 앞 3마리(Elite·Escort 2), t2·t3은 6마리 전부로 가정
- 광석 자리 19곳(Cu6 Au2 Pb3 Sn3 Ti3 U2). 양 = 블록 양 × ⅓(`_mapAmount` 1/3 정수 반올림, 주둔지는 1배). 자리당 몇 개 → 출격당 원광 수십. 기지 채굴에 비하면 무시할 양
- 드릴 1.5/s, 사거리 1.2

### 1출격 기대 수입 (전멸, 보스 빼고)

| | t1 | t3 | 보스 추가 |
|---|---|---|---|
| CoreT1 | 16.5 (+부위 1.4) | 31.5 | |
| PropT1 | 6.6 (+부위 1.4) | 12.6 | |
| WpnT1 | 13.0 (+부위 2.8) ≈ 16 | 26 | 0.3 |
| CoreT2 / PropT2 | 2.2 / 1.65 | 4.2 / 3.15 | |
| WpnT2 | 0.75 | 1.5 | |
| CoreT3 | 0.55 | 1.05 | |
| 위협 등급 부품 (부위 잔해 + Elite) | — (T1, 위에 포함) | T3 × ≈11.5 (Wpn 5.3 Core 2.6 Prop 2.6 + Elite 1) | 위협 등급 ×2 |
| Scrap → S P | 41 → S82 P41 | 82 → S164 P82 | 1 |
| Neural / Gyro | | | 1(첫)·0.25 / 2.1 |

- t2(시간의 40%): 부위 잔해 T2 ≈ 9.5(Wpn 4.75) + 포탑 WpnT2 1.5 → **WpnT2 ≈ 6/출격**. t1의 8배
- 현실 출격 = 전멸의 절반쯤 가정 → 위 값 ×0.5
- 적재 30칸(`AgentStatus.inventorySize` 30, 코어 Deltas에 InventorySize 없음) × 50스택. 종류 ~12 → 칸 부족 없음

### 기지

| 출처 | 양 | 비고 |
|---|---|---|
| 자동 채굴기 `AutoMiner` | L1 6s/개 = **600/h**, L2 4s/개 = **900/h** | 붙은 노드 하나. 노드 57,600–86,400 = 사실상 무한 |
| 노드 분포 `ResourceFieldGenerator` | 18±4개, 50×36. 가중 Cu30 Pb22 Sn22 Ti12 Au8 U6 | Au ≈ 1.4개·U ≈ 1개/기지 — 희소는 **자리** 문제 |
| 센터타워 추출 `CenterTower._extract` | Cu 10s(360/h) · Pb 20s(180/h) · Sn 20s(180/h), 창고에 200 차면 멈춤 | |
| 오프라인 | 경과 시간만큼, 창고 크기(60칸×50 = 3,000)에서 잘림 | |
| 전초기지 `OutpostSite` (주둔지) | 부수면 T1 부품 2–3 + T2 확률 25%×(단계−1). 60분 뒤 단계+1(최대 5)로 재건 | **기체가 마지막 한 방일 때만**(10-3). 포탑이 부수면 없음 |
| 습격 적 | 처치 시 위 드롭표 그대로(기지 안) + Scrap | |

### 보상

| 출처 | 보상 | 반복 |
|---|---|---|
| 메인 C01 탐사 15% / C02 거점 2 / C03 통신 3+탈출 | S20 / Ti10 C10 / Ti15 Au5 | 1회 |
| 분기 C04–C07 (평판 +15, 경쟁 −10) | S30 Pb20 / C15 P15 / Ti20 Au5 / Au8 P20 | 1회(묶음) |
| 잡다한 것 C08–C12 (평판 +3) | 탐사25% S15 · 탐사40% C10 · 처치30% Pb20 · 처치50% P15 · 탐사40% Au4(10-4 60→40) | **매시간** 굴림. 탐사는 **그 판에 훑은 ‰**(10-3, 누적 기록 아님, `FieldRunScan`) |
| 튜토리얼 16 / 17 / 18 | Cu60 Pb30 C16 S10 WpnT1×2 / Cu60 Pb40 / Cu40 Pb20 | 1회 |
| 새 게임 | 공유 창고 NormalSmall 120 Cu60 Pb30 · 개인 Scatter 1 · 기체 `Loadout_NewGame`(TestCore·Hunter·Booster1·탄 150, 10-4 60→150) | |
| 보급 기체 `Loadout_Supply` (`SupplyMecha`) | SupplyCore 6009 · SupplyHunter 1005 · SupplyBooster 6008 · NormalSmall 60. 구성 비움 → 분해·가치·수리 0 | 출격 가능한 기체가 없을 때마다, 무료. 보급형 3종은 보급 기체에 묶임(빼기·버리기 불가) → 밖으로 안 나옴. 탄 채워 주기 = 60 − 가진 소구경(창고·적재함·안전 슬롯·바닥) |

## 3. 나감

### 건물 (레벨별)

| 건물 | L1 | L2 | L3 |
|---|---|---|---|
| CenterTower | 배치됨 | Cu200 S40 C20 | S100 C50 P30 CoreT2×2 |
| Assembler | 배치됨 | Cu120 Pb80 Ti40 | |
| Fabricator | Cu60 Pb40 | Cu80 Ti30 CoreT1×2 | |
| Refinery | Cu60 Pb40 | Cu80 Ti40 CoreT1×2 | |
| Workshop | Cu80 Pb40 S20 | S60 C30 WpnT1×3 | |
| ResearchLab | Cu80 Pb40 C10 | S60 C40 CoreT2×2 | |
| RepairBay | Cu80 Pb40 (조립기 L2) | | |
| AutoMiner | Cu30 Pb15 | Cu60 Sn30 | |
| GunTurret | Cu40 S15 | Cu60 S30 | |
| GrenadeTurret | S40 C10 | S60 C20 | |
| Wall / Conveyor | Cu6 → S4 / Cu2 | | |

### 연구 (특수 부품 합계, 유한 노드)

| 부품 | 합 | 노드 |
|---|---|---|
| CoreT1 | 15 | Process L1·L2(2+4), 2·3(2+2), 4(5) |
| CoreT2 | 13 | Process L3 2, 5(3), 6(3+5) |
| WpnT1 | 31 | 7 L1·L2(2+4), 8(2), 9(2), 10(5), 21(3), 27(3), 28(3), 33(3), 35(4, 공성자 해석 ←29, S20 C10, 연구소 2 → 제작 38) |
| WpnT2 | 13 | 7 L3(2), 11(3), 12(3), 29(2), 30(3) |
| PropT1 | 25 | 13(2), 14·15 L1·L2(2+4 ×2), 16(5), 31(3), 34(3) |
| PropT2 | 10 | 14·15 L3(2+2), 17(3), 32(3) |
| PropT3 | 2 | 18 |
| Gyro | 2 | 26 |

- 재료(S C P F)는 노드당 S10–80 C5–40 — 기지 몇 분치
- 무한 노드 23(제작 시간)·24(피해 +2%)·25(체력 +2%): S80 C40 → **S300 C60** + 부품×3(CoreT2/WpnT2/PropT2), 23은 **+CoreT1×12**, 25는 **+PropT1×8**(10-3). 단계마다 ×1.5(올림). 끝없는 부품·원광 소비처

### 작업장 개량 (`UpgradeSO`, 4종 각각)

L1 S10 C4 60s · L2 S20 C10 WpnT1×2 120s · L3 S30 C20 P10 WpnT2×2 240s. FirePower·Cooling은 freeLevel 2.

### 제작 (Fabricator / Refinery)

| 출력 | 입력 | 시간 |
|---|---|---|
| TestCore | S12 C6 F4 P4 + CoreT1 0 → **20** | 30s |
| Booster1 | S8 F4 PropT1 3 → **10** | 30s |
| Swift 블링크 돌진 (11-2) | S8 C6 F4 PropT1 10 — t1 ≈2.5출격 | 35s |
| Beetle 벌크 중장 (11-2) | S16 Ti8 F4 PropT2 5 — 섞어 ≈3.1 · t1만 ≈6출격 | 60s |
| Hunter / Scatter | S10 Ti4 + WpnT1 0 → **12** / S8 Cu8 + WpnT1 0 → **8** | 30s / 22s |
| Burster | S12 C4 WpnT1 3 → **14** | 45s |
| IronSpear | S12 C8 WpnT2 2 → **4** | 60s |
| WeaverClaw | Neural1 Gyro2 S16 C10 F6 | 90s |
| ImpactCorrector 탄착 보정기 (11-6, 조준경, 폭발 반경 +35%·사거리 +20%·쿨 +10%) | Ball1 WpnT2 1 WpnT1 4 S12 C10 — 연구 35 필요. 29(WpnT2 2) 포함 ≈3–4출격 | 90s |
| FireAnt / Firefly (11-1) | S10 P6 WpnT1 18 / S8 C6 WpnT1 20 — t1 ≈2.3 / 2.5출격 | 45s / 50s |
| Osprey / Heron (11-1) | S12 C8 WpnT2 4 / S14 C8 Ti6 WpnT2 5 — 섞어 ≈3출격 | 60s / 75s |
| Drill / Placer | Cu12 Pb8 / Cu40 S10 | 15s / — |
| ScopeReddot / HeavyCoolant | S6 C4 / S8 P4 | 20s / 25s |
| NeedleChoke / ReserveTank (11-3) | S6 C6 WpnT1 8 / S8 F6 PropT1 5 — ≈1 / 1.25출격 | 25s |
| Bulwark / Aegis (11-3) | S12 P4 CoreT1 9 / S6 C8 CoreT1 12 — ≈1 / 1.3출격 | 30s |
| KillVent / DashCharge (11-3, 동작·연구 33/34) | S8 C6 P4 WpnT1 14 WpnT2 2 / S8 C6 F4 PropT1 7 PropT2 2 — 섞어 ≈1.4출격 | 40s |
| Proto Overload / Cryo / Thruster / Fusion | S20 C10 WpnT2 2→**4** / P15 F6 CoreT2 1→**3** / F10 S10 PropT2 2→**4** / S30 C20 CoreT3 WpnT3 (그대로) | 60–120s |
| 탄 NormalSmall ×40 / Piercing ×40 / Incendiary ×40 | Pb4 Cu2 / +S1 / +P1 | 15–20s |
| EnergyCell ×20 | F2 C1 **WpnT1×1** | 30s |
| TurretGrenade ×10 | S1 Pb2 | 15s |
| 가공소: Steel×2 / Circuit / Polymer / FuelCell | Pb2 Ti1 / Cu2 Au1 / Sn2 Pb1 / U1 Cu2 | 10 / 12 / 8 / 15s |

가공소 1채 연속 가동/h: Steel 720(Pb720 Ti360) · Circuit 300(Cu600 Au300) · Polymer 450(Sn900 Pb450) · FuelCell 240(U240 Cu480).

### 분해

- Scrap → S2 P1. 모듈 2종(HeavyCoolant·ScopeReddot)도 분해됨 — 100% → **절반 내림**(10-3, `ItemDisassembly.ReturnCount`): HeavyCoolant S4 P2, ScopeReddot S3 C2. 11-3 여섯도 분해됨 — 구성 = 재료(S C P F)만이라 특수 부품은 안 돌아옴(예: Bulwark S6 P2)
- 나머지 파츠는 분해 불가. 보급형 3종도 불가(구성 비움, `_disassemblable` 0)

### 수리 (`RepairBay`)

파츠마다, 구성 재료마다 `ceil(개수 × 잃은 내구도 / 10000)`. 시간 = 잃은 합 × 30s / 10000(최소 5s) ÷ 레벨. 구성에 특수 부품 없음 → 수리는 가공재만, 전파괴여도 구성 1벌(TestCore 전파괴 = S6 C3 F2 P2).

### 탄 소모 (열 제한 지속 사격, 열 용량 100 공통)

| 무기 | 열/발 | 냉각/s | 지속 발/s | 발/분 | 1분 비용 |
|---|---|---|---|---|---|
| Hunter·Burster | 11 | 30 | 2.7 | 164 | Pb16 Cu8 |
| Scatter | 7 | 35 | 5 | 300 | Pb30 Cu15 |
| IronSpear | 34 | 22 | 0.65 | 39 | F4 C2 **WpnT1×2** |
| WeaverClaw | 45 | 18 | 0.4 | 24 | F2.4 C1.2 WpnT1×1.2 |
| FireAnt (2발씩) | 4 | 30 | 7.5 | 450 | 0 (탄 없음) |
| Firefly | 5 | 30 | 6 | 360 | 0 |
| Heron (2-2) | 46 | 22 | 0.55~0.62 | 35 | 0 |
| Osprey (2-2) | 32 | 24 | 0.88 | 53 | 0 |

지속 dps(2-2, 열·소프트 페널티·락 모의): Hunter 27(사람 클릭 2.7/s)~33(최대) · Heron 피해 100 → 53~62(락 중 차지 겹침 여부), 과열 5발째 7.0s · Osprey 직격 40, 과열 8.9s. Heron/Hunter ≈1.9×. 측면 Shieldbug 380 = 3발(100×1.3), Pillbug 420 = 4발

11-1 4종은 탄을 안 씀 → 소모 0, 과열만 제한([weapon](weapon.md#새-계열-4종-2026-12-25-11-1)). 연구: 27 화염 방사(←20, P20 F8 WpnT1 3) · 28 광선 집속(←10, S30 C20 WpnT1 3) · 29 유도 체계(←11, S40 C25 WpnT2 2, 연구소 2) · 30 레일 가속(←21, S50 C30 P10 WpnT2 3, 연구소 2)

### 기타 나감

| 항목 | 값 |
|---|---|
| 습격 패배 `RaidTableSO.lossPermille` 200 | 창고 스택마다 floor(20%) (`BaseState.LoseStorage`). 20분 간격, 점수 6 이상(타워 레벨×3 + 다른 건물 레벨 합, 벨트·벽 빼고) |
| 출격 지원 | 포격 S12 C3 · 보급 투하 Scrap20 F3 C2. 컨소시엄 평판 할인 최대 20% |
| 전진 게이트 `Project_ForwardGate` | 1: S150 C40 Cu60 (20분) · 2: S250 C80 P60 Ti30 (40분) · 3: S400 Ti120 C80 Au20 (90분) · 4: Ti150 U40 C200 Au50 (3h). 합 S800 C400 P60 Ti300 Au70 U40 Cu60 |
| 조립기 | 무료 기본 코어·구성 재료 코어 제작 **삭제**(10-3) — 기체를 다 잃으면 보급 기체 하나뿐 |
| 파괴 | 들고 나간 기체·적재물 전부(안전 슬롯 빼고). 결과 화면 "잃은 가치" = 구성 펼친 합(`ItemValue`, 모듈 포함, 탄·개량 제외). TestCore+Hunter = 20개(S11 Ti2 C3 F2 P2), 보급 기체 = 0 |

## 4. 1출격 길이

| 항목 | 값 |
|---|---|
| 걷기 | `AgentStatus.moveSpeed` 14 u/s (1칸 = 1u). 질주 +40% = 19.6(연료 15/s), 활공 +50% |
| 맵 | 160×120, 바닥 14,774칸. 출발 (12,12) |
| 탈출 | (146,14)·(146,105). 바닥 BFS: 가까운 곳 164칸 = **12초**, 먼 곳 227칸 = **16초**. 가장 먼 바닥 248칸. 탈출 대기 `ExtractionZone._duration` 8초 |
| 최소 출격 | 출발 → 탈출 ≈ **20~25초** |
| 사격 시간 (t1 전멸) | 체력 4,710. Hunter 혼자 27 dps → 175초, Hunter+Scatter 77 dps → 61초 |
| 사격 시간 (t3 전멸) | ≈14,000 → Hunter+Scatter 180초 (+보스 1,500×1.5) |
| 23곳 순회 | 경로 ≈ 1,000칸 → 걷기 70초 |
| 전멸 출격 추정 | t1 **4~6분**, t3 **8~10분** (줍기·회피·회복 포함 대충 ×2) |

- 새 게임 탄(10-4): 기체 적재 150 + 창고 120. 안내 길(출발 → 가까운 탈출, 아래쪽) 깨는 자리 체력 ≈1,500(경계선 DroneGun 둘 포함 ≈1,860: Armored 40·TestEnemy×2 80·포탑 둘 1,200·DroneBomb×3 둘 180·DroneGun×3 둘 360) → 150발 ×10 = 1,500 ≈ 100%(빗나감 없이). 전 60발 = 40%. 훈련(9~15)은 쓴 탄을 채워 줌 → 순 0. 보급 기체는 60 그대로
- t1 전멸에 필요한 탄 ≈ 470발 → 전멸은 창고 탄까지

### 적 출현 — 시간에 따라

- `FieldEnemySpawner`: 맵에 찍은 자리(`MapDataSO.Enemies`)만. **가장 가까운 기체**가 32u 안 **또는** 로컬 화면 상자(`CameraViewBounds` = 돌아간 화면 AABB) + 4u 안이면 깨어남, 기체 44u 밖 **그리고** 화면 상자 + 10u 밖이어야 꺼 둠(U-1 — 줌·앞보기·회전 때 화면 안에서 꺼지던 것). 0.25초마다 검사. 처치한 적은 그 판에 다시 안 나옴. 지형 청크(`MapChunkView`)는 화면 대각선 원 + `_margin`이라 회전에 이미 안전. 화면 상자는 호스트 `Camera.main`만 — 손님 화면은 기체 거리 원만(손님은 깨우지 않음)
- 위협은 출격 때 고정(`RegionThreat`, 실제 시각 60분 주기 굴림 45/40/15) — 그 위에 **하이브 경계**(`HiveAlert`, 10-4)가 판 시간으로 더한다
- 예외: 보스가 DroneGun을 부름. 튜토리얼 잠재움 원(`_hold`)

### 하이브 경계 (10-4)

판 시계 = 필드 시간(`Time.deltaTime` 누적. 멈춤: 기체 없음·죽음·`IsWaitingRespawn`·안내 훈련 9~15). 2:45마다 단계.

| 단계 | 도달 | 위협 + | 증원 한 번 | 간격 | 살아 있는 상한 |
|---|---|---|---|---|---|
| 0 | 0:00 | 0 | - | - | 0 |
| 1 | 2:45 | 0 | 2 | 60s | 4 |
| 2 | 5:30 | 1 | 3 | 45s | 6 |
| 3 | 8:15 | 1 | 4 | 35s | 9 |
| 4 | 11:00 | 2 | 5 | 25s | 12 |

- 위협 + = 새로 깨는 맵 자리·증원의 `Enemy.Threat`(체급·수, 맵 자리 적은 부위 잔해/엘리트 부품 등급도). 상한 = 지역 MaxThreat + 전진 게이트, 맵 위협 아래로는 안 내림. t1 판도 5:30부터 t2, 11:00부터 t3 → 문제 4(위협 운)가 "오래 버틸까"로 바뀜
- 증원 = 기체에서 38~52 바닥(깨우는 거리 32보다 멀리)에서 무리로, `IEnemyDirector`로 가장 가까운 기체 추격. TestEnemy×2·DroneGun·DroneBomb·Escort 중 `GameRandom.World`
- 증원 전리품 = 유닛 기본 드롭표만. 부위 잔해(`DropsPartSalvage` false)·엘리트 부품(`GrantsExclusiveReward` false) 없음 — 버티기 = 특수 부품 무한 농사 막기(10-4 리뷰)
- 쌓이는 양(상한 기준): 5:30까지 4기(t+0) → 8:15 6기(t+1) → 11:00 9기 → 그 뒤 25초마다 5기, 12기 상한 + t+2
- 처치율 의뢰에 안 셈. 제한 시간·강제 종료 없음 — 탈출은 늘 열림
- 출격 길이 목표: 훑고 나가기 3~5분(경계 0~1), t1 전멸 4~6분(경계 1~2), 욕심 8~11분(경계 3~4), 12분 넘으면 상한 꽉

## 5. 파생 수치

### 무장 다시 갖추기 (전멸의 절반 기준 출격 수)

| 등급 | 구성 | 막는 것 | 출격 |
|---|---|---|---|
| 시작 | TestCore + Hunter + Booster1 + 탄 60 | PropT1×3 | **≈1** (t1 절반 PropT1 3.3). 재료는 고철 S82로 충분 |
| 보급 상당(무기 하나) | Hunter | 없음(S10 Ti4) | **0** — 기지만으로 |
| 중간 | + Burster(WpnT1×3) + 개량 L2 2종(WpnT1×4) + 모듈 2 | WpnT1 7 | **≈1** (t1 절반 WpnT1 8) |
| 최고 | IronSpear(WpnT2×2) + WeaverClaw(Neural+Gyro2) + 개량 L3(WpnT2×2씩) + Proto Thruster(PropT2×2) | Neural | t1에선 WpnT2 0.4/출격 → IronSpear만 5출격. t2에선 1출격 미만. WeaverClaw는 재처치 25% → **보스 4번** |

→ 목표(일반 무기 2~3출격, 좋은 한 벌 5~6출격) 대비: 일반 무기는 **너무 싸고**(0~1), 좋은 한 벌은 Neural 하나가 4출격을 혼자 만듦. t2가 시간의 40%라 WpnT2 병목은 시각 운에 달림.

### 건물·연구

| 목표 | 막는 것 | 출격 |
|---|---|---|
| 제작소·가공소 L2 | CoreT1 4 | 1 미만 |
| 작업장 L2 | WpnT1 3 | 1 미만 |
| 센터타워 L3 + 연구소 L2 + 노드 5·6 | CoreT2 12 | t1 절반 1.1/출격 → **≈10출격**, t2 부위 잔해 포함 ≈4 |
| 유한 연구 전부 | CoreT2 13 · PropT2 10 · WpnT2 8 · PropT3 2 | t1만: ≈12출격. t2·t3 섞으면 ≈5 |
| 전진 게이트 | Ti300 Au70 + 시간 5.8h | 출격 무관 — Au 노드에 채굴기 하나면 7분 |

### 기지 생산 vs 소비 (1시간)

| | 들어옴 | 소비 |
|---|---|---|
| 채굴기 3대 + 타워 | 원광 ≈2,500/h | 가공소 1채가 Steel 720/h에 Pb720 Ti360 |
| 가공재 | 가공소 1채당 수백/h | 건물 전부 합 S≈600 C≈300, 연구 유한 합 S≈900 C≈500 → **몇 시간이면 끝** |
| 탄 | NormalSmall 160발/분(제작소 1채) | 사격 164발/분 = 제작소 1채가 사격 1명을 감당 |

### 10-3 조정 (전 → 후)

잣대 = **다시 갖추는 출격 수**(잃은 가치 숫자 말고). 수입 = 전멸의 절반: t1 CoreT1 9 · PropT1 4 · WpnT1 8 · WpnT2 0.4 / 섞임(45·40·15) CoreT1 12 · PropT1 5 · WpnT1 10.4 · WpnT2 1.5 · CoreT2 2.1 · PropT2 1.6. 갈래가 다르면 한 출격에 같이 모이므로 한 벌 = 가장 느린 갈래.

| 무엇 | 막는 것 | 전 | 후 | 목표 |
|---|---|---|---|---|
| TestCore | CoreT1 0 → 20 | 0 (조립기 무료) | **2.2** (t1) | |
| Booster1 | PropT1 3 → 10 | 0.75 | **2.5** | |
| Hunter / Scatter | WpnT1 0 → 12 / 0 → 8 | 0 / 0 | **1.5 / 1.0** (둘 다 = 20 → 2.5) | |
| Burster | WpnT1 3 → 14 | 0.4 | **1.75** | |
| **보통 한 벌** TestCore + Hunter + Scatter + Booster1 | 갈래별 최대 | ≈1 (무료 코어면 0.75) | **≈2.5** (t1) | 2~3 ✓ |
| **좋은 한 벌** + IronSpear + Burster + Proto Overload·Thruster·Cryo | WpnT2 4+4 = 8 · PropT2 4 · CoreT2 3 | WpnT2 4 → 2.7 (섞임) | **WpnT2 8 → 5.3** (섞임), PropT2 2.4 · CoreT2 1.5 | 5~6 ✓ |
| 좋은 한 벌 t1만 | WpnT2 8 | 10 | 20 | 하이브 경계로 t1 판도 5:30부터 t2 |
| 개량 L3 둘 더하면 | +WpnT2 4 | | 섞임 8 | 개량은 선택 — 그대로 둠 |
| WeaverClaw | Neural(재처치 25%) | 보스 4번 | 그대로 | 6번 문제, 손대지 않음 |

무한 연구 1단계 = S300 C60 = 원광 ≈630(Pb300 Ti150 Cu120 Au60) + 부품. ×1.5씩이라 5단계 합 ≈13.2배 → 노드 하나 ≈8,300 원광, 셋 ≈25,000 = 채굴기 3대 + 타워(≈2,500/h) ≈10시간. 23의 CoreT1 5단계 합 ≈160(t1 ≈18출격), 25의 PropT1 ≈105(≈26출격). 전: S80 C40 = 원광 ≈200, 5단계 셋 ≈8,000(≈3시간).

농사 막기: 잡일 탐사 = 판마다 새로(25/40/40% = 반경 20 원으로 160×120 맵을 그만큼 훑기) · 전초기지 = 기체가 부숴야 · 모듈 분해 = 절반 · 조립기 무료 코어/구성 제작 삭제.

## 6. 문제

| # | 문제 | 근거 |
|---|---|---|
| | 10-3 처리: 1 무한 연구 S·C 4배(원광 흡수) · 2 레시피 올림 · 3 무한 연구에 CoreT1·PropT1 · 5 전부 · 10 Rusty는 테스트 전용이라 둠. 4·6·9는 그대로. 10-4 처리: 4 위협이 판 시간으로도 오름(남은 운은 시작 등급) · 7 하이브 경계 · 8 새 게임 탄 150 | |
| 1 | **기지 원광이 넘침** — 채굴기 1대 600/h, 유한 소비처(건물·연구·게이트) 합이 몇천 → 몇 시간 뒤 원광은 탄·무한 연구 말고 갈 곳 없음. 가공 속도가 유일한 제한 | 2·3절 |
| 2 | **일반 무장이 너무 쌈** — Hunter는 기지만으로(S10 Ti4), Burster·Booster도 t1 한 번이면. 잃어도 안 아픔 (10-3 목표 2~3출격과 어긋남) | 5절 |
| 3 | **CoreT1·PropT1 쌓임** — 보병 CoreT1 100%(1.5개). 유한 소비 CoreT1 ≈19 뒤엔 소비처 없음. PropT1도 연구 19 + Booster 3 뒤로 Booster뿐 | 2·3절 |
| 4 | **위협 등급 = 시각 운** — 45/40/15 굴림이라 t2·t3 부품(WpnT2·T3)이 진행이 아니라 출격 시각에 달림. t1→t2에서 WpnT2 8배 | 2절 |
| 5 | **공짜 농사** — 잡다한 탐사 의뢰(C08·C09·C12)는 지역 탐사 기록이 남아 매시간 그냥 완료 가능(S15·C10·Au4). 전초기지는 60분마다 재건 → 출격 없이 T1 부품 2–3(+T2). 모듈은 분해 100% 환불(손해 없는 저장 형태) | 2·3절 |
| 6 | **Neural이 최고 무장의 유일한 병목** — 재처치 25%, 보스 1마리. 다른 최고 부품은 t2 한 번이면 | 5절 |
| 9 | EnergyCell이 WpnT1을 분당 2개 먹음 — IronSpear 쓰기가 무기 부품 소비처(좋은 쪽) 지만 숨겨진 비용 | 3절 |
| 10 | 소비처 없음: Rusty 탄(제작법·용도 없음, 테스트). 그 밖에 소비처 없는 자원은 없음 — Sn(Polymer·채굴기 L2), Au(Circuit·게이트), U(FuelCell) 모두 있음 | 3절 |

근거 SO: `Assets/08.SO/Items/**`(Id·구성·드롭표), 제작법·건물·테크·개량·프로젝트·지원·의뢰·습격 SO, `StreamingAssets/Maps/OuterRuins.gmap`, 프리팹 `PlayerMecha`(`AgentStatus`)·`AutoMiner`·`Building_CenterTower`·`Enemy_Boss_Spider`.
