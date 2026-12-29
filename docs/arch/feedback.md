# 피드백 — 이펙트·사운드 재생

전투 로직은 이벤트만 쏘고, 이펙트·소리는 그 이벤트를 듣는 쪽이 재생합니다 ([RULES](../RULES.md#멀티플레이-대비) — 시뮬레이션과 표현 분리).
계획과 남은 단계는 [MILESTONE M3](../MILESTONE.md#m3--손맛)에 있습니다.

## 진입점은 둘

```
EffectPlayer.Play(PoolType, position, direction 또는 angle, follow) → EffectHandle
SoundManager.Play(SoundDataSO, position, follow)                   → SoundHandle
```

`direction`은 **이펙트가 뿜어져야 할 월드 방향**입니다. 아트가 어느 축으로 만들어졌는지는 호출하는 쪽이 몰라도 됩니다.

**둘 다 위치·방향·데이터만 받습니다. 누가 냈는지는 모릅니다.** 멀티에서 이벤트를 받은 쪽이 각자 로컬에서 같은 함수를 부르게 하려는 것입니다.

**무엇을 재생할지는 데이터가 정합니다.** 무기·탄·코어 SO가 이펙트(`PoolType`)와 소리(`SoundDataSO`)를 각각 들고 있습니다. 둘을 하나로 묶는 큐(Cue) SO는 **아직 만들지 않습니다** — 같은 조합이 반복되면 그때 올립니다.

`PoolType.None` / `null` 데이터는 "없음"입니다. 호출하는 쪽에서 검사하지 않아도 됩니다.

## 핸들

루프 이펙트·소리(부스터, 활공, 과열 경보)는 끝을 알아야 합니다. `Play`가 돌려주는 핸들로 `Stop()`합니다.

- **소유자의 `Dispose`/`OnDespawn`에서 반드시 `Stop()`.** 빠뜨리면 루프가 남습니다
- 핸들은 `(대상, SpawnVersion)` 쌍입니다. 대상이 풀로 돌아가 **다른 곳에서 다시 꺼내졌으면 무효**가 되어 남의 것을 끄지 않습니다
- 걸러진 재생(상한·간격·거리)은 무효 핸들을 줍니다. 무효 핸들의 `Stop()`은 아무것도 하지 않습니다

## 이펙트 — `ParticleEffect`

| 항목 | 내용 |
|---|---|
| 구조 | 루트는 빈 Transform이어도 된다. 자식 `ParticleSystem`을 전부 모아 한꺼번에 재생·정지한다 |
| 방향 | **이펙트 아트는 +Y가 발산 방향**(`_artForwardAngle` = 90). 투사체·파츠(+X)와 다르다 — 보정은 `ParticleEffect.SetAngle`에서 한 번 |
| 반납 | 방출이 끝난 뒤 살아있는 파티클이 0이면 스스로 `Release()`. 방출 끝 = 버스트만 있으면 **마지막 버스트 시각**, Rate over Time이 있으면 Duration 또는 `Stop()`. 아트의 Duration(기본 5초)을 줄이지 않아도 버스트형은 바로 돌아간다 |
| 첫 프레임 | 재생을 건 프레임엔 시뮬레이션이 아직 안 돌아 0개일 수 있다. 2프레임째부터 센다 |
| 루프 | 끝이 없으니 `EffectBase._lifetime` 안전장치를 걸지 않는다. 핸들로 `Stop()` → 방출만 멈추고 남은 파티클이 사라지면 반납 |
| 루프가 아닌 것 | `_lifetime`이 상한(기본 3초, 긁힘은 8초). 설정 실수로 안 끝나도 풀이 마르지 않는다 |
| 재생 시점 | `Awake`에서 모든 시스템의 `playOnAwake`를 끄고 `stopAction`을 None으로. **위치를 잡은 뒤** `EffectPlayer`가 `Begin`한다 |
| 따라가기 | `follow`를 **부모로 붙이지 않는다.** `LateUpdate`에서 위치만 맞춘다(회전은 안 따라간다). 대상이 꺼지면 그 자리에서 방출을 멈춘다 |
| 정렬 | `ParticleSystemRenderer`의 Sorting Layer를 프리팹에서 지정. 기본값이면 스프라이트 뒤로 숨는다 |
| 등록 | 이펙트 프리팹 하나 = `PoolType` 하나. Pool Manager 창의 `Effect` 그룹에 넣고 Generate Enum, 프리셋에 추가 |

### 등록된 이펙트

| PoolType | 쓰는 곳 | 방향 |
|---|---|---|
| `FX_DefaultHit` | `HitFeedback` 몸체 | 공격이 온 쪽(공격 방향의 반대) |
| `FX_ShieldHit` | `HitFeedback` 실드 | 실드 외곽의 바깥 법선 |
| `FX_GunFire_1` | `WeaponFeedback` 발사 | 탄이 나가는 방향. 총구를 따라간다 |
| `FX_GroundScratch` | `SkidFeedback` | 진행 방향의 반대. 발밑을 따라가며 계속 뿜는다 |

## 공유 방출기 — `MiningParticles` (채굴)

풀 이펙트(`ParticleEffect`) 대신 **종류별 ParticleSystem 하나 + `Emit(EmitParams)`** — 건물 수와 무관하게 그리기 한 번, 할당 없음. 많은 건물이 계속 뿜는 연출은 이 방식.

| | |
|---|---|
| 프리팹 | `Resources/World/MiningParticles` — 자식 `Dust`(FX_Add, 알파)·`Chunk`(FX_Add_Opaque). 월드 공간, 방출·모양 모듈 끔, Effect_Front 3(빔 4 아래) |
| 생성 | 하나(플레이어별 아님), DDOL. `AutoMiner.OnEnabledEvent` 또는 첫 `BaseState.OnNodeChangedEvent`에서 지연 생성. 씬 내릴 때 `Clear` |
| 먼지 | `Update`가 `AutoMiner.Active` 돌며 `BeamTarget` 있는 것만 `_dustInterval`(0.3초)마다 — 블록 가장자리 → 채굴기 쪽 ±40°. 색 = 광석 색 35% 흰쪽 |
| 조각 | `OnNodeChangedEvent`(호스트 거둠·손님 미러 둘 다) → 블록 자리 사방 5개(다 캤으면 10). `s_lastRemaining`(블록별 마지막 값)보다 **줄었을 때만** — 처음 보는 블록 기준 = 씬 블록 `Remaining`(핸들러가 BeforeSceneLoad라 블록 갱신보다 먼저), 손님이면 기준만 적음(첫 스냅숏 폭발 방지). 새 판 리셋(늘어남) 무시. 씬 내릴 때 비움 |
| 시간 | 게임 시간(`Time.time`) — 파티클이 Scaled 시뮬레이션이라 timeScale 0이면 안 쏜다(쌓임 방지). 공사 멈춤 `IsWorkPaused`는 채굴기와 무관 |
| 거름 | 화면 상자(`CameraViewBounds` + 2) 밖 안 쏨. 1초 창에 Emit 호출 30번 상한(넘치면 버림, 시작 채굴기 돌림) |
| 정적 | `s_instance`·`s_missing` SubsystemRegistration 리셋. 구독은 BeforeSceneLoad(`SceneManager.sceneUnloaded`는 빼고 건다 — 도메인 리로드 꺼짐) |
| 확인용 | `Emitted`·`SkippedOffscreen`·`SkippedCap`·`EmitsInWindow`·`LiveParticles` |

## 사운드 — `SoundPlayer` 풀

**풀은 `SoundPlayer` 하나뿐입니다.** 소리마다 프리팹을 만들지 않고, 클립은 재생할 때 넣습니다. `SoundPlayer`를 직접 꺼내지 말고 `SoundManager.Play`를 쓰세요 — 동시 재생 수를 거기서 셉니다.

`SoundManager`는 데이터별로 **지금 몇 개가 울리는지와 마지막 재생 시각**만 듭니다. 플레이어별 상태가 없어서 싱글턴이어도 RULES에 걸리지 않습니다. 씬의 `Managers/SoundManager`에 있습니다.

| 거르기 | 동작 |
|---|---|
| 최소 간격 `_minInterval` | 같은 데이터를 이 간격 안에 다시 틀면 버린다. 산탄이 한 프레임에 여러 발 맞을 때의 겹침 |
| 동시 재생 상한 `_maxConcurrent` | 넘치면 가장 오래된 것을 끊고 튼다(`_stealOldest`). 끄면 새 것을 버린다 |
| 들리는 거리 `_audibleRange` | 귀에서 이 거리 밖이면 **재생하지 않는다.** 루프는 거르지 않는다 — 다가오면 들려야 한다 |

### 들리는 거리는 소리의 크기다

화면 밖 소리도 들립니다. 대신 거리에 따라 줄어듭니다 (`AudioRolloffMode.Linear`).

- `_fullVolumeRange`까지는 최대 볼륨, `_audibleRange`에서 0
- **큰 소리(폭발·대구경)는 `_audibleRange`를 넓게, 작은 소리(빈 탄창)는 좁게** 잡습니다. 화면 밖 위협을 소리로 알 수 있는지는 이 값으로 정해집니다
- 도플러는 끕니다. 탑다운에서 의미가 없고 빠른 투사체에서 피치가 튑니다

### 귀는 기체에 있다 — `AudioListenerFollow`

카메라는 조준점 쪽으로 치우쳐 있어서 거기서 들으면 좌우가 어긋납니다. 귀는 **내 기체 위치**를 따라갑니다.

- **기체의 자식으로 두지 않습니다.** 기체가 돌면 귀도 돌아 좌우가 뒤집힙니다. 회전은 항상 고정입니다
- 기체 위 `-Z`로 `_height`(4)만큼 띄웁니다. 같은 평면이면 바로 옆의 소리(내 총구)가 한쪽 귀로 쏠립니다. 그래서 `_fullVolumeRange` 기본값(5)이 이보다 큽니다
- 메인 카메라의 `AudioListener`는 꺼져 있습니다. 둘이면 유니티가 경고합니다
- 멀티에서는 로컬 플레이어를 `SetTarget`으로 넣어 줍니다

### 믹서 — 아직 없음

`SoundDataSO._mixerGroup` → 비어 있으면 `SoundManager._defaultGroup` → 그것도 비면 믹서를 거치지 않습니다. 믹서 에셋(`Master / BGM / SFX / UI`)은 아직 만들지 않았습니다 ([STATUS](../STATUS.md#그-외)).

## 연출의 난수

피치 흔들기·클립 고르기는 `UnityEngine.Random`을 씁니다. 판정이 아니라서 시드 기반일 필요가 없고, `GameRandom`에 섞으면 호출 순서가 달라져 판정 재현이 깨집니다 ([RULES](../RULES.md#멀티플레이-대비) 예외).

## 피드백 컴포넌트

**그 이벤트를 쏘는 것과 같은 프리팹에 붙입니다.** 적도 같은 경로를 쓰므로 적·플레이어 구분이 없습니다.

의존 방향: **피드백 컴포넌트 → 이벤트를 쏘는 쪽**, **피드백 컴포넌트 → `EffectPlayer`/`SoundManager`**. 무기·`Health`·이동은 피드백을 모릅니다.

| 컴포넌트 | 어디에 | 듣는 이벤트 | 하는 일 |
|---|---|---|---|
| `WeaponFeedback` | 무기 프리팹(`PlayerRangedWeapon`과 같은 오브젝트) | `OnFiredEvent`, `OnDryFireEvent` | 총구 화염(총구를 따라감), 발사음, 빈 격발음 |
| `HitFeedback` | 유닛 루트(`Health`와 같은 오브젝트) | `Health.OnDamagedEvent` | 몸체/실드 피격 이펙트·소리 |
| `SkidFeedback` | 플레이어 루트(`PlayerMoveController`와 같은 오브젝트) | `OnSkidStartedEvent` + 매 프레임 `IsSkidding` | 바닥 긁힘. 한 번 켜서 발밑을 따라가고, 끝나면 `Stop` |
| `GlideFeedback` | 플레이어 루트 | `OnMoveModeChangedEvent` + 매 프레임 `Altitude` | 몸체 띄우기·그림자·정렬, 이륙·착륙·활공 루프 이펙트·소리(에셋 칸은 비어 있음). [input](input.md#고도--몸체를-띄운다) |
| `UnitHoverFeedback` | 나는 적 | 매 프레임 `Altitude` | 몸 띄우기(`ViewAxis.Up`)·그림자 크기. `_airSorting`이면 `_sortingTarget`에 SortingGroup(Unit 50), 고도 5% 넘을 때만 켬(공중 > 지상, 닿으면 원래 순서). 선회자 켬(E-2) |
| `WingFlightFeedback` | 선회자 | `WingFlight.OnFlightChangedEvent` + 매 프레임 | `_body`(Head/Visual) 잃은 날개 쪽으로 0.15 밀림·기울기, 찌그러짐 0.9, 흔들림 5° 1.6Hz(추락 ×3, 위상 `Random.value` 화면용). 부서진 날개 밑 파티클 멈춤 |
| `UnitWeaponFeedback` | 단일 기체 무기의 소켓(`LineRenderer`와 같이) | `UnitWeapon.OnPhaseChangedEvent` / `OnFiredEvent` | 정밀 사격 조준선 — 노림: 가늘게 점점 진하게, 포탑 따라 돎 / 고정: 굵게 깜빡임. 총구 이펙트·발사음. 노림·고정 소리 칸 비어 있음 |
| `UnitRangeIndicator` | 단일 기체 `Root/RangeIndicator` | `EnemyAIController.CurrentState`(공격이면 진하게), `Health.OnDeadEvent` | 공격 범위. 지상 실선+채움 / 공중 띄운 점선. [enemy](enemy.md#단일-기체) |
| `ShieldFeedback` | 실드 프리팹(`UnitShield`, `ShieldHitArea`와 같은 오브젝트) | `OnShieldBrokenEvent` / `OnShieldChangedEvent`(0 → 0 초과) | 깨질 때 — 그림은 `ShieldHitArea`가 즉시 끄므로 **복제본**(재사용)을 번쩍이며 키우고 흩어지게. 돌아올 때 — 원본을 작게 시작해 넘쳤다 돌아오게. 죽어서 0이 된 건 깨짐이 아니다(이벤트 없음). 화면 흔들림은 `ShieldBreakCameraShake`(플레이어만, 부위파괴보다 약하게). 이펙트·소리 칸은 비어 있음 |
| `HostileLook` | 적 프리팹 루트(모든 `Enemy`) | Start 한 번 | 그림자 그림 복사 = `HostileRim`(그림자 자식, order −1). 색·크기 = 역할(`UnitDataSO.Role`, 소대 대장은 `EnemySquad` 생성자가 `SetRole(Elite)`)로 `EnemyRoleLookSO`(Resources/`EnemyRoleLookTable`, `_enabled`로 끔) — 표에 없거나 None이면 기본 ×1.25 빨강(0.55) · `ShieldHitArea` 그림을 적 실드 색(주황빨강)으로 · `PartShield.SetTint`(다시 깔아도 유지, Start 뒤 붙는 것은 `Enemy.ApplyPartShields`가 `TintPartShield`). 다듬기 1 |
| `DashAfterimage` | `PlayerMecha` 루트 | `OnDashEvent` | 0.05초 간격 3장 스냅샷(월드, 재사용), 0.25초 페이드. 씬 넘어가 사라진 고스트는 버림 |
| `PartBreakFeedback` | 유닛 루트(`MechaPartHealth`와 같은 오브젝트) | `OnPartDestroyedEvent` | 부서진 부위의 스프라이트를 어둡게 복제해 날려 보내고(`PartDebris.Create` — 판 잔해 부모 `RunDebris` 밑, 새 판 `PartDebris.ClearRun` — 적재함에 붙은 것(`AnchorTo` = 적재함 밑으로 옮김)은 안 지움, 적재함과 같이 감. 풀링 안 함. 복사 거름 `IsBodyPiece`) 원본은 숨긴다(파츠는 슬롯에서 빠진다). 잔해 적재함은 안 만든다 — 게임 쪽 `PartWreckLoot`/`WreckLoot`가 만든 것을 `TryTakeSpawned`(게임이 먼저) 또는 `OnSpawnedEvent`(연출이 먼저)로 받아 조각을 `PartDebris.AnchorTo`(P-3, [run](run.md#잔해-적재함--lootcontainer-2026-11-25)). 화면 흔들림은 카메라 쪽 `PartBreakCameraShake`(플레이어만). 폭발 `_breakEffect`/`_wreckEffect` = `FX_Explosion_Small`(임시). static `OnAnyBrokenEvent(pos, isWreck)` → `HitStopFeedback` |
| `HitFlashFeedback` | 유닛 루트(`Health`와 같이) | `Health.OnDamagedEvent`(armorDamage > 0) | 0.06초(실시간) 밝게. **맞은 부위만**(E-1): `bossPart.Visuals` 있으면 그것만 / 없으면 자식 SR 중 BossPart 밑 제외 + `SlotOf(r)`(가장 가까운 `MechaSocket` 슬롯, 없으면 Core) == `hitPart`(None→Core). `hasHitPoint` false(DoT) = 전부. 그림자·`ShieldHitArea` 제외. 겹친 타격은 더해 켬. 렌더러→(슬롯, 부위인가) 캐시 — 무효화 = `MechaAssembler.OnAssembledEvent`·`OnPartBrokenEvent`·지워진 렌더러 재질이 `Gunner/CommonUnit`이면 MPB `_HitBlinkLevel` 0.55, 아니면(대부분 Sprite-Lit-Default) `M_HitFlash`(CommonUnit, 두께 0, Level 0.55)로 교체. 교체 중 원래 재질은 static `OriginalMaterial(r)` — `PartBreakFeedback.CopyInto`가 씀(안 쓰면 잔해가 흰 채로 남았다). `ApplyHitBlink` = 색 쪽 lerp(예전 Negation 아님) |
| `HitStopFeedback` | 자동 생성 `[HitStop]` | `PartBreakFeedback.OnAnyBrokenEvent` | 카메라 22 안의 파괴만 — `GameTime.RequestHitStop/ReleaseHitStop`(×0.15). 부위 0.035 / 격파 0.05, unscaled. 멈칫 중 파괴는 연장 안 함, 끝난 뒤 0.35초 쿨(연사로 줄줄이 부술 때 끊김 방지). 협동 중엔 `NetSession.SetState`가 `GameTime.SetPauseAllowed(!IsOnline)` → 멈칫·일시정지 둘 다 안 걸림(호스트 timeScale이 시뮬 끌지 않게) |
| `KillFeedback` | 자동 생성 `[KillFeedback]` (R-2) | `Enemy.OnAnyDeadEvent` · 로컬 기체 `Agent.OnKillEvent`(Update에서 `PlayerPilot.LocalMecha` 바뀌면 다시 붙음) | 카메라 26 안 적 죽음 → `FX_Explosion_Small` + `HitStopFeedback.Request`(몰이 0.03 / 최대 체력 100 이상 0.05, 부위 파괴와 멈칫·쿨 공유) + 몸 그림(가장 큰 SR, `GetComponentInParent<Shadow>` 밑 제외 — HostileRim도 Shadow 밑, 사거리 고리는 MeshRenderer) ×0.32 어두운 복사 4(무거우면 6)을 `PartDebris`로 사방(속도 5~9, 0.55~0.85초). 연속 처치 `Streak`(3초 창) → static `OnStreakEvent(int)`, 창 끝나면 0. 게스트는 적이 비춤이라 `OnAnyDeadEvent` 안 옴 → 연출·연속 없음(넷 단계). 조각 풀링 안 함(처치마다 GO 4~6 생성, 0.85초 뒤 Destroy) |
| `DamageNumbers` | 자동 생성 `[DamageNumbers]` | static `Health.OnAnyDamagedEvent` | 월드 TMP 풀 48. 0.7초 0.9 떠오름, 크기 4.5. 색: 보통 흰 / 치명 노랑 / 초치명 주황 / 실드만 하늘 / 로컬 기체 빨강. 오프셋은 카운터 순환(난수 없음) |
| `BossFeedback` | 보스 유닛 루트(보스 3종). `BossController`·`BossBarrage`는 유닛 아래 `GetComponentInChildren`으로 찾음(없으면 경고) | `BossController.OnPartBrokenEvent(part, at)`, `BossBarrage.OnLaunchedEvent(at, dir)`/`OnShellImpactEvent`, 매 프레임 `Parts[i].IsBroken` | 부위 폭발 `FX_Explosion_Small`(보스 중심 → 바깥), 부서진 부위 연기(`_smokeEffect` None, 0.6초, 부위별 타이머), 포신 섬광(None)·착탄 `FX_Explosion_Small`. 값은 P-2 전 프리팹 값과 대조 ✅ — 부위 연기 전 부위 None·0.6(부위별 차이 없음). P-2 |
| `SupportFeedback` | `SupportStrike`·`SupplyCrate` 프리팹 루트 | `SupportStrike.OnShellImpactEvent(at)` / `SupplyCrate.OnLandedEvent(at)` | 이펙트+소리 한 칸씩. 포격 `FX_Explosion_Small`·소리 없음, 보급 None. P-2 |
| `StructureHitFeedback` | 건물·전초기지 몸(`StructureBody.Build`가 AddComponent — 프리팹 없음) | `Health.OnDamagedEvent` | `FX_DefaultHit` — 튕김이면 반사, 아니면 공격 온 쪽. P-2 |
| `OutpostFeedback` | `OutpostBody.prefab` 루트(`OutpostSite` 아래 생성) | 부모 `OutpostSite.OnDestroyedEvent(center)` | `FX_Explosion_Small`. 한 번 터뜨리고 구독 끊음(본체 = 잔해로 남음, 재건 시 새 본체가 구독). P-2 |

카메라 순간이동 — `Player.OnTeleportedEvent`(`NotifyTeleported`, 부르는 곳 `RunController.RespawnPlayer` 끝·`FieldMap.Teleport`) → `CameraFollowEffector`가 `Bind`에서 구독·`Unbind`에서 해제 → `SnapToTarget`. 따라가는 기체 것만 = 내 화면만. P-2

**피격은 맞는 쪽에서 냅니다.** 투사체 쪽(`ProjectileFeedback`)이 아닌 이유 — 실드에 맞았는지 몸체에 맞았는지는 맞는 쪽만 압니다. 근접·폭발도 같은 이벤트로 옵니다. 투사체 자체의 연출(사거리 끝 소멸, 폭발)은 나중에 `ProjectileFeedback`으로.

**실드 피격 위치** — 판정은 몸체 콜라이더 그대로입니다. 맞은 지점에서 공격이 온 쪽으로 되짚어 **실드 원과 만나는 점**으로 옮겨서 터뜨립니다. 반지름은 `HitFeedback._shieldRadius`, 0이면 `_shieldCenter`(플레이어의 `Shield`) 아래 SpriteRenderer 크기로 잽니다. 실드 그림이 없는 유닛(`Enemy_Test`)은 맞은 지점에서 그대로 터집니다.

> **실드 원이 판정입니다** (2026-11-17, [mecha](mecha.md#실드)). 실드가 있으면 원에 먼저 맞으므로 맞은 지점이 이미 외곽 근처입니다. 위 되짚기는 원이 없는 경로(근접 캐스터가 안쪽에서 걸린 경우 등)의 보정으로 남습니다.

**빠뜨리면 조용히 안 나옵니다.** 무기 프리팹은 Part Forge가 만들지 않으므로(코어·추진체만) 손으로 붙여야 합니다. 지금 붙은 곳: `Part_Weapon_Scatter`, `PlayerWeapon_Scatter`, `PlayerWeapon_IronSpear`, `Enemy_Test`, `TestEnemy`, 씬의 `Player`.

카메라 흔들림은 예외로 카메라 쪽에 남습니다. 내 화면만 흔들려야 하므로 플레이어만 구독하는 게 맞습니다.

## 테스트 에셋

재생 구조 검증용입니다. 실제 소리가 들어오면 지웁니다. (테스트 이펙트 `FX_Test_Burst`는 지웠습니다 — `PoolType` 4번은 재사용하지 않습니다.)

- `06.Audio/SFX/SFX_Test_Beep.wav`, `08.SO/Sound/Sound_Test_Beep`
