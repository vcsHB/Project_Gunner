# 대형 프로젝트 (단계 6-3)

기지 공용, 단계별로 짓는 큰 건설. 단계마다 효과(위협 상한·지역 열기). 지금 하나 — 전진 게이트.

## 데이터

| 것 | 메모 |
|---|---|
| `ProjectDataSO` | `Resources/Project/Project_*.asset`. `_id`(재사용 금지) · 이름·설명 · `_stages`(`ProjectStage {displayName, description, cost, seconds, effect, value}`). 로컬 키 `project.{id}.name/desc/stage{n}` |
| `ProjectEffectType` | None0 · ThreatCap1(value = 상한 +n) · RevealRegion2(value = 지역 Id) · FinalRegion3(value = 지역 Id, 최종). enum 값 저장 안 됨, 그래도 재사용 금지 |
| 전진 게이트 (Id 1) | 1 신호 증폭기 ThreatCap+1 · 2 용광로 지대 좌표 Reveal 2 · 3 궤도 중계망 ThreatCap+1 · 4 네스트 심층 좌표 Final 6. 비용 강철·회로·티타늄·금·우라늄, 20분·40분·90분·3시간 |

## 상태 (`BaseState.Projects`, 저장됨)

- `ProjectState { List<ProjectRecord> records }` · `ProjectRecord {projectId, stage(끝난 단계 수), building, startMs, endMs}`
- `Settle(nowMs)` — 끝 시각 지난 짓기를 끝냄(게으른 완료, `WorldClock`). `Begin(id, stageCount, seconds, now)` — 마지막 넘기 금지·짓는 중 금지
- `SumEffect(all, type)` · `Reveals(all, regionId)` — **끝난 단계만**
- `IsGated(all, regionId)` — 어느 프로젝트 효과가 가리키는 지역 = 그 단계 끝나기 전까지 못 감
- 스냅샷 `projects` — 개발 스냅샷만 start/endMs 밈(`shiftTime`). 정식 저장은 안 밈 = 꺼진 동안 흐름

## `ProjectService` (정적)

- `All`·`Find`·`State` · `Settle()` → 끝나면 토스트 `project.done`
- `ThreatCapBonus` → `RegionThreat.Of(region, now)` 상한 = `region.MaxThreat + bonus`(최대 5)
- `IsReachable(regionId)` = 안 막혔거나 연 단계 끝남 · `IsRevealed`
- `RegionDataSO.IsOpen = HasMap && IsReachable` — 좌표만 열고 맵 없는 지역은 출격 불가("지형 자료 없음")
- `BlockReason(data, wallet)` · `Begin(data, wallet)` — `CostWallet.TryPay`

## 위협 4·5

- `RegionThreat.Max`=5, `RegionMax`=3(지역 데이터 상한)
- 굴림 h % total: <45 →1, <85 →2, <100 →3, <110 →4, else 5. total = 상한 5면 116, 4면 110, 아니면 100 → 상한 3 이하 굴림은 예전과 같다

## UI

- `PanelPlanetMap` 탭 4: 정보·의뢰·지원·게이트(`TabGate`=3). "목적지로 정하기"는 정보 탭만
- `PlanetGateTab` — 단계 줄(완료/짓는 중·남은 시간/다음/이전 필요), 상세(설명·지금 상한 보너스·효과·비용 색·시간), "착공". 단계 끝나면 고른 줄 다음으로
- 목록 잠김 문구 셋 — 게이트 필요 / 좌표 확보·지형 자료 없음 / 그냥 잠김

## 테스트

`ProjectTests` — 게으른 완료, 마지막 넘기 금지, 끝난 단계만 합, 상한 5 분포(4: 6~11%, 5: 3~8%)·상한 3 굴림 불변.
