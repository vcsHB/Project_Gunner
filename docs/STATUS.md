# 개발 현황

최종 갱신: 2026-12-22 (방어·습격·전초기지). 다음 할 일은 [PLAN.md](PLAN.md), 미뤄둔 것은 [BACKLOG.md](BACKLOG.md).

**찾는 법** — 건드릴 시스템의 `## ` 절만 읽는다. 기지(주둔지)는 `## 기지`.

범례 — ✅ 동작함 / 🟡 뼈대만 / ⬜ 미착수 / 🔄 전환 예정 / ❌ 폐기 예정

🔄·❌는 메카 전환 때 붙은 표시([PIVOT.md](PIVOT.md)).

## 코어

| 시스템 | 상태 | 비고 |
|---|---|---|
| Singleton | ✅ | `Singleton<T>` 제네릭 |
| ObjectPool | ✅ | 카탈로그(`PoolListSO`) + 씬별 프리셋(`PoolPresetSO`) |
| Pool Manager 창 | ✅ | `Tools > Pool Manager`. 탭 분류, `PoolType` 코드 생성 |
| LayerAttribute | ✅ | `int`를 레이어 드롭다운으로 |
| 시드 난수 | ✅ | `IRandomSource` / `GameRandom.Combat`·`World`. 판 리셋·시드 주입 = `RunSession.ResetWorld`(`SeedOverride`, [arch/run](arch/run.md#판-리셋--runsession-gameflow-정적)) |
| 게임 시간 | ✅ | `GameTime` — `timeScale`·`AudioListener.pause`를 바꾸는 유일한 곳. 멈춤은 요청자 집합(하나라도 남으면 멈춤). 멀티는 `SetPauseAllowed(false)` → 메뉴만 뜨고 시간은 흐름 |
| 하이어라키 유틸 | ✅ | 휠클릭 활성 토글, 계층선, 호버 시 컴포넌트 아이콘 + RaycastTarget |
| 에셋 하이라이트 | ✅ | 프로젝트 창에서 `Ctrl+/`로 색칠. 팔레트는 `Tools > Asset Highlight Settings` |

**풀 사용처** — 투사체가 첫 사용처입니다. 프리팹을 만들어 `Tools > Pool Manager`에 등록해야 실제로 발사됩니다.

## 전투

| 시스템 | 상태 | 비고 |
|---|---|---|
| Agent 컴포지션 | ✅ | `IAgentComponent` + `GetCompo<T>` |
| Status / AgentStatus | ✅ | Additive + Percent modifier |
| 데미지 계산 | ✅ | 방어력 깡 차감 → 저항 % 감소 |
| Health | ✅ | 피격/사망 이벤트, 무적, 풀링용 리셋 |
| 상태이상 | ✅ | Burn / Poison / Weakness / Stun |
| 타게팅 (`TargetBase`, `HitBox`) | ✅ | 레이어 동기화, 소실 알림, 조준점 |
| Caster / CastEffector | ✅ | 중복 제거, 부위 배율, `CastPower`로 위력 주입 |
| Projectile | ✅ | 경로 스윕, 관통, 사거리 소멸, 폭발. **유도**(`_turnRate`, 발사자가 `homingTarget`을 실어 보냄), **맞는 몸**(`_body` — 루트 `TargetBase`+`Health`, 총에 맞으면 그 자리에서 편 가리지 않고 폭발). 2026-11-26 — 직격 위력이 `ResetTrail`에 지워지던 버그 수정(그동안 직격은 발사자 스탯으로 맞았다) |
| ProjectileCaster | ✅ | 직전 위치→현재 위치 CircleCast. 터널링·중복타 방지 |
| `Enemy` | ✅ | 데이터 주입·사망·드랍 |
| `EnemyMoveController` | ✅ | Rigidbody2D 이동 + 진행 방향 바라보기. 다리(`EnemyLocomotion`) 걷기 / 비행 / 제자리. 제자리도 바라보기는 돈다(포탑) |
| `EnemyAIController` | ✅ | 상태 머신 Idle / Chase / Attack. 무장이 있으면 사격, 없으면 선딜 근접. 공격 중 이동 `_attackMove` 서서 / 돌기 / **옮기기**(자리 잡고 노리고 쏘고, 쉬는 동안 다른 자리로). 원거리 물러나기 `_kiteDistance`(롱샷 8·멘더 3.5·사격 드론 4, 한 번 2.5초 → 3초 서서 쏨, 2-6) |
| `EnemyManager` | ✅ | 플레이어 주위 고리에 스폰. 최대 수·주기 |
| 편 가르기 (`FactionType`) | ✅ | 캐스터가 때릴 편을 고른다. 적끼리 오사 방지 |
| 적 메카 조립 | ✅ | 플레이어와 같은 경로. `MechaLoadoutTableSO`가 매번 굴린다 |
| `HandController` 분리 | ✅ | 만들고 붙이는 일은 공용, 방아쇠만 플레이어/적이 다르다 |
| 단일 기체 | ✅ | 조립 없는 적. **1기체 1무기** `UnitWeapon` + `UnitWeaponSO`(아이템 아님, 플레이어 무기와 분리). 공격 방식은 파생 SO — 연발(`UnitBurstWeaponSO`: 단발·기관포·산탄) / 정밀(`UnitPrecisionWeaponSO`: 조준선 → 고정 → 한 발 또는 **조준선을 따라 긋는 연발** `_shots`). 총구 여럿이면 번갈아(`UnitWeapon._muzzles`). 맞히는 대상(지상/공중/둘 다)은 무기가 정하고 탄 판정에 걸린다(`ProjectileLaunchData.targetTypes`). 몸을 따라 쏘기(`_aimFollowsFacing` + 허용각), 잔해(`PartBreakFeedback._bodyRoot`) ([arch/enemy](arch/enemy.md#단일-기체)) |
| 터렛 공격 범위 | ✅ | `UnitRangeIndicator` — 지상 = 실선 원 + 옅은 채움, 공중 = 활공 높이만큼 띄운 점선 원(색도 다름). 반경 = 무기 사거리. 공격 중이면 진해짐. 조준선 `UnitWeaponFeedback` |
| 떠 있는 적 | ✅ | `EnemyMoveController._altitude`(로직) + `UnitHoverFeedback`(몸 띄움·흔들림·그림자). 떠 있다 죽으면 추락(`IDeathCrash` — 그때 속도로 미끄러지며 고도를 잃고 땅에서 부서짐). `_crashOnDeath` 끄면 그 자리에서(부표) |
| 드론 | 🟡 | R-2 몰이 적: 체력 낮춤·무리 키움·진입 15초 고요·처치 연출(`KillFeedback`)·연속 처치 HUD ([enemy](arch/enemy.md#떠-있는-적--드론부표-2026-11-25)). `Enemy_Drone_Gun`(사격 — 2026-11-26 교체: 아트 `Unit_Drone_1`, **편대**로 순찰 → 목표를 보면 산개 → 붉은 조준선 0.6초 + 고정 0.2초 → 조준선 따라 6연발 → 조준선 끄고 1초 쉬는 동안 자리 옮김, 사거리 9·탄 14, 속도 6, 탐지 18, 무리 3~5. 공격 자리는 같은 대상을 노리는 적끼리 2.2 이상 벌려 예약 `AttackSpotRegistry`) / `Enemy_Drone_Bomb`(자폭 — 돌진, 0.9 안이면 0.6초 멈춰 깜빡임 후 폭발 60, 격추되면 추락 지점에서. **아트는 터렛 스프라이트 축소·색칠**). 둘 다 `EnemyManager` 스폰 목록에 |
| 편대 (`EnemySquad`) | ✅ | 무리 스폰 때 프리팹이 편대를 쓰면(`_formationSpacing` > 0) 묶는다. 대장(살아 있는 첫 멤버) 순찰, 나머지 V자 대열. 하나가 보면 경보 공유. 산개 각도는 자리 번호로. 소대도 같은 클래스(편성 있으면) |
| 미사일 | ✅ | `Missile_0`(풀) — 유도(초당 110°), 체력 6, 맞히면 폭발 1.1. 총으로 떨어뜨리면 그 자리에서 **모든 편**을 맞히며 터진다. 폭발 연출 `ProjectileExplodeFeedback` + `FX_Explosion_Small`(FX_DefaultHit 복제 확대, 임시) |
| 부표(기뢰) | 🟡 | `Enemy_Buoy` — AI 없음, 제자리 떠 있음. 플레이어·적이 닿거나 맞으면 폭발(반경 2, 80, **모든 편**). 0.12초 뒤 이어 터져 연쇄. 중립 편. **배치는 맵 작업**(스폰 목록에 없음) |
| 적 역할 표시 | 🟡 | `EnemyRole`(`UnitDataSO._role`, 표시 전용) → `HostileLook` 테두리 색·굵기를 `EnemyRoleLookSO`(Resources `EnemyRoleLookTable`)에서. 소대 대장 = Elite. **임시** — 그림 오면 끄거나 고침 ([arch/feedback](arch/feedback.md)) |
| 폭발 (`UnitDetonator`) | ✅ | 자식 폭발 캐스터를 떼어(`DelayedCast`) 고정 위력으로 터뜨림. 불붙는 조건(반경·편·퓨즈·멈춤)과 죽을 때 터짐. 스스로 터질 땐 `Health.Kill(allowCrash: false)` |
| 새 적 넷 (11-5) | 🟡 | 버클러(`UnitFrontGuard` 정면 탄 직격 0) · 롱샷(정밀 포격 조준선) · 멘더(`UnitRepairAura` 주변 수리) · 트랩도어(`UnitBurrow` 매복). 값 확인 ✅, 손 확인 전. 치트 "새 적 소환" — arch/enemy.md 적 넓히기 |
| 무리 스폰 | ✅ | `UnitDataSO._groupSize` — 한 자리 근처(`_groupSpread`)에 여럿. 소대 편성은 `SquadDataSO` |
| 소대 (`SquadDataSO`) | 🟡 | 3개 — Scout(엘리트 9011 + 호위 9012) · ShieldLine(롱샷 + 버클러 ×2) · Nurse(멘더 + 장갑병 ×2, 11-5). 위협 1은 호위 −1·피해 −25%(2-6), 위협 2부터 드론 편대. 호위가 대장 앞을 막고, 대장이 죽으면 풀려 각자/광폭. 엘리트 특수 부품 확정 드롭. 맵 파일 소대 키 `Scout`. 순찰 = 맵마다 자동 고리(`SquadPatrolRoute`). 손 확인 남음 — arch/enemy.md 소대 |
| 보스 (`BossController`) | 🟡 | 거미 9013 — 다리 6(부위 체력, 마디 다리 그림 = 사용자 배치 + `SpiderLegRig` IK·삼각 보행, 부서진 다리는 떨어져 파편 → 남은 다리로 걸음 재계획·처짐·절뚝임, 속도 = 디딘 발 결과 `GaitScale`, E-3), 둘 부수면 3초 주저앉아 약점, 페이즈 3(미사일·드론 소환·빠른 쏘기), 싸움터 닫힘(고리+속도 제한). 부위·약점 콜라이더 트리거(지나감, E-1). 맵 = .gmap 표시 층 보스 마커(MarkerType 4). 체력 바 `HudBoss`. 첫 처치 기록(탈출 때 확정, 파괴면 버림) + 확정 칸 신경핵 7012(처음 확정·이후 25%) · 다리 35% 자이로 7011 → 연구 26 → 집게포 1004(제작소). 공성자 9020(11-6) — 거의 고정 포격(예고 원 1.5초 → 폭발), 포신 2(부수면 발 수 줄고 주저앉음), 등 방열판 약점 ×2.5 늘 노출, 페이즈마다 증원(버즈·버클러), 확정 칸 탄도계 7013 → 연구 35 → 탄착 보정기 2008. 선회자 9021(다듬기 2-5) — 공중(벽만 막힘), 플레이어 둘레를 돌며 좌우 포대 번갈아 미사일(예고 1.2초), 포대 2(부수면 기관총만) + 날개 4(BossPart 400, 추력 — 하나 잃으면 기울고 느려짐, 둘이면 나선 추락 → 땅에서 파괴, `WingFlight`, E-2). 공중 정렬(SortingGroup), 확정 칸 유도칩 7014 → 연구 36 → 다연장 랙 2009(열 +40%). 그림 = 사용자 그림. 손 확인 남음 — arch/enemy.md 보스 |
| 테스트 터렛 | 🟡 | `Enemy_Turret_Test`(기관포, 지상) / `_Sniper_Test`(정밀, 둘 다) / `_Flak_Test`(산탄, 공중만). 무기 `08.SO/UnitWeapon/`. 아트·이펙트·소리 임시, 셋 다 `Item_Unit_TurretTest`(9001) 데이터 공유 |
| 대포·미사일 포탑 | 🟡 | (2026-11-26, 아트 있음) `Enemy_Turret_Cannon`(정밀 한 발 40, 사거리 11, 둘 다, 9005) / `Enemy_Turret_Missile`(좌우 발사관 번갈아 4연발 → 쉼 3.5초, 유도 미사일, 사거리 15, 둘 다, 9006). 씬에 놓임(더미 `TestTurret_1/2` 자리). 소리 없음 |
| `IAimDirectionProvider` | ✅ | 무기가 겨누는 쪽을 인터페이스로 묻는다 |
| `UnitDataSO` | ✅ | 유닛 데이터 + 전리품 테이블. Id 대역 9000~9999 |
| Shadow | 🟡 | 크기 설정만 |

캐스터는 `CircleCaster`와 `ProjectileCaster` 두 종류입니다.

벽(`MapGrid`)이 탄·폭발·조준을 막는다 ([map](arch/map.md#탄폭발)).

## 플레이어

| 시스템 | 상태 | 비고 |
|---|---|---|
| PlayerInput | ✅ | 입력 리더 SO. `PlayerInput.asset` 존재 |
| 조종권 / 기체 분리 | 🟡 | `PlayerPilot`(Managers 아래)이 입력을 들고 기체(`Player`)에 탄다. `Board`/`Disembark`, 표시 쪽은 `LocalMecha`·`OnLocalMechaChangedEvent`. 인벤토리 화면 주인은 `InventoryOwner`(탄 기체 / 들여다보는 기체) ([input](arch/input.md#조종권--playerpilot--기체--player-2026-11-27)) |
| 이동 | ✅ | Rigidbody2D, 질주는 Percent modifier, 기절 시 정지. **착륙 / 활공 두 모드** |
| 활공 / 착륙 (Space) | 🟡 | `PlayerMoveController`. 활공 = `TargetType.Air` + 속도↑ + 연료 상시 소모 + **몸체가 0.6 뜬다**(`Altitude`, `GlideFeedback`, 카메라 줌아웃). 고속 착륙 미끄러짐 + `SkidCameraShake`, 착륙 후 1초 잠금. **수치 미조정** |
| 조준 | 🟡 | **마우스 시점**: 좌우 이동량 = 회전, 차체가 쫓고 조준은 최대 비틀림까지(스탯 `HullTurnSpeed`·`MaxTwist`, 부스터 1 +30 — 2026-12-17). **조준 보정**(정면 8도 안 적으로 0.6 끌림). 화면 안 커서 혼합은 해 보고 되돌림(2026-12-17). **팔 회전**(`MechaArmAim`, ±20·발사 튐), 탄 = 총구 → 조준점. **자동 조준**(휠 클릭): 대상 잡기·무기 자동 사격(`AimTargeting`). 보조선·타게팅 마크(`AimGuide`), 커서 잠금(`CursorMode`), WASD 화면 기준. 예전 커서 조준은 `_mouseLook` 끄면. 코드 확인 ✅(회전 스탯·팔 수렴·탄 방향). **손 확인 전** ([input](arch/input.md#마우스-시점-2026-12-06)) |
| 주/보조 입력 | ✅ | 좌=Primary, 우=Secondary. **좌=좌무기 / 우=우무기로 고정 배분됨** |
| 정조준(총 + 우클릭) | ❌ | 기능 폐기. `SetAiming`과 카메라 줌 기계장치는 남김 |
| 소모품 사용(우클릭) | ❌ | 폐기. 수리는 R(필드 수리)로 |
| 투척무기 | ❌ | 한 버튼 구조와 충돌. 되살리려면 눌러-떼기로 재작성 |
| 핫바 (인벤토리 앞 7칸) | ❌ | 무장은 장비 슬롯이 정한다 |
| 무기 들기 | ✅ | 핫바가 아니라 `Equipment[ArmLeft/ArmRight]`를 따라감 |
| 전력 / 연료 | ✅ | `VitalStatus`. 전력 200(실드 회복만 씀) · 연료 500(부스터·대시·활공). 연료 0 = 부스트 ✗·이동 -40%·전력 회복 멈춤, 손상·잠김 없음(B-4). 값 확인 ✅(리플렉션) ([mecha](arch/mecha.md#기체-자원--전력과-연료)) |
| 피해 계산 (단계 4.5) | 🟡 | 실드 관통률 p(실드 몫 d·(1−p), 장갑 몫 d·p) · 도탄(장갑 직격 60°↑, 경 ×0.5 / 중 ×1.5) · 장갑 경/중·내화 · 실드 발화 저항·반사 · 파츠 자체 실드 `PartShield`(적) · 작열(소이). 탄 프로필 `DamageProfile`, p·r은 무기 스탯. 값 확인 ✅ (도탄 60발 중 36 — 기대 31.5). **손 확인 전**. 시험 적 4종 치트 "전투 > 방어 유형 적 소환". 갑각(`deflective`, 11-4) = 탄 직격 각도 문턱 없음 — 셸백·버즈 치트 "시험 상대 소환" ([combat-core](arch/combat-core.md#피해-계산--실드-관통도탄장갑-2026-12-18-단계-45)) |
| 실드 | ✅ | `ShieldStatus`. 피해를 먼저 받고 실드 몫만 깎음(관통분은 장갑으로, 단계 4.5). 20초 대기 후 전력을 쓰며 회복. 코어 Deltas로 수치. 실드 원(`ShieldHitArea`)이 판정 — 실드가 있는 동안만 켜짐. 실드 프리팹 `UnitShield`(플레이어·`Enemy_Test` 공용), 0이면 그림도 꺼짐. 플레이어 1000 / 적 400·700. 깨짐·복귀 연출 `ShieldFeedback`(프리팹) + `ShieldBreakCameraShake` |
| 부위파괴 | 🟡 | `MechaPartHealth`. 팔·추진체 체력(`EquipableItemDataSO._partHealth`), 코어 = `Health`. 맞은 부위는 히트박스가 붙은 소켓으로. 부서지면 어두운 조각으로 떨어져 나가고(`PartBreakFeedback`) 화면 크게 흔들림. 팔 파괴 = 무기 정지, 추진체 파괴 = 활공·부스터 불가 + 40% 감속. 추진체 `Item_Booster_Booster1`(Unit_Booster_1_0, 체력 120) + 히트박스. HUD 실루엣 `PartMechaSilhouette` |
| 필드 수리 (R) | ✅ | `MechaRepair` + `RepairKitDataSO`(Id 10000~). 키트 1개 → 4초간 코어·부위 각 60. 맞으면 끊김(키트는 소모). 부서진 부위는 대상 아님(이미 슬롯에서 빠짐, 2026-12-06) |
| 소모품 사용 | ❌ | `PlayerItemUseController`. 쿨타임 UI는 과열 게이지로 재활용 |
| 포복(Crawl) | ❌ | 폐기. 액션이 `Glide`로 이름이 바뀌었다 |
| 재장전 | ❌ | 제거됨. R 키는 필드 수리로 쓴다 |
| 상호작용(Interact/Use) | 🟡 | 입력만 있고 대상 탐색 없음 |
| 장비 → 스탯 연결 | ✅ | `MechaPartController`. 슬롯별 origin, 교체 시 먼저 걷어냄 |
| 기체 회전 | ✅ | `MechaRotationController`. 상체가 먼저, 하체가 뒤따라옴 |
| 출격 로드아웃 | ✅ | `MechaLoadoutSO`(장착 + 적재) + `MechaPartController`. 새 판 리셋도 여기서 |
| Part Forge 창 | ✅ | `Tools > Mecha > Part Forge`. 생성·설정·로드아웃·Play 한 흐름 |
| 기체 조립 (소켓·프리팹) | ✅ | `MechaSocket` / `MechaPartView` / `MechaAssembler` + Part Forge |
| 발사 애니메이션 | ✅ | `WeaponFireAnimator`. Animator.Play 직접 호출 |

## 아이템 / 인벤토리

| 시스템 | 상태 | 비고 |
|---|---|---|
| ItemDataSO / ItemDatabase | ✅ | `uint Id` 기반 |
| Id 대역 | ✅ | 타입별 번호대(무기 1000~, 탄약 3000~). 대역마다 커서가 따로 |
| Id 충돌 해결 | ✅ | Ctrl+D 복제 감지(임포트 시 경고) + 인스펙터 원클릭 정리 |
| UI 아이콘 / 월드 스프라이트 | ✅ | `IconSprite` / `WorldSprite`(비면 아이콘으로 폴백) |
| 이름 3겹 | ✅ | 에디터 식별자 / 기본 표시명 / 로컬라이즈 키 |
| 로컬라이제이션 | ✅ | `Localization.Get` 창구 + `LocalizationTableSO` + 언어 전환(PlayerPrefs 저장, 패널 밖 글도 다시 그림). 건물·대부분 아이템은 en 줄 없음 |
| LocalizedText | ✅ | TMP ⋮ 메뉴 `Localize`. 키 자동 생성, 원문 표 등록, 일괄 처리 |
| 표 편집기 | ✅ | `Tools > Localization > 표 편집기`. 격자 편집, 빠진 칸 필터, TSV 복사/붙여넣기 |
| 동적 문구 | ✅ | `Localization.Format` + `UIPanelBase.RefreshLocalization` |
| 구글 시트 자동 동기화 | ⬜ | 지금은 TSV 복사/붙여넣기로 수동 왕복 |
| Item Creator 창 | ✅ | `Tools > Item Creator`. 타입 스캔, 이름 규칙, 일괄 리네임 |
| Item Database 메뉴 | ✅ | `Tools > Item Database > Rebuild`. 자동화에서 스캔을 부를 수 있다 |
| 개체 상태 (`ItemInstance`) | ✅ | 무기 모듈·개량이 인벤토리에서도 유지됨. **장비는 전부 개체**이고 손상이 파츠를 따라다님 (2026-11-27). **부위 체력 = 내구도**(`Durability`, 만분율 정수), 사격 마모 없음, 부서지면 슬롯에서 사라지고 재료 잔해(`PartWreckLoot`) (2026-12-06) |
| 주둔지 ↔ 필드 (`SceneFlow`) | 🟡 | `GarrisonScene`(출격구) ↔ `IngameScene`. 탄 기체는 손상·적재함 그대로 건너간다 ([run](arch/run.md#씬-건너기--주둔지--필드-2026-11-27)) |
| 채집 (드릴·자원 블록) | 🟡 | `Item_Tool_Drill`(팔, 누르고 있으면 캠). 자원 6종(구리·납·주석·티타늄·금·우라늄). 블록은 다 캐면 잔해. 주둔지 = 시드 고정 + 캔 상태 저장, 필드 = 판마다. **아이콘·연출·충돌 없음, 수치 임시** ([sandbox](arch/sandbox.md)) |
| 조립기 / 격납 / 창고 | 🟡 | 주둔지에 씬 기체 없음 — 기록으로만 서고 저절로 타지 않는다(지휘 모드). 조립기: 개인 창고 코어·세워 둔 기체 탑승·보급 기체(무료 코어·구성 재료 제작은 10-3에서 뺌, 코어는 제작소). 보급 기체(`SupplyMecha`, 10-2 — R-2부터 양팔 보급형 점사총 + 소구경 탄 120, 출격 가능한 기체가 없으면 조립기·센터타워 창에서 무료, 보급형 3종은 기체에 묶임(빼기·버리기 불가)·분해·가치·수리 0, 결과 화면 잃은 가치 `ItemValue`) 플레이 확인 ✅(리플렉션: 파괴 → 잃은 가치 0 → 받기 → 두 번째 null → 출격). 서 있는 기체는 떠날 때 격납고에 적고 돌아오면 다시 선다. 주둔지에서 코어만 잠금. 인벤토리 = 적재함 + 창고. 타지 않고 장착·적재 = 기체 창 '장비'(`InventoryOwner.Inspect`, B-3). 탄종 고르기 = 기체 창 본문 링크(B-2). **건물 아트·연출 없음** ([run](arch/run.md#주둔지--조립기--격납--창고-2026-11-29)) |
| 탈출 / 결과 | ✅ | `ExtractionZone`(버티기 8초, 피격 무관) → 주둔지 `PanelRunResult`. 파괴도 결과 → 주둔지(기체 없이, 안전 슬롯 → 창고). 기체 없이 오면 지금은 기본 구성 ([run](arch/run.md#판의-끝--탈출--파괴--결과--주둔지-2026-11-27)) |
| 판 밖 상태 (`PlayerProfile`) | 🟡 | 개인 창고 60칸(장비 — 재료·탄약은 공용 기지 창고 `BaseState.Storage` 120칸, `StorageRoute`, 2026-12-14 [production](arch/production.md#창고--기지개인-2026-12-14))·격납고 기록·건너는 기체(`MechaRecord`). 새 판에도 인스턴스가 남음. **UI 없음.** 씬을 건너도 남는다(조종권이 DontDestroyOnLoad) ([run](arch/run.md#판-밖-상태--playerprofile-2026-11-27)) |
| Inventory | ✅ | 칸 기반, 스택 병합, 인스턴스 아이템 단독 칸 |
| EquipmentController | ✅ | 슬롯 관리만. 효과는 `MechaPartController`가 붙임 |
| 장비 슬롯 구성 | ✅ | 코어 / 좌팔 / 우팔 / 추진체 |
| 월드 아이템 (드랍/줍기) | ✅ | `WorldItem` + `WorldItemSpawner`. 풀 등록 필요. 흩뿌리기 = `GameRandom.World`(P-3) |
| 디버그 지급/드랍 | ✅ | `DebugItemSpawner` — 단축키로 지급 |
| 인벤토리 칸 수 | ✅ | `AgentStatus.InventorySize` 스탯. 줄면 넘친 건 바닥에 |
| 내구도 | ✅ | `ItemInstance.Durability`. 무기는 발사마다 감소, 0이면 사용 불가 |
| 사용 가능 판정 | ✅ | `ItemUsability` 한 곳. 슬롯 표시와 실제 동작이 같은 답 |
| 재료 / 고철 | 🟡 | `MaterialDataSO`(7000~). 임시 4종(강철·회로 기판·고분자·연료 전지) + 고철. **아이콘 없음** |
| 재료 구성 / 분해 | ✅ | `ItemDataSO.Composition` + `_disassemblable`. 우클릭 → 분해(`ItemDisassembly`, 넘치면 발밑). 코어 3종·터렛 유닛 데이터에 구성 입력 |
| 저장/불러오기 | 🟡 | (2026-12-18) 슬롯 1·자동 이어하기, 출격 직전·주둔지 1분·끌 때 저장, 필드에서 끄면 기체 손실, 버전 다르면 백업 후 새 게임, 일시정지 새 게임·타이틀로. 타이틀 씬(2026-12-24, 이어 하기·새 게임 확인·설정 자리·종료) + 프롤로그(2026-12-24, 카드 6 `PanelPrologue`, 넘김·건너뛰기 플레이 확인 ✅) + 새 게임 구성 하나(`Resources/Base/GarrisonLoadout_NewGame`, 오른팔 빔), 코드 확인 ✅(새 게임·이어 하기·타이틀로 왕복). 플레이 확인 ✅(이어 하기·끌 때 저장·출격 중 종료 = 기체 없음·새 게임 두 번 누르기·저장됨 표시). **손 확인 전** ([save](arch/save.md)) |
| 안내(튜토리얼) | 🟡 | (2026-12-24, 9-3 틀 · 9-4 주둔지 첫 안내 · 9-5 첫 출격 · 9-6 세 고리·첫 습격) `TutorialDirector`(숨긴 DDOL, 0.25초 판정)·`TutorialStepSO`/`TutorialSequenceSO`(`Resources/Tutorial/`)·조건 `TutorialCond*` 23·통신 상자 `HudTutorialComms`·강조 `TutorialMarker`(조립기·센터타워·연구소+건설 줄/탭·탈출 지점)·필드 훈련 `TutorialFieldSession`(드론 2 → 호위 1, 첫 탈출 전만)·저장 `BaseSnapshot.tutorial`·일시정지 끄기/켜기·건너뛰기. 단계 25(R-6 안내형: 의뢰 22·의뢰 고르기 25·보스 23·작업장 24 더함, 강제는 출격·탈출·다시 출격·첫 습격만, 이미 끝난 단계는 안 보이고 넘김, 단계 밖 중개인 한 줄 2종 — 경계 오름·첫 보스 처치, 저장 `remarks`. 값 확인 ✅ — 보스 예고 → 23 보임 → 처치 → 17, 귀환 2로 23 조용히 넘김, 작업장 창 → 24 끝, 시설 탭 고리). 다듬기 P-1: 훈련 중 탄 보충(60 아래 → 시작 양)·훈련 자리 60 안 맵 적 잠재움·마커 RectTransform 고침. 다듬기 P-2: 통신 상자 PopupGroup(창 위, 아이템 팝업·파괴 화면 땐 숨음)·건설 모드 때만 비킴, 탄 보충 = 쏜 만큼까지, 습격 글 자동 넘김, 월드 고리 진하게, 16 보상 + 연구 하나, 1·7 글 = 우클릭 '장착'·'> 기지'. 보이기 조건·보상·첫 습격 호출. 플레이 확인 ✅(4→…→2→9→15→3 → 탈출, 두 번째 출격 무리 없음, 일시정지 중 단계 시간 멈춤 / 9-6 리플렉션: 귀환 1→16 보임·채굴 → 보상, 17 숨김 → 귀환 2, 연구 → 18, 귀환 4 대체 → 19 → 첫 습격 2파도·약화 → 이김·짐 둘 다 → 20 → 끝). **손 확인 전** ([tutorial](arch/tutorial.md))

**에셋** — 무기 `Perro`, `Scatter` / 모듈 `ScopeReddot`, `HeavyCoolant` + 11-3 여섯(2002~2007). 추진체는 [mecha](arch/mecha.md) 목록.

**아트** — `Unit_Core.png`에 코어 13종이 들어와 있습니다. 프리팹으로 올린 것은 하나뿐입니다.

**기체 파츠 에셋** — `Item_Core_TestCore`(Id 6000, 체력 +50) 하나. 소켓 3개(양팔·추진체)와 `WaistRoot`를 가진 `CoreTest` 프리팹이 붙어 있습니다. 검증용입니다.

## 무기

| 시스템 | 상태 | 비고 |
|---|---|---|
| WeaponStatus | ✅ | 20종 스탯, 인스턴스별. origin 기반 modifier로 모듈·개량·탄약·열이 전부 얹힌다 |
| 개량 (`UpgradeSO`) | ✅ | 단계별, 누적 아닌 교체. Id·단계 비용·시간(2026-12-17), 4종(화력·냉각·연사·정밀) `Resources/Upgrades` |
| 모듈 (`ModuleDataSO`) | ✅ | 스탯만 바꾸면 프리팹 불필요 |
| 모듈 +6 (11-3) | 🟡 | 무기 KillVent 2002(동작, 처치 → 열 35%)·NeedleChoke 2003 · 코어 Bulwark 2004·Aegis 2005 · 추진체 DashCharge 2006(동작, 대시 → 첫 발 +40%, 재충전 3s)·ReserveTank 2007. **파츠 모듈 칸**(CoreSystem 7·BoosterNozzle 8, `ModdableItemInstance`·`PartItemInstance`·`MechaModuleBehaviour`). 제작 32~37 · 연구 33·34. 아이콘 임시(기존 둘). 값 확인 ✅ · `ModuleTests`. **손 확인 전** ([mecha](arch/mecha.md#파츠-모듈-11-3), [weapon](arch/weapon.md#모듈-6종-11-3)) |
| 발사 모드 | ✅ | Single / Burst / Auto / Charge 전부 동작 |
| 실제 발사 로직 | ✅ | `PlayerRangedWeapon`. 쿨타임, 산탄, 반동 이벤트 |
| 탄약 급탄 | ✅ | `WeaponAmmoController`. 적재함에서 바로 당겨 쓴다 |
| 과열 | ✅ | `WeaponHeatController`. 소프트(쿨타임 +15%까지) + 하드(락). 게이지 UI는 미착수 |
| 추진체 2종 (11-2) | 🟡 | Swift 6011 돌진(대시 5 · 연료 5 · 쿨 0.9, 체력 90) · Beetle 6010 중장(이동 -20%, 체력 240, 적재 +8, 연료 +200, 대시 2.5/16/2.2). 부스트·대시 값이 추진체 SO로(`BoosterDataSO`). 제작 30·31 · 연구 31·32. 그림 임시(틴트). 값 확인 ✅. **손 확인 전** ([mecha](arch/mecha.md)) |
| 새 계열 4종 (11-1) | 🟡 | FireAnt 1006 화염(Flamer, 원뿔 연사·Fire·발화) · Firefly 1007 광선(Beam, 초고속 탄 = 광선, 도탄 0) · Heron 1008 레일(Charge, 관통 4·설치 블록 통과) · Osprey 1009 유도(Rocket, 조준점 4 안 잠금 → Missile_1). **탄 없음**(`_calibers` 빈칸, 과열만). 제작 26~29 · 연구 27~30. 그림 임시(틴트). 값 확인 ✅(피해식·작열·과열 락·블록 통과·벽 멈춤·유도 명중). **손 확인 전** ([weapon](arch/weapon.md#새-계열-4종-2026-12-25-11-1)) |
| 근접 무기 | ⬜ | `PlayerWeaponBase`를 상속해 캐스터를 직접 Cast하면 됩니다 |
| 도구 (블럭 파괴) | ⬜ | 팔 슬롯을 무기와 공유하되 **판정은 분리** |

## 탄약

| 시스템 | 상태 | 비고 |
|---|---|---|
| 구경 (`AmmoCaliberType`) | ✅ | 무기 ↔ 탄약 호환 판정의 유일한 키 |
| 탄종 (`AmmoDataSO`) | ✅ | `WeaponStatDelta`로 성능 차이. 모듈과 같은 방식 |
| 장전 탄종 | ✅ | `WeaponItemInstance`가 들고 간다. 잔탄은 적재함 재고 |
| 자동 급탄 | ✅ | 다 떨어지면 그 무기는 끝. 보급 전까지 못 쏜다 |
| 탄종별 투사체 | ✅ | `AmmoDataSO.ProjectilePool`. 비우면 무기 기본 투사체 |
| 탄약 HUD | ✅ | `ArmStatus_Left` / `_Right` 두 인스턴스. 잔탄 + 열 게이지. R-5: 잔탄 20pt·탄종 14pt를 열 게이지 바깥 위끝 옆(게이지 가장자리 +6px), 탄 없는 막대 60×8. 연료 원(`GaugeFuel`) 아래 "연료" 라벨(`LabelFuel`, `ui.hud.fuelLabel`) |
| 탄종 전환 UI | 🔄 | 안전지대 로드아웃에서 지정 (`CollectAvailableAmmo` 재사용) |

**에셋** — 탄약 SO 4종.

## UI

| 시스템 | 상태 | 비고 |
|---|---|---|
| SlicedFilledImage | ✅ | 9슬라이스 + fillAmount 동시 지원, 전용 인스펙터 |
| SimpleGauge | ✅ | |
| UIPanelBase | ✅ | CanvasGroup 기반 Show/Hide/Toggle. `_closesOnCancel` 창은 열린 순서로 쌓여 ESC가 맨 위부터 닫는다(`TryCloseTop`). 자리(`_windowSlot` 정보·작업)마다 하나만(2026-12-16). 종류(`_windowKind` 모달·옆·팝업, W-1) — 모달은 공용 dim(`UIBackdrop`)·입력 막기·한 번에 하나, 팝업은 밖 클릭 닫기 ([ui](arch/ui.md)) |
| UI 틀 | 🟡 (2026-12-16) `UIWindowFrame`(머리·닫기 X) · `UIPaletteSO`(색 한 곳) · `UIButtonStyle`(주·보조·위험) · `UIListRow`. 주둔지 창 전부 적용, 정보 창 = 오른쪽 아래·작업 창 = 가운데. **인벤토리·HUD·결과 화면은 옛 모양, 꾸밈(그림·최종 색)은 마지막 단계** ([ui](arch/ui.md#ui-틀--창-틀자리팔레트-2026-12-16)) |
| 일시정지 | 🟡 | ESC / 패드 Start(`PlayerInput.OnPauseEvent`, `Pause` 액션). 다른 창이 떠 있으면 그 창 먼저. `PanelGamePause` → `GameTime.RequestPause`, 게임플레이 입력 막음. 계속하기 / 게임 종료. **UI 임시** |
| SectionInventoryGrid ↔ Inventory | ✅ | 슬롯 변경 이벤트 구독. 칸 묶음(Content)에 ContentSizeFitter — 없을 땐 높이 300 고정이라 창고(60칸)가 스크롤되지 않았다(2026-12-08 고침). 칸은 `CellInventorySlot` 프리팹으로 용량만큼 자동 생성. 배너에 사용 칸 "5 / 30"(남은 칸 3 이하 주황) |
| 인벤토리 배치 | 🟡 | 위 기체 구역(장비 4칸을 실루엣 모양 — 코어 위, 좌·우무기 양옆, 추진체 아래 — + 안전 슬롯), 아래 적재함 격자. 칸 라벨 한글(`ItemText.SlotName`). 게임은 멈추지 않는다. **스타일 임시** |
| 장비 잠금 | ✅ | 필드에서는 장비 칸을 드래그로 빼거나 끼울 수 없다(`EquipmentController.IsLocked`, 기본 true). 칸 오른쪽 위 자물쇠(`UI_Sheet_5_2`, `CellEquipmentSlot._lockMark`). 막는 건 UI 경로(`IItemSlotContainer.CanTake`/`CanAccept`)뿐 — 출격 로드아웃·죽음·툴의 `Equip`/`Unequip`은 통한다. 툴팁에 "장착 중 · 안전지대에서만 교체할 수 있습니다". 격납고(M5)가 `SetLocked(false)` |
| 인벤토리 UX 3·5단계 | 🟡 | 3 루팅 구역 ✅(잔해 루팅) · 5 모듈·개량은 격납고의 파츠 상세 화면(M5) |
| 강조 (`Highlight`) | 🟡 | 찍기 + 관측(`IHighlightSource`). 표시 `YellowDot`·`CountHighlighter`. 아이템 칸 우상단 새것 점(NewItem, 커서 올리면 꺼짐). 퀘스트 쪽은 아직 쓰는 곳 없음 ([ui](arch/ui.md)) |
| 결과 화면 칸 | ✅ | 탈출 = 적재함 + 얻은 것 노란 점 / 파괴 = 잃은 것 읽기 전용 칸 + 붉은 덮개. 도중에 부서진 파츠도 잃은 것·잃은 가치에(다듬기 2-1, 탈출이어도) 리플렉션 ✅ **손 확인 전** ([ui](arch/ui.md#결과-화면--panelrunresult)) |
| UI 애니메이션 (`UIAnimationPlayer`) | 🟡 | 레거시 Animation. Show/Hide/이름 클립, `UIPanelBase` 연동, 멈춤에도 돎. `04.Animations/UI/` 자동 Legacy·메뉴·인스펙터 버튼. **에디터에서 아직 안 돌려 봄** ([ui](arch/ui.md#애니메이션--uianimationplayer-2026-11-30)) |
| 슬롯 컨테이너 추상화 | ✅ | `IItemSlotContainer` — 인벤토리/장비가 구현 |
| 드래그 이동 | ✅ | 병합·스왑. **Alt 드래그 = 반**(홀수면 원래 칸에 큰 쪽). 왼쪽 버튼만 — 오른쪽은 메뉴. `ItemTransfer` 한 곳에 규칙(뺄 수 있는지 `CanTake`까지) |
| 우클릭 메뉴 | 🟡 | `PopupItemContext` — 커서 옆 작은 메뉴. 목록은 `ItemContextActions`: 사용(수리 키트 — 그 칸의 키트로 `MechaRepair.TryStartRepair(slot)`) · 분할 · 분해 · 장착 · 수리(주둔지, 끼우지 않은 깎인 장비 — `ItemRepair`) · 버리기. 못 하면 회색 + 이유. 메뉴 밖 클릭·ESC로 닫힘. **자세히 보기(도감) 없음** |
| 분할 창 | ✅ | `PopupItemSplit` — 슬라이더 + 입력칸(서로 맞춤), 취소/확인. 같은 적재함의 첫 빈 칸으로. 처음 값은 반 |
| 아이템 선택 | ✅ | `ItemSelectionController`, 어느 칸이든 클릭 |
| 버리기 | ✅ | **패널 밖에 놓으면 버린다** — `ItemDragController._keepAreas`(각 Section 상자) 밖. 밖으로 나가면 고스트에 "버리기" + 패널 뒤 붉게(`DiscardHint`). 버리는 길은 `ItemDiscard` 하나(드래그·메뉴·`ItemDropArea`·**X 키** — 커서 밑, 없으면 고른 칸 통째로, `ItemContextActions.TryDiscard`, 들여다보는 기체면 그 발밑, B-5. 창 숨김·죽음·분할 창이면 ✗ — 창은 CanvasGroup 숨김이라 `PanelInventory.OnHide`가 선택·`CellInventorySlot.ClearHovered` 비움. 메뉴 글 키 = `PlayerInput.DropKeyLabel`). 버린 사람은 줍기 반경을 한 번 벗어나야 다시 줍는다(`WorldItem.IgnorePickupBy`) |
| PartPlayerStatus | ✅ | 체력·실드(겹침, 실드 남으면 실드만 / 0이면 체력만) + 전력 / 연료 게이지 |
| PartMechaSilhouette | 🟡 | 기체 실루엣. 조립된 코어·팔·추진체 스프라이트를 그대로 Image로 옮기고 단색 셰이더(`UI/SilhouetteSolid`, 안쪽 외곽선) + 부위 체력 색(부서지면 어둡게). `PartHud/MechaSilhouette`. **위치·크기(`_pixelsPerUnit`) 미조정** |
| SimpleGauge 서브게이지 | ✅ | `_increaseMode`(Instant / SubFirst) · `_decreaseMode`(Instant / BlinkThenDrain). 체력·실드 = SubFirst + Blink, 연료 = SubFirst + Instant, 나머지(전력·과열) Instant. 처음 값·다시 켜질 때는 연출 없이 맞춘다 |
| PartRepairStatus | 🟡 | 실루엣 위. 키트 수 상시, 수리 중 진행 막대, 완료·중단·키트 없음 문구 후 흐려짐. **배치·스타일 임시** |
| PartGlideStatus | 🟡 | 연료 게이지 옆. 준비 / 활공 중 / 착륙 잠금(남은 시간 막대) / 연료 없음 / 추진체 파손. **배치·스타일 임시** |
| PopupItemInformation | ✅ | 슬롯 호버 시 커서 따라다님(상세는 호버로만 — 클릭 고정 없음). 이름·설명·**수치**(`ItemStatSheet` — 무기는 모듈·개량·탄 반영 최종값, 파츠는 Deltas, 탄·모듈·수리 키트). 적재함의 장비는 들어갈 칸 중 먼저 차 있는 칸의 장착품과 비교해 ▲▼(좋으면 초록). 장비 칸은 "장착 중". 내용 길이에 맞춰 늘어나고 자체 Canvas(UI 레이어 100)로 HUD 위에 |
| 토스트 (`Toast`/`ToastView`) | ✅ | 가운데 위, 아래에서 위로 쌓이며 흐려짐, 최대 3, 같은 말은 ×N. 건설 실패 이유가 여기로 ([ui](arch/ui.md#토스트--toast--toastview-2026-12-08)) |
| 아이템 도감 (`PopupItemCodex`) | 🟡 | 아이콘 클릭으로 열림(`ItemIconLink`, `CostStrip`엔 자동). 설명·수치·쓰이는 곳. 인벤토리 칸·우클릭 메뉴에서는 아직 안 열림. **스타일 임시** |
| UIInputBlocker | ✅ | 패널이 뜨면 조준선·발사 차단 (겹침 대비 카운트) |
| PartEquipmentStatus | ✅ | 팔마다 하나. 잔탄 + 열 게이지(잠기면 남은 시간). **위치·크기는 임시** |
| PopupReload | ❌ | 재장전 폐기 |
| PlayerAimPoint | ✅ | 커서 추적. 조준점·조준거리를 **코어**가 정함(`CoreDataSO._aimPoint`, `Unset`=-1이면 `_defaultStateType`). 코어 계열 200~(`CoreStandard`) |
| WeaponPartBase | ✅ | `_slot`으로 어느 팔을 볼지 지정. 다른 팔의 변화는 여기서 걸러짐 |
| 목표 줄·안내 화살표 `HudObjective` | 🟡 (R-1, 2026-12-29) | 필드 "목표 · 의뢰 → 탈출" + 가장 가까운 탈출구·의뢰 자리 화면 끝 화살표·거리(`FieldGuide`), 주둔지 받은 의뢰·보상. 값 확인 ✅, **손 확인 전** ([ui](arch/ui.md)) |
| 지도 핑 | 🟡 (U-4, 2026-12-30) | 미니맵·M 지도 휠클릭 → `PopupMapPing`(글·색) → `HudMapPings` 표식·가장자리 화살표·처음 보일 때 펄스. 20초, 8개, 땅 밖 거름. 글 쓰는 중 게임 키 끔(`UITyping`). 협동 kind 38. 그림 임시(`UI_MapPing`) ([ui](arch/ui.md#지도-핑--mappingshudmappingspopupmapping-u-4-2026-12-30)) |
| UI 확인 씬 `UICheckScene` | 🟡 (U-6, 2026-12-30) | `00.Scenes/Dev`, 에디터 전용. 창 19 + HUD 12 하나씩·클립 틀기, 저장 끔. 에러 0, 대상 없는 창 5·조건 HUD 6은 안 보임 ([ui](arch/ui.md#ui-확인-씬--uicheckcontroller-u-6-2026-12-30)) |
| PartConditionDisplay ↔ 상태이상 | ✅ | 셀 재사용, 남은 시간 갱신 |
| PartHudHotbar ↔ Equipment | ❌ | 핫바 폐기. 무장 HUD 좌/우 2칸으로 대체 |
| MainCanvas / SubCanvas | 🟡 | Initialize/LateInitialize 뼈대만 |
| Button | 🟡 | 호버 스케일 필드만, 핸들러 비어있음 |
| UIManager | ⬜ | 패널 라우팅 미정 |

HUD와 인벤토리는 `Start()`에서 씬의 `Player`를 찾아 스스로 붙습니다. 플레이어 스폰 흐름이 생기면 `Bind()`를 밖에서 불러주면 됩니다.

**연결 필요** — `Inventory` 토글 입력 → 패널 `Toggle()`. `ConditionVisualTableSO` 에셋 생성 후 `PartConditionDisplay`에 지정.

TextMeshPro와 UI 스프라이트 시트가 들어와 있습니다.

## 기지 (주둔지)

코드 설명은 [arch/base](arch/base.md)(시간·격자·공사·건설 UI)와 [arch/production](arch/production.md)(시설·자원 흐름).

| 시스템 | 상태 |
|---|---|
| 절대 시각 (`WorldClock`) | 🟡 (2026-11-30) UTC **밀리초 정수**(2026-12-06), 끝 시각을 데이터에, 힙 타이머, 꺼진 시간(`LastSeenMs`). 저장에 감은 양까지 담음(2026-12-18, [save](arch/save.md)) ([base](arch/base.md)) |
| 기지 — 상태·격자·건물 | 🟡 (2026-11-30) `BaseState`(공유, 블록·건물) · `BuildGrid`(칸당 int, 정사각형 건물) · 공사 = 계획 → 건설 드론(짓기·업그레이드·헐기, 끝난 시각부터 다음 공사) · 주둔지 씬 연결. **주둔지 = 고정 맵 BaseCamp_0**(U-7a 2026-12-30, `GarrisonMap` + `BaseGrid._fromFieldMap`, 512×512, 흩기 꺼짐, 저장 Version 2) — 새 판·짓기 값 확인 ✅, 손 확인 전. U-7b — 광석(맵에 없으면 시드 흩기 325개 + 센터타워 둘레 4)·쓰는 땅 상자(`BuildGrid.Area` — 카메라·전초기지·흩기)·조립기 칸 가운데 ✅(값), 손 확인 전. U-7c — 습격 길 나눠 깔기(8000칸/프레임, 최대 3ms)·미니맵 4칸 묶음 128px·부분 칠하기 ✅(값), 거미 보스 씬에서 지움, 손 확인 전. 로드 ~20초 = 에디터 첫 렌더 JIT(URP 초기화 ~14초) + 도메인 리로드 — 씬 코드 ~0.5초, 안 고침. U-3 건설 연출 — 픽셀 디졸브(`_BuildRemaining` MPB, 헐기 거꾸로)·드론 부채꼴 광선(메시 + 공유 가산 재질) ✅(값·화면 한 장), 손 확인 전. 건물 표 = [base](arch/base.md#건물-표-2026-12-16)(시험 건물 지움, 2026-12-16). 플레이 확인(꺼진 동안 이어 짓기·취소 환불·필드 다녀오기). ([base](arch/base.md)) |
| 터(지역 확보) | 🟡 (2026-12-29) C-1 `SiteState` — `BaseState.Sites`·`ActiveSite`, 기존 멤버는 켜진 터로 넘김. 저장 `sites[]`·`activeSite` 덧붙임(Version 1). 옛 저장 같은 JSON 확인 ✅. C-2 필드 건설 — `FieldSiteHost`·`BuildGrid.Wall`·`SceneFlow.IsInBase`, 디버그 확보로 외곽 폐허에서 짓기·드론 ✅. C-4 불러오기 — 블럭 차이·하이브 억제·떠도는 적 반·확보 지역 저장·"출발", 나갔다 와도 같음 ✅. C-3 거점 핵심(Id 14)·`CaptureQuest`(설치·물결 2·90초, 실패 = 터 버림)·`Capture`=6·`CoreSite`=7 ✅. C-5 확보 지역 습격 = `FieldSite/Base/Defense`(RaidDirector), 들어오는 자리 = 옛 거점 둘레 ✅. C-6 핵심 상실 = 즉시 적 지역 + `ruins`(약한 벽·상자 50%), 재확보(의뢰 없는 확보 퀘스트) → 부서진 건물·수리 1/4 ✅. C-7 도착 = 핵심 옆 + 적재함 그 터 창고로, 행성 지도 "확보"·기지 요약 ✅. 리뷰 수정 — 불러오면 늘 주둔지 터, 교전 창(`CombatWindow`) 저장 = 출격 중, 벽 마스크, 협동 거점 맵 순번 ✅. C-8 협동 — 비춤에 호스트 켠 터 하나, 게스트가 그 지역에 합류해 서면 켜서 비춤, 호스트 부재 = 멈춤 + `hostAwaySite` 거절, `BaseCommand.site`, 확보 퀘스트 호스트만. 테스트로만 ✅ — 창 둘 손 확인 전. 리뷰 수정 2 — 안 끝난 습격 `Raid.unfinished`(덧붙임), 폐허 상자 개체 저장·놓기, 창고 손실 합계 내림·개체 번갈아, 재확보 상자 넘침 유지, 습격 길 다시 짜기 줄임, 도착 자리 둘레 탐색, 핵심 설치 사전 검사·되돌리기, 게스트 입고 거절 → 적재함, 호스트 터 번호 검증. 테스트·빌드로만 ([base](arch/base.md#터--sitestate-c-1-2026-12-29), [save](arch/save.md#터-c-1)) |
| 건설 계획 UI | 🟡 (U-2 2026-12-30) 왼쪽 좁은 창: 정보·비용 → 분류 탭(그림) → 4열 격자(순서 `_order`, 미해금 숨김, 재료 부족 흐리게). 미리보기 = 건물 그림 반투명. 안내 화면 아래 가운데. **P = 공사 멈춤/잇기**(터마다, 저장, 협동 명령 21). 플레이 값 확인 ✅(격자 3·탭 4, 멈춤 22초 → 끝 시각 22초 밀림), **손 확인 전** ([base](arch/base.md#건설-계획-ui-2026-12-01)) |
| 주둔지 창 지연 생성 | ✅ (2026-12-06) `GarrisonUILoader` — 조립·결과·건설·건물·제작·기체·센터타워 창을 `Resources/UI/Base/`에서 처음 쓸 때 만든다. 결과·조립 창은 닫히면 없앤다(`ReleaseWhenHidden`). 캔버스 프리팹에서 뺐다 ([ui](arch/ui.md#주둔지-창은-처음-쓸-때-만든다--garrisonuiloader-2026-12-06)) |
| 비용 칸 | 🟡 (2026-12-06) `CostStrip` — 요구 자원은 [아이콘 ×개수] 가로 칸. 건설 줄·제작법 줄·건물 창·수리 안내. 재료 11종 임시 아이콘(2026-12-08), 아이콘 누르면 도감 ([ui](arch/ui.md#비용-칸--coststrip-2026-12-06)) |
| 건물 내구도 | 🟡 (2026-12-22) 맞음·부서짐·기능 정지·드론 자동 수리. 멈춤/재개(제작 남은 시간 유지) 코드 확인 ✅ ([defense](arch/defense.md)) |
| 방어 시설 | 🟡 (2026-12-22) 기관포·유탄 포탑, 방벽(11~13), 창고 탄 소비. 코드 확인 ✅. **손 확인 전, 아트 재사용** ([defense](arch/defense.md#포탑--defenseturret)) |
| 습격 | 🟡 (2026-12-22, 첫 습격 2026-12-24) 시계·예고·파도·길 지도·성공/실패, `HudRaid`·미니맵. 파도 타이머 = 습격 시계 정수 ms(P-3, 프레임 시간 누적 — 멈춤·감기 안 흐름). 새 게임 안내 = 시계 세움(`RaidState.held`) → 안내 19가 정해진 첫 습격(드론만 2파도 2·3, 약화, 건물 피해 ×0.5 — 센터타워 ~5분) → 끝나면 `firstRaidDone`·평소 시계. 틈/막힘 경로·실패·성공·저장 왕복 확인 ✅(코드로). **난이도 손 확인 전** ([defense](arch/defense.md#습격--raiddirector-씬-defense)) |
| 전초기지 | 🟡 (2026-12-22) 파괴 → 특수 부품 → 60분 뒤 단계 +1. 확인 ✅(치트로 부숨). **직접 싸워 부수기 전** ([defense](arch/defense.md#전초기지--outpostsite)) |
| 주둔지 시작 구성(개발용) | ✅ (2026-12-06) `GarrisonLoadoutSO` + `GarrisonBootstrap` — 새 판 밖 상태에 한 번: 창고(자원·탄·파츠), 탄 기체, 건물(제작소), 드론 수 ([base](arch/base.md#주둔지-시작-구성--garrisonloadoutso--garrisonbootstrap-2026-12-06-개발용)) |
| 지휘 모드 | 🟡 (2026-12-14) 주둔지 기본 = 기체 없이 건설 시점. 건물 클릭 → 열기·출고함 받기, 코어 클릭 → 센터타워 창(격납고), 기체 클릭 → `PopupMechaInfo`(출격·탑승·수리). 가장자리 스크롤(2026-12-16). 아무것도 저절로 타지 않음, 귀환 적재함은 창고로(탄약·수리 키트 남김). 탑승 중 B = 내리기. 플레이 확인 ✅(코드로: 출격→귀환→세워짐·짐 내림, 수리 걸기, 조립, 제작 창·출고함). **마우스 클릭·카메라·가장자리 스크롤 손 확인 전** ([base](arch/base.md#지휘-모드-2026-12-14)) |
| 조립기 = 건물 | ✅ (2026-12-06) `Building_Assembler`(철거 불가·하나만·Lv2 업그레이드), 처음부터 서 있음(`_preplaced`). 건물 조건(`_requires`·`_unique`·`_removable`). 건설 시점(회전 없음·넓게·WASD 카메라) ([base](arch/base.md)) |
| 파츠 제작소·가공소 | 🟡 (2026-12-01, 가공소 2026-12-16) `RecipeSO`·`FabricatorState`(기지 것, 꺼도 흐름)·`Fabricator`(제작소·가공소 같은 코드)·`PanelFabricator`. **반복 작업**(끝난 시각으로 다시 걸기, 재료 대기). 가공소 = 광석 → 강철·회로·고분자·연료 전지. 강한 제작법 3종 = 특수 부품 + 제작소 Lv2. 플레이 확인 ✅(코드로: 반복 4회·L2 업그레이드·Burster 두 창고 지불·취소 환불). **반복 버튼·화면 손 확인 전** ([production](arch/production.md#파츠-제작소가공소-2026-12-01-가공소-2026-12-16)) |
| 주둔지 보강 2 | 🟡 (2026-12-16) 드론 비행(상태, 도착부터 공사), 자원 막대, 미니맵·전체 지도(확대 시 RenderTexture), 막힌 벨트 줄 쌓임·`IBeltSource`, 인벤토리 열면 건설 창 숨김, F1 = 1분 감기, 스냅샷 저장·불러오기(치트, 슬롯). 코드 확인 ✅(비행 1.8초 후 시작, 막힌 줄 3칸 3개에서 멈춤, 스냅샷 왕복 — 창고·벨트·기체). **손 확인 전, 무기 모듈·개량은 스냅샷에 담음(2026-12-17)** ([base](arch/base.md#공사--계획--건설-드론-2026-11-30), [ui](arch/ui.md#주둔지-hud지도-2026-12-16)) |
| 공장 보강 | 🟡 (2026-12-16) 채굴 6초/4초, 블록 ~72,000(실제 5일), 기지 창고 칸당 ×20, 비용 ×3~4·시간 ½, 벨트 1초, **코어 Lv1~3 = 드론 2~4**, **센터타워 기본 채굴**(구리·납·주석, 상한 200). 코드 확인 ✅(드론 2→3, 기본 채굴 100초 → 10·상한 200, 채굴기 6000/4000ms). **손 확인 전** ([base](arch/base.md#건설-드론-수--코어-레벨-2026-12-16), [production](arch/production.md#코어-기본-채굴--바닥-보장-2026-12-16)) |
| 비용 지갑 | ✅ (2026-12-16) `CostWallet` — 기지 창고 + 개인 창고, 아이템마다 갈 창고에서 낸다. 건설·제작·반복·조립·수리·비용 칸 전부. 넘친 환불은 센터타워 출고함 ([production](arch/production.md#비용-지갑--costwallet-2026-12-16)) |
| 특수 부품 | 🟡 (2026-12-16) `SalvageDataSO` 9종(무기·추진·코어 × 3등급, Id 11000~), 개인 창고. 적 잔해 = 전리품 표, 적 부위 잔해 = 그 계열 1등급 50%, 플레이어 부위 잔해 = 없음. 굴림 확인 ✅(코드로). **필드에서 실제로 부숴 보기 전, 3등급 쓰는 곳 없음, 아이콘 임시(16px)** ([items](arch/items.md#특수-부품--salvagedataso-2026-12-16)) |
| 수리 시설 | 🟡 (2026-12-06) `RepairBay`(창구·묶기)·`RepairJob`/`RepairQuote`(정수 견적)·`BaseState.Repairs`(꺼도 흐름)·`RepairDrone`(연출). 탄 기체만, 비용 = 재료 구성 × 잃은 비율 올림, 시간 작업, 수리 중 묶임(이동·장비 잠금). 주인(`PlayerProfile.Id`), 건물 창에서 중단(흐른 만큼 채우고 남은 비율 환불). 에셋(Id 4, 조립기 Lv2 조건)·카탈로그·플레이 확인 ✅(코드로). 낱개 즉시 수리(`ItemRepair`, 우클릭, 시설 견적 ×2, B-4) 값 확인 ✅ ([base](arch/production.md#수리-시설-2026-12-06)) |
| 출고함 공통화 | ✅ (2026-12-06) `OutputBin` — `BaseState.Outputs`(건물 번호 →). 제작소·센터타워(·채굴기)가 같이 씀. 합치기·받기·철거 막기·인스턴스 보존. 플레이 확인 ✅(코드로) ([base](arch/production.md#출고함--outputbin-2026-12-06)) |
| 센터타워 | 🟡 (2026-12-14) `CenterTower` — 맵에 하나, 6×6, 주인 없음, 맵 가운데(출격 코어 2×2를 대체). 기지 물자는 기지 창고, 장비는 센터타워 출고함(센터타워 창에서 받기). **센터타워 창**(2026-12-16) — 격납고 목록 + 기체 상세(출격·탑승·수리) + 목적지 자리. 귀환 기체는 코어 앞. 벨트 → 코어 → 창고 확인 ✅(코드로). **아트 없음**(파랑 원) ([production](arch/production.md#커맨더-코어--commandercore-2026-12-14)) |
| 건설 모드 조작 | 🟡 (2026-12-08) 휠 줌, 우클릭 끌어 영역 헐기(ESC 취소 — `EscapeInterceptor`), 바닥 격자 셰이더 교체(`Gunner/GridBackground`), 블록 크기 = 2×2칸. 건설 창 분류 탭(`BuildingCategoryType` — 생산·운반·시설·기타), 건설 모드에선 활공 안 됨, 실패 이유는 토스트, 조건 미달 줄은 검은 덮개 + 까닭, 요구량은 가진/필요, 나가기는 B만·우클릭 한 번 = 헐기(2026-12-08 오후). 헐기 경로는 코드로 확인, 끌기 화면은 손으로 확인 전 ([base](arch/base.md#건설-모드-조작-더-2026-12-08)) |
| 벨트 1차 | 🟡 (2026-12-08) `Conveyor`·`ConveyorNetwork`(씬, 줄 찾기·그리기) + `BeltLine`(`BaseState.BeltLines`, 처리량·닿을 시각). 채굴기·제작소 → 센터타워. 끌어 깔기·R 회전, 비워 둘 자리 위에도. **V-1(2026-12-30)** 계획 칸은 줄에 안 듦·앞 뺀 세 변 입력(`BeltTracer`, 손 확인 전). 합류 = 칸 공유 줄 묶음(`BeltMerge.Groups`, 저장 안 함)이 처리량 한 줄 몫 공유(`BeltMerge.Pull`, BeltTests). 한계: 합친 칸 그림 줄마다 따로(겹침). 플레이 확인 ✅(코드로). **손으로 깔기·화면 확인 전** ([base](arch/production.md#벨트-1차--conveyor-2026-12-08)) |
| 자동 채굴기 | 🟡 (2026-12-07) `AutoMiner` + `MinerState`(`BaseState.Miners`). 블록 옆에 짓고, 마지막 거둔 시각 방식(타이머 없음)으로 출고함에. 다 캐면 멈춤. 건물 창에 다음 하나까지 게이지 + "1/m" 표기. 채굴 파티클(U-5) `MiningParticles` 공유 2개(먼지·조각) — 값 확인 ✅(상한 30/초·화면 밖 0), **손 확인 전**. 업그레이드 경계·헐기 멈춤 처리. 플레이 확인 ✅(코드로). 주둔지 블록 양 ×8(2026-12-08 — 구리 40~70 등) ([base](arch/production.md#자동-채굴기--autominer-2026-12-07)) |
| 연구 | 🟡 (2026-12-17) `TechNodeSO` 21개(건설·무기·증강, 배리어·다른 페이지 선행, **무한 3** — 23~25, 비용 ×1.5/단계, 10-3: S300 C60 + 23 CoreT1×12 · 25 PropT1×8 = 원광·T1 흡수) · `ResearchState`(기지 공용, 시간 작업, 스냅샷) · `ResearchLab`(자리 = 레벨 합) · `PanelResearch`(V-3: 열림+바로 걸 수 있는 노드만 보임, 값 확인 ✅) · 편집기 `Tools/Tech Tree`. 효과 = 제작법·건물 레벨·개량 상한·기체/무기 수치·제작 시간. 코드·플레이 확인 ✅. **손 확인 전**, 툴팁·미리보기에 연구 보너스 없음 ([research](arch/research.md)) |
| 작업 현황 창 | 🟡 (2026-12-17) `PanelBaseTasks` — 센터타워 창 "작업 현황" 버튼. 주둔지 시간 작업 전부 한 목록, 줄 누름 = 그 건물 고르기·카메라. 보기 전용. 플레이 확인 ✅ ([ui](arch/ui.md)) |
| 프로토타입 모듈 | 🟡 (2026-12-17) 기체 칸 `Prototype`, 4종(12000~), 출격마다 −1 → 0이면 사라짐. `MechaBonusController` ([mecha](arch/mecha.md#프로토타입-칸기체-밖-보너스-2026-12-17)) |
| 작업장 | 🟡 (2026-12-17) `Workshop`·`WorkshopState`·`PanelWorkshop`. 모듈 즉시(개인 창고 ↔ 무기, 기체 팔도), 개량 = 시간 작업(개인 창고 무기만, 자리 = 레벨) → 출고함. 미리보기(마우스). 스냅샷에 모듈·개량. 코드 확인 ✅. **손 확인 전** ([production](arch/production.md#작업장--workshop-2026-12-17)) |
| 다듬기 U-1 | 🟡 (2026-12-29) 카메라 맵 클램프 제거 · 건물 이름표 제거 · 적 실루엣 외곽선 끔 · 글자 18/22/28(의뢰창 `PanelPlanetMap` 빼고) · 센터타워·조립기 `World_Block` · 드론 방향 · `Tools/처음부터 시작/되돌리기` · 루팅 창 NRE · 적 잠재움 = 기체 거리 또는 화면 상자(`CameraViewBounds`). 주둔지 고정 맵(`BaseCamp_0`)은 파일만 — 전환 질문 중. **손 확인 전** · 손님 화면은 거리 원만(화면 상자 = 호스트 `Camera.main`) |
| 치트 창 | ✅ (2026-11-30) `Tools > Cheats` — `[Cheat]` 정적 메서드 자동 수집. 시간·기지·아이템·기체(시험 무기 PartBreaker — 부위 1발) ([base](arch/base.md#치트--tools--cheats)) |

## 그 외

| 시스템 | 상태 |
|---|---|
| 활공 중 사망 = 추락 | ✅ (2026-11-25) 조종을 잃고 연기를 끌며 그때 속도로 날아가다 고도 0에서 폭발 → 잔해. `IDeathCrash`(`PlayerMoveController`), 죽음 2단계 `OnDeadEvent` / `OnWreckedEvent`. 연기·폭발은 **임시 코드 파티클**(`DeathCrashFeedback`, 적도 붙음). 나는 적은 드론 때 |
| 잔해 루팅 | ✅ (2026-11-25) `WreckLoot`(적 프리팹 4종 + 드론 2종) → 잔해에 `LootContainer`. 적재함은 게임 쪽이 만들고(자리 = `GameRandom.World`, P-3) 그림 조각이 붙는다. 전리품 표(특수 부품) + 고철 0~2 — 가공재는 안 나온다(2026-12-16). 비지 않으면 남음. **비면 더 열 수 없고, 창을 닫은 뒤 2초 있다 흐려지며 사라짐**(다 꺼내도 창이 안 닫힌다). E 탐색(`PlayerInteractor`, `PartInteractPrompt`) → 루팅 구역. 하나씩 드러남(보는 사람마다), Shift+클릭 빠른 이동, 꽉 차면 깜빡임 ([arch/run](arch/run.md)) |
| 바닥 종류 | 🟡 (M-1, 2026-12-27) `FloorDefSO` 19(Concrete 기본 + 18, 목록 arch) + `Resources/Map/FloorDatabase`(커서 Id). `MapDataSO._floor`(옛 맵 = 전부 0) → `MapGrid.GetFloor` → 칸 텍스처 `_MapCells` + `FloorAtlas`(텍스처 배열·Id 표) → 셰이더 `Gunner/MapTerrain`이 색×노이즈·경계 흐리기(M-2, 바닥끼리 ±0.4칸 계단 경계, 벽·구렁으로 ~0.2칸 파고듦). 판정 없음. 칠하는 도구 없음(M-3 에디터). 값 확인 ✅(OuterRuins 구역 칠해 렌더 픽셀로 경계 줄마다 −0.25~+0.38칸 굽음). 테두리 바닥(F-1, 2026-12-28) `FloorDefSO._borderSheet` 48×32 → 조각 5(`FloorBorder` 사분면 규칙 = 셰이더), 흐리기 없음·남이 안 파고듦, 화면 ✅(임시 시트로 판·구멍·십자·1칸 줄), 테스트 3. F-2(2026-12-28) 19종(새 13, 테두리 5: RivetPanel·Grating·HazardYellow·HazardRed·AngledPanel), 팔레트 19 ✅, 칠한 화면 ✅. **그림 임시**(슬롯 `Floor_*`) ([map](arch/map.md#바닥--floordefso--floordatabaseso-그림만-판정-없음)) |
| 벽 종류 | 🟡 (W-1, 2026-12-27) `WallDefSO` + `Resources/Map/WallDatabase`(기본 외벽 0·약한 벽 1, 커서 2, 판정 = TerrainType 하나 고름). 칸별 벽 Id(`MapDataSO`·`MapGrid`·`MapDocument`, 되돌리기) → 칸 텍스처 B → 셰이더 색·노이즈·그림. `.gmap` v2(`layers.wall`·`walls`, v1 = 기본). 에디터 팔레트·미니맵·상태 줄. 값 확인 ✅(임시 모양 칠해 칸 B·Info 줄·화면, OuterRuins 벽 B 전부 기본). **그림 임시**(슬롯 `Wall_*`) ([map](arch/map.md#벽-종류--walldefso--walldatabaseso-판정은-terraintype)) |
| 맵 파일 | 🟡 (M-3a, 2026-12-27) `.gmap`(JSON + 층 Deflate base64, 판 2) — `MapFile.Read/Write/Save/Load` · `MapFileConvert.ToMap/FromMap`(안정 Id: 아이템 Id·바닥 키·`MapRefCatalogSO` 소대/상자 키) · `MapLibrary`(StreamingAssets/Maps 내장, persistentDataPath/Maps 사용자, `SafeFileName`). `StreamingAssets/Maps/OuterRuins.gmap` 내보냄 — 되읽은 SO가 원본과 칸·표시 전부 같음 ✅. 출격은 아직 SO(전환 M-5). 믿지 못할 입력 상한(적 수·목록·원점·이름·파일 크기, Block→Floor)·원자 저장·저장 경로 꼬리 `_2`. 테스트 `MapFileTests` 22 ([map](arch/map.md#맵-파일--gmap)) |
| 맵 편집 핵심 | 🟡 (M-3b, 2026-12-27) 화면 없음 — `MapDocument`(층 넷: 바닥 byte·지형·광석 사전·표시 사전, 칸 하나 표시 하나) · 붓 1~7(원, 획 = 명령 하나, 끌기 사이 선으로 메움)·선·사각형(채움/테두리)·채우기·채운 사각형(바닥·지형만, 1024² 상한)·스포이트·지우개(`MapPaint.Erase`) · 되돌리기/다시 `MapEditHistory`(칸 diff, 200개·3200만 칸) · 크기 바꾸기(앵커 3×3, 원점 보정, 되돌리기) · 속성 `SetProperties`(되돌리기) · `FromFileData/ToFileData`. 테스트 `MapEditTests` 25 ([map](arch/map.md#맵-편집--mapdocument)) |
| 맵 에디터 화면 | ✅ (M-4, 2026-12-27) 씬 `MapEditorScene`(타이틀 버튼) — 층 탭·도구 7·붓 크기·적 수/보스·데이터 팔레트·격자·카메라(WASD/가운데 끌기/휠)·되돌리기/다시·새 맵/열기/저장(토스트). 그림 = `MapChunkView` 재사용(바뀐 청크만). 표시·광석 임시 도형(`MapEditorMarkers`, 슬롯 `MapMarker_*` 9 그림 대기)·미니맵(클릭 이동). 검사(오류 목록·칸 표시·클릭 이동, 저장은 안 막음)·시험 출격(오류면 막음, 위협 1·저장 없음 → 탈출/파괴/일시정지 "에디터로" = 문서 그대로 복귀) (M-5a). 리뷰 고침: 획 중 갱신·부분 업로드·버리기 두 번·글자 표 (M-4 리뷰). 값 확인 ✅ ([map](arch/map.md#맵-에디터-화면-m-4)) |
| 필드 상자 | 🟡 (B-5; R-2b 주변 스캔 — E 한 번에 반경 4 안 4개까지 창 동시, 탐색 병렬) `FieldCrate` + `LootContainer`(비어도 남음). 맵 파일 `crates` → `MapDataSO.Crates` → `FieldMap.PlaceCrates`(판마다 굴림). 고철 1~3 · 특수 부품 50% · 수리 키트 30%. OuterRuins 4개. 값 확인 ✅(리플렉션: 굴림·열기·제목·비움·새 판 재배치). **그림 임시**(슬롯 `World_FieldCrate`) ([arch/run](arch/run.md#필드-상자--fieldcrate-b-5-2026-12-26)) |
| 죽음 / 새 판 | ✅ `RunController`(Managers). 코어 0 = 비상탈출 → (추락) → 부서진 뒤 3초 뒤 새 판. 남은 잔해 적재함도 치움. 기체·적재물 잃음, 안전 슬롯만 남음. 사망 연출(잔해·흔들림·줌아웃·조준점 끔·`PanelDeathScreen` — 제목·잃은 것·"N초 뒤 주둔지로" 세 줄) ([arch/run](arch/run.md)) |
| 안전 슬롯 | 🟡 `InventoryController.SafeSlot`(1칸). UI `CellSafeSlot` — 기체 구역 오른쪽. **드래그는 눈으로 확인 전** |
| 착지 불가 지역 | 🟡 `NoLandingZone`(콜라이더 모양 판정). 위에서 Space 착륙 막힘, 강제 착륙 = 추락 즉사. 지상: 걸어서는 가장자리에서 멈춤(적도), 미끄러져 들어가면 연료 있으면 자동 활공·없으면 추락. 테스트 영역 하나. 배치는 맵 작업 |
| CameraManager | ✅ |
| CameraFollowEffector | ✅ (플레이어↔조준점 중간, 정조준 줌) |
| 발사 / 피격 / 착륙 화면 흔들림 | ✅ (`WeaponFireCameraShake`, `DamageCameraShake`, `SkidCameraShake`) |
| 손맛 (단계 7-3) | 🟡 맞힘 번쩍임 `HitFlashFeedback`(맞은 부위만, E-1) · 그림자 카메라 회전 따름(`Shadow.LateUpdate`, E-1) · 파괴 멈칫 `HitStopFeedback`(`GameTime` 히트스톱) · 파괴 폭발(임시) · 피해 숫자 `DamageNumbers` · 연발 무기 예고 `_windup`(미사일 0.6). 대시(Shift 짧게, `PlayerMoveController.TryDash`). 값으로 확인, 손 확인 전 ([feedback](arch/feedback.md)) |
| CameraShakeEffector | ✅ (`CameraRig` 아래 `MainCamera`를 흔든다) |
| 아트 슬롯 | 🟡 (2026-12-23) `Assets/02.Sprites/Art/<슬롯>.png` → 자동 들여오기(PPU 16 잠정) + `Resources/ArtSlotTable` 채움 → `ArtSlotSprite`가 교체. 거미 보스 몸·다리·약점·프롤로그·중개인 초상 연결. 건물 외피 9 + 포탑 받침·포신 + 작동 시트(`BuildingWorkAnim`, `IBuildingActivity`) 연결(2026-12-28, 화면 손 확인 전). 목록 = 창 `Tools/Art Slots`(카탈로그 SO, 슬롯 30) ([rendering](arch/rendering.md#아트-슬롯--artslottableso-결정-i)) |
| 두께 셰이더 | 🟡 (2026-11-30) `Gunner/CommonUnit`(HLSL, 셰이더 그래프 대체) — 화면 아래로 옆면. `Unit_Common` 0.15 / `World_Block` 0.4375. 윗면 두께만큼 올림(`_Lift`, V-2a). 건물·광석·필드 상자·중계기·전초기지 본체·착지 보급 상자 정렬 = `StructureSort`(아래 끝, `ApplyFootprint`). 떨어진 아이템·연출은 대역 밖(늘 위). 빔 끝 = `StructureSort.Lifted(LiftOf)`. 한계: `MapChunkView._wallLift` Bind 때만 읽음(재질 값 바꾸면 다시 열기), 올림 샘플링에서 Empty 지형도 벽으로 셈, 내구도 막대는 안 올림. 맵 벽 높이 8px(V-2b, `MapTerrain` `_WallLift` 0.5 + `MapChunkView` 줄 덮개). 시트 스프라이트는 `SpriteExtrusion` ([rendering](arch/rendering.md)) |
| 진영 발광 | 🟡 (E-4, 2026-12-28) CommonUnit Faction Glow(채도·명도로 강조 픽셀, `_Emission` 마스크 우선, 번쩍임 중 빠짐) + `FactionGlow`(유닛 루트, 런타임 재질 복사본, Lit-Default → `Unit_Flat`). 플레이어 시안·적 붉은색, 건물·블록 없음. 재질 값 확인 ✅, 화면 손 확인 전 ([rendering](arch/rendering.md#진영-발광--factionglow--commonunit-faction-glow-e-4-2026-12-28)) |
| 필드 맵 | 🟡 (2026-12-22) 시험 맵 외곽 폐허(`OuterRuins.gmap`, 160×120) — 출격 = 내장 `.gmap`(`SortieMap.BuiltIn`, 지역 `_mapFile`, M-5b), 옛 타일맵 저작 지움. 다음 출격 맵 고르기 = 치트만(UI 없음). 검사(`MapValidator`·`MapIssue`), 청크 그림, 벽 판정(이동·탄·폭발·조준·시야), 적 자리·길 지도(창 113², 큰 맵도 같은 비용), 광석 자리, 필드 미니맵·안개·전체 지도, 약한 벽 드릴 파괴, 설치기(5001)·설치 블록, 맵 치트 7종. 코드 확인 ✅(벽 통과 0, 길 2,091칸 도달, 드릴 1.5초, 블록 적 탄에 부서짐, 적 다 깨워 평균 12.4ms). **손 확인 전, 실제 맵은 사용자** ([map](arch/map.md)) |
| 하이브 경계 | 🟡 (2026-12-29, R-3) `HiveAlert` = 판 시계 11:00. 단계 0~4(2:45마다), 물결 4/6/9/14/20(몰이 75%)·간격 45~25초·살아 있는 상한 8~30. 단계마다 탈출구 닫힘(시드 순서, 마지막은 제한 시간), 30초 전 통신 줄. 4:00 보스 투하(맵 넓이 1~3, 20초 전 예고·빨간 화살표). 보스 처치 → 비상 신호기(7015) → 닫힌 탈출구 다시 열기. 제한 시간 뒤 전부 추적. 게스트는 호스트 시계(ProgressWire h·b). 외곽 폐허 고정 보스 지움. HUD "경계 2/4 · 5:30 · 탈출 1/2". 코드 확인 ✅(리플렉션: 물결·닫힘·투하·열쇠·다시 열기). 테스트 8. **손 확인 전** ([map](arch/map.md#하이브-경계--hivealert)) |
| 지역 · 위협 · 행성 지도 | 🟡 (2026-12-22) 지역 6(열림 1), 위협 1~3 시간 주기(적 수·체력 +25%/등급·피해 +10%·개량·부품 등급), 탐사 기록 저장(안개가 판을 넘어 남음), 행성 지도 창(로우폴리 구체·지역 윤곽·미리보기·목적지). 코드 확인 ✅(위협 3 적 체력 135/90·피해 7.2/6·개량 4, 탐사 935/19200 저장). **손 확인 전** ([region](arch/region.md)) |
| 의뢰 · 평판 | 🟡 (2026-12-22) 의뢰 13(메인 사슬 3·분기 묶음 2쌍·잡다한 것 5·첫 회수 13 — 안내 출격 단계가 자동 수락), 동시 3, 목표 5종(탐사·처치율·거점·통신 지점·뒤지기 R-1, 잡일 탐사는 그 판에 훑은 ‰ — 10-3, `FieldRunScan`, 판 끝에 0), 익명, 평판 ±100, 보상 저장고로, 행성 지도 의뢰 탭, 결과 화면. 코드 확인 ✅(탐사·통신 의뢰 필드 완료, 분기 평판 +15/−10, 결과 표시), 테스트 6. **손 확인 전** ([contract](arch/contract.md)) |
| 출격 지원 | 🟡 (2026-12-22) 보급 투하·지원 포격, 칸 2, 출격 때 기지 창고에서 값·안 쓰면 환불, 컨소 평판 할인 ≤20%, 행성 지도 지원 탭, 필드 기지 통신 창(C, 멈춤 없음). 코드 확인 ✅, 테스트 3. **손 확인 전** ([support](arch/support.md)) |
| 대형 프로젝트 · 위협 4~5 | 🟡 (2026-12-22) 전진 게이트 4단계(위협 상한 +1·용광로 지대 좌표·+1·네스트 심층 좌표), 게으른 완료, 저장, 행성 지도 게이트 탭, 잠긴 지역 문구. 코드 확인 ✅(착공 지불·단계 끝·상한 +1·지역 2 좌표), 테스트 4. **손 확인 전** ([project](arch/project.md)) |
| 이펙트 / 사운드 재생 | ✅ 구조 + 이펙트 4종 (`WeaponFeedback` 총구 화염, `HitFeedback` 몸체·실드 피격, `SkidFeedback` 긁힘). 소리 에셋 없음. 게임 로직 직접 재생 없음(P-2 — 보스·건물·전초기지·지원·카메라 스냅도 이벤트 + 피드백) ([arch/feedback](arch/feedback.md)) |
| 오디오 믹서 | ⬜ (`Master / BGM / SFX / UI`. `SoundManager._defaultGroup`에 SFX를 넣으면 된다) |
| 블럭 파괴·설치 | ⬜ |
| 멀티플레이 | 🟡 (D-7c, 2026-12-28) 패키지 NGO 2.14.0 · Multiplayer Services 2.6.0 · Multiplayer Play Mode 2.0.2. `NetSession`(정적) 호스트(Relay 할당 3 + 참가 코드)·참가·끊기, 최대 4, UGS 익명 로그인(가상 플레이어 = 경로별 프로필), `NetworkManager`는 호스트·참가 때 만들고 끊으면 없앰 — 혼자 하기 무관. 디버그 판 `HudNetDebug`(주둔지, 에디터·개발 빌드, F8). 값 확인 ✅(호스트 → 코드·1/4명, 끊기 → NM 사라짐, 틀린 코드 → "참가 코드가 없거나 만료됨"). D-2: 입력 = 조종권마다 `PlayerInput` 사본(로컬만 장치) · 개인 프로필 `ProfileSnapshot` — 게스트 참가 때 호스트로(`NetProfileTransport`), 호스트가 바꾼 것(1초 JSON 비교) 돌려줘 게스트 자기 파일 개인 부분만 끼움(3초 모음, prev = 참가 전), 나가면 늘 끼우고 되읽기(필드면 귀환 때), 수리 중 기체는 집에. 값 확인 ✅(사본·원격 프로필·파일 끼우기·prev 유지·나감 → 다음 프레임 되읽기·끄는 중 씬 안 엶), 테스트 `ProfileTests`. D-3: 주둔지 비춤 — 호스트 기지 통째 스냅샷(`NetBaseTransport`, 1초·바뀔 때, 10초 keep-alive), 게스트 `BaseAuthority.IsMirror`(타이머·정산·자동 계획·습격 안 돎, 기지 창고 읽기만), 시계 `WorldClock.FollowHost`. 기지 조작 = `BaseCommands`(20값, 게스트 → 호스트가 그 게스트 지갑으로 실행 → Reply, 취소·꺼내기는 주인만, 게스트 로컬 기지 창고 입출 = Deposit·Pay). 게스트 프로필 = 호스트 사본 정본, 판 번호 Update/Edit, 개인 창고·지원 선택 런타임 적용. 게스트 수리 막음. 값 확인 ✅(혼자: 짓기·회전·제거 명령 경로, NM 없음 / 게스트 흉내: 자기 캡처 비춤 = 같은 JSON, 끊긴 명령 = 거절·상태 불변), 테스트 `MirrorTests`·`BaseCommandTests`·`ProfileTests`(정규 JSON·고침 받기 조건). D-4: 기체 — NetworkObject 아님, `NetMechaTransport`(`gunner.mecha`: 자세 0.1초·조립 판·요청·피해 넘김) + 남의 기체 = `NetMechaView`(같은 조립 경로로 세움, 보간, 이동·조준·탑승·체력·과열 표시) · 체력 주인 값, 호스트에서 맞은 것은 주인에게 · `Player.IsRemoteView`로 저장·탑승·수리·조립·보급 등에서 뺌 · 게스트 계약 완료 → 호스트 `ContractComplete`(20). 값 확인 ✅(혼자: 비춤 0·기체 6 / 호스트: 기체 6 등록, 가짜 게스트 조립·자세 → 비춤 세움, 피해 무시, 3초 뒤 지움, 끊기 → 0). D-5: 사격 — 주인이 쏘고 `FireWire`(6)로 보냄, 판정은 호스트 하나(게스트 발 = 호스트 비춤 무기 `FireRemote`), 남·게스트 자기 탄 = `visualOnly`(이펙터·블럭 피해 없음), 산탄 = `ShotRandom` 시드(주인·기체·칸·발 번호), 열 = 주인 값 표시만, 사람끼리 오사 없음(`Player.SamePerson`). 값 확인 ✅(혼자: NetShots 없음·탄 진짜 / 호스트: 시드 일치·탄 진짜 / 보이기만 발 5알갱이 VisualOnly, 풀 복귀 리셋), 테스트 `ShotTests`. D-6: 적·월드 — `NetWorldTransport`(`gunner.world`): AI 호스트만, 게스트 = `NetEnemyView`(Spawn·정수 자세 0.1초·명단·보간, AI·피해 없음), 맞음 연출 Hits, 적 사격 보이기만, 습격 적이 게스트 기체도 노림 · 전리품 호스트 권한(적재함·바닥 거울, 줍기·떨굼·칸 편집 명령, 한 번에 한 사람) · 시드 호스트 → 게스트 SeedOverride, 게스트 판 리셋 안 함 · 기지 블럭 이벤트 0.25초 스냅샷. 값 확인 ✅(혼자: Net 훅 null·적 5 / 게스트 흉내: 비춤 AI 꺼짐·자세·맞음 1회·부서짐에 전리품 없음 / 호스트 CaptureLoot 적재함·바닥 → 거울 IsMirror·칸 같음·Drop 안 냄), 테스트 `NetWorldWireTests`. D-7a: 같이 출격 — 판 자리 `PlaceWire`(32, 주둔지/필드 시드·지역·위협), 게스트 출격 = 호스트가 필드면 그 지역·위협·시드(`RunSession.NextSeed`)로 합류, 합류 게스트는 상자·적 안 만듦(호스트 거울), 기체·사격·적·전리품 선이 같은 판끼리(필드 포함), 필드 씬 MechaSpawner. 값 확인 ✅(혼자 필드: 상자 4·적·합류 아님 / 호스트 흉내: 필드 자리·같은 시드 게스트만 HostSharesWith / 합류 흉내: 지역·위협·시드, 상자 없음, 주둔지 열림에 풂). 리뷰 고침: 호스트 스포너 거리 = 같은 판 게스트 기체 포함, 합류 게스트 스포너·의뢰 적 목표 멈춤, 합류 중 새 판·끊김 = ClearJoin. D-7b: 죽음·탈출 — 개인 죽음·각자 탈출은 로컬 그대로(남의 것 영향 없음), 합류 판이 끝나면(호스트 자리 ≠ 합류 판 / 끊김) `JoinLostNote` → `RunController.TickJoinLost` 탈출 + 결과 까닭 줄, 끊겨 다시 읽어도 결과 남김(개체 번호 뗌). 값 확인 ✅(혼자 필드 흉내: 같은 자리 = 노트 없음, 다른 시드 = 노트 → 탈출·결과 Note·짐 3칸 / 끊김 = lostField 노트, 죽는 중이면 죽음대로·노트 풂). D-7c: 필드 빈 곳 — 필드 블럭 차이(Blocks 33, 같은 판 되면 전체 + 바뀐 칸, 게스트 드릴·설치기 → 호스트) · 늦은 합류 적 지금 장착·상태이상·보스 상태 · 보스 페이즈·부위·주저앉음 Boss(12) · 합류 의뢰 처치 비율·거점 = 호스트 Progress(34). 값 확인 ✅(혼자 필드: 전체 차이 0 → 놓기 6 int → 빈 전체 = 되돌림, HostKillPermille -1 / 보스 비춤 흉내: ApplyRemote 페이즈·부위 비트·주저앉음 걸고 풂), 테스트 `MapTests.BlockDiff_*`·`NetWorldWireTests.BossAndProgress_RoundTrip`. 리뷰 고침: 게스트 칸 검사·메아리 없음·드릴 재료 호스트 판정(Dig 35) · 늦은 부위 조용히. D-7c3: 필드 광석 남은 양 호스트 정본(Nodes 36·Mine 37, `.Ore.cs`). 게스트 수리·게스트 몫 건물 아직. **창 둘 참가·비춤·게스트 조작·서로 기체·사격·적·전리품·같이 출격 손 확인 전** ([net](arch/net.md)) |
