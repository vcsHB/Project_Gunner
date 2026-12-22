# 출격 지원 (단계 6-3)

공장 물자를 필드로. 주둔지에서 담고 → 출격 때 값 냄 → 필드에서 C 창으로 부름 → 안 쓴 것 환불.

## 데이터

| 것 | 메모 |
|---|---|
| `SupportType` | = 지원 Id. 1 보급 투하 · 2 지원 포격. 저장(`SupportPicks`)에 박힘 — 재사용 금지·뒤에만 |
| `SupportDataSO` | `Resources/Support/Support_*.asset`. cost(`ItemAmount`)·delay·repairRatio(보급)·shells·shellRadius·shellDamage·spread·shellInterval(포격). 로컬 키 `support.{id}.name/desc`. `NeedsTarget` = 포격 |
| 보급 투하 | 강철 20·회로 3·연료 전지 2 · 지연 4초 · 수리 40% |
| 지원 포격 | 강철 12·연료 전지 3 · 지연 3초 · 4발 · 반경 2.5 · 80 피해 · 퍼짐 3 · 0.25초 간격 |

## 흐름 (`SupportService`, 정적)

| 때 | 하는 일 |
|---|---|
| 행성 지도 "지원" 탭(`PlanetSupportTab`) | `PlayerProfile.SupportPicks`에 담기. 칸 `Slots`=2, 같은 것 여럿 OK. 저장됨 |
| 출격(`PlayerPilot.LeaveScene` startsRun) | `Load` — 지난 판 남은 것 먼저 환불 → 담은 것마다 기지 창고에서 냄(`TryPay`) → `SupportLoaded`(`SupportCharge {type, used, paid}`). 못 내면 토스트·건너뜀 |
| 필드 | `SupportCaller.Request(index)` → used |
| 판 끝 | `RefundUnused` — 안 쓴 것의 낸 값 그대로 돌려줌(파괴돼도) |

- 출격 중 끄면 실은 것 잃음(출격 기체와 같은 규칙, 저장은 담은 것만)
- 할인 = 컨소시엄 평판 1당 2‰, 최대 200(20%) — `DiscountFor`. 개수 내림, 최소 1(`Discounted`). 출격 때 값으로 계산
- 환불은 `paid`(실제 낸 값) 기준 → 할인 바뀌어도 맞음

## 필드

- `SupportCaller` — IngameScene FieldMap 오브젝트에 하나, `Current`. `BlockReason(i)`·`Request(i)`·`Targeting`·`OnChangedEvent`
- 보급 → `SupplyCrate.Drop` 기체 곁. 지연 동안 그림자만, 착지 뒤 E(`IInteractable`) → 코어·부위 = 코어 최대 체력 × repairRatio, 연료·전력 가득. 한 번
- 포격 → 조준 상태(좌클릭 지점, 우클릭·Esc 취소, 조준 중 사격 입력 막음) → `SupportStrike` 지연 뒤 shells발 폭발(`DamageProfile.Explosive`, 맞는 편 = 적·중립 — 아군 안 맞음)
- `HudComms` — `Resources/UI/Base/HudComms`. C 열기/닫기, 1·2 부르기, Esc 닫기. **멈춤 없음**

## 테스트

`SupportTests` — 할인 평판 비례·상한, 내림·최소 1, 담기 칸 제한.
