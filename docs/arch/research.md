# 연구 — 테크트리 (2026-12-17)

기지 공용 연구. 노드 에셋 × 기지 연구 단계 → 잠금·수치. 편집 = `Tools/Tech Tree`.

## 구조

| | |
|---|---|
| `TechNodeSO` | `Resources/Tech/{페이지}/Tech_###`. Id(재사용 금지)·페이지(`TechPageType` 건설0·무기1·증강2)·줄(tier)·위치(px, 위 0)·선행(`TechPrereq` 노드+단계, 다른 페이지 OK)·배리어 N·단계(`TechLevel` 비용·초·연구소 레벨·효과). 조회 `Find`/`All`(Id 순) |
| `TechEffect` | `TechEffectType` Recipe1·Building2(레벨 1 = 짓기)·Upgrade3(upgrade null = 전부, n단계까지)·AgentStat4·WeaponStat5·CraftTime6(‰). 단계 효과 **누적**(단계 n = 1~n 전부) |
| `ResearchState` | `BaseState.Research`. `Levels`(Id → 단계)·`Jobs`(`ResearchJob`). 대기열 없음, 건 즉시 시작. 정적 이벤트 `OnLevelsChangedEvent`·`OnJobsChangedEvent`. `SetLevel`/`Clear`(치트) |
| 무한 노드 | `_repeatable`. 정의된 마지막 단계 너머도 `GetLevel` — 효과 = 마지막 단계 것 그대로(누적이라 단계마다 한 번 더), 비용 = 마지막 단계 × 1.5^n(`RepeatCost`, 정수 올림, int 상한), 초·연구소 레벨 그대로. 캐시 `_repeatCache`(OnValidate 비움). `IsMaxed`·`MaxText`(∞). `TechEffects`는 무한 노드만 `MaxLevel`로 안 자름. 연구 창 지금 효과 = 마지막 단계 효과 "×n" |
| `TechEffects` | 정적 캐시. 잠금 `IsLocked(recipe)`·`IsLocked(building, level)`·`UpgradeCap`·`UpgradeUnlocker`, 수치 `AgentDeltas`·`WeaponDeltas`·`CraftTimePermille`(0~500)·`ApplyCraftTime(ms)`, 연구 가능 `PrereqsMet`·`CountOpenedBefore`. 단계 바뀜 → `Invalidate` |
| `ResearchLab` | 건물 기능(Id 10). `Slots` = 연구소 레벨 **합**(`BaseState.SumLevels`), 필요 레벨 = 최고 레벨(`HighestLevel`). `BlockReason`·`StartResearch`·`Cancel`(환불) |
| `PanelResearch` | `Resources/UI/Base/PanelResearch`. 탭 3 · 트리(ScrollRect, 노드 = `Position`(크기 = 견본 180×68 + 다른 페이지 선행당 18), 같은 페이지 선행 = 꺾인 선(아래 가운데 → 중간 높이 → 위 가운데 + ◆ 머리). 고른 노드: 선행·후행 테두리(`Outline`), 관련 선 강조, 나머지 선 흐리게. 선 색 = 충족 초록/미충족 회색. 다른 페이지 선행 = 노드 안 꼬리표 줄(✓/×) · **보이기**(V-3) `IsVisible` = 열림·연구 중·`PrereqsMet`(배리어 포함). 그 밖 노드·선 안 만듦, 자리 그대로, Content 크기 = 보이는 것까지. `Render`가 `VisibleChanged`(`_builtVisible` 비교)면 `BuildTree(false)` = 스크롤 유지. 탭 n/전체 = 전체 · 상세(선행 ✓/×, 지금·다음 효과) · 연구 줄(비용 칸) · 진행 줄(취소) |
| `TechTreeWindow` | 에디터. 캔버스(빈 곳 우클릭 생성, 끌기 = 이동(y는 줄 140에 붙음 = tier, x는 다른 노드 가운데 14px 안이면 붙고 보조선, 아니면 10px), 자동 정렬(페이지별 — 줄마다 선행 평균 x 순, 간격 40, 왼쪽 0), NodeSize = 게임 견본 180×68, 아래 점 끌기 = 선행, 선 우클릭 = 끊기, 노드 우클릭 = 삭제) + 인스펙터 + 검사(Id 중복·순환·배리어 수·선행 줄·빈 효과·중복 해금). `TechEffectDrawer` = 종류별 칸만 |

## 규칙

- 잠금: 어느 노드 효과가 가리키는 제작법·건물(레벨) = 그 노드 그 단계 전까지 잠김. 안 가리키면 열림. 둘이 같은 것을 열면 Id 앞 것만(검사가 경고)
- 개량 상한 = max(`UpgradeSO.FreeLevel`, 연 Upgrade 효과) — 화력·냉각 Free 2, 정밀·연사 0. 작업장 레벨 요구는 전부 1로 내림(3단계 = 연구 "개량 심화")
- 배리어 = 같은 페이지·더 작은 tier·단계 ≥ 1 노드 수 ≥ N
- 걸리는 곳: `Fabricator.CanEnqueue`·`PanelFabricator`(연구 필요 표시) / `BaseBuilder.MeetsRequirement`(짓기)·`PlanUpgrade` + `PopupBuildingInfo`·`PopupCenterTower` 다음 레벨 줄 / `Workshop.UpgradeBlockReason`
- 제작 시간 감소 = `Fabricator.Enqueue`에서 걸 때만(정수 ‰). 반복(`FabricatorState` 재걸기)은 이전 작업 시간 그대로 — 반복을 다시 켜면 반영
- 기체·무기 수치 = `MechaBonusController`(PlayerMecha) — origin `Bonus:Research`. 무기 오브젝트 `Status`에 직접(손 바뀜·단계 바뀜에 다시 건다). **툴팁·작업장 미리보기에는 안 들어간다**
- 연구소 헐기: 진행 중 연구 있으면 막음. 연 단계는 남는다
- 스냅샷: `researchKeys/Values` + `research`(작업, 시각 밈). 불러온 뒤 `NotifyLevels`
- 치트: 연구 전부 열기 · 연구 초기화 · 제작 전부 끝내기(연구 포함)

## 무한 연구 (6-3)

23 공정 최적화 ∞(제작 시간 −2% = 20‰, ⇠공정 자동화 2) · 24 화력 보정 ∞(무기 피해 +2%, ⇠개량 심화) · 25 장갑 보강 ∞(체력 +2%, ⇠프로토타입 심화). 1단계 = 강철 80·회로 40·특수 부품 2등급 3, 300초, 연구소 Lv2. 제작 시간 합은 여전히 500‰ 상한. 테스트 `TechRepeatTests`.

## 보스 노드

26 직조자 해석(`Tech_026`, 무기 페이지 tier 3, ⇠중화기 설계 11) — 자이로 2·강철 30·회로 20, 240초, 연구소 Lv2 → Recipe 25 집게포. 신경핵은 연구 비용에 안 넣음(첫 처치 1개 = 제작 1회분).

## 첫 트리 (18노드, 비용은 줄마다 한 틀 — SPEC 7절)

건설 1~6(공정 개선·작업장 증설·가공 증설·◆기지 2차(제작소 Lv2)·코어 확장(코어 Lv3)·공정 자동화) / 무기 7~12(사격 통제·연발 기구(Burster)·개량 기초·◆무기 2차·중화기 설계(IronSpear)·개량 심화(전부 3단계, ⇠작업장 증설)) / 증강 13~18(추진 연구(부스터 1)·장갑 강화·회전 제어·◆증강 2차·프로토타입 기초(⇠사격 통제)·프로토타입 심화(⇠코어 확장)).

확인(2026-12-17, 코드·플레이): 잠금(Burster ← 연발 기구, 작업장 Lv2) · 걸기(강철 −10·코어 1등급 −2) → 자리 없음 → 취소 환불 → 61초 감기 → 단계 1·제작 ‰ 50 · 사격 통제 3 → 무기 피해 ×1.09, 회전 제어 2 → 차체 280→300, 장갑 1 → 체력 +5% · 검사 "문제 없음".
