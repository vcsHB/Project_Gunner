# 기지 — 시간 · 격자 · 건물

주둔지를 **SLG 쪽으로 무겁게** 간다(2026-11-30): 꺼도 흐르는 실제 시간, 격자 위 자유 배치, 습격, 공유 기지. 이 파일은 그 바닥이다.

## 절대 시각 — `WorldClock` (`Core/Time/`)

`GameTime`(timeScale·멈춤)과 별개. **실제 UTC 초**이고 멈추지 않는다.

- **규칙: 절대 시각은 `WorldClock.Now`로만.** `DateTime.Now/UtcNow` 직접 금지 — 멀티에서 기준이 호스트·서버 시각으로 바뀔 때 `SetSource` 한 줄로 끝나게
- **끝 시각을 데이터에 적는다.** 타이머 객체를 저장하지 않는다. 저장·불러오기·꺼진 시간 모두 "끝 시각 ≤ 지금"이면 끝난 것
- `Schedule(endUtc, cb)` — 깨우기만. 힙 하나, 프레임마다 맨 앞만 본다(끝난 것만큼만 비용). 거두기는 지연 삭제(O(1)). 이미 지난 시각이면 다음 프레임에 — **따라잡기 코드가 따로 없다**
- **쌓이는 생산은 타이머를 쓰지 않는다** — "마지막으로 거둔 시각"만 적고 거둘 때 (지금 − 그때) × 속도. 꺼진 동안도 같은 식
- 꺼진 시간 = `BaseState.LastSeenUtc`(끌 때·내려갈 때 `OnSuspendingEvent`로 찍음) vs 다시 켠 시각. 끄고 켜는 경우는 저장(M7)이 이 값을 넘겨줘야 한다
- 한 실행 안에서는 단조(뒤로 안 감). 실행 사이 시계 조작은 못 막는다 → 서버 시각(M8)
- `Skip(초)` — 개발용 감기
- 드라이버(`WorldClockDriver`)는 씬에 두지 않는다. 플레이 시작 시 숨은 DDOL 오브젝트로 자동 생성

## 기지 상태 — `BaseState` (`GameFlow/Base/`)

**플레이어 것이 아니라 기지 것.** `PlayerProfile`에서 `GarrisonSeed`·`GarrisonNodes`를 떼어 왔다(→ `Seed`·`Nodes`). 창고·격납고·탄 기체는 플레이어 쪽에 남는다.

| | |
|---|---|
| `Seed` | 기지 맵 시드 — 자원 블록, 나중에 적 전초기지 자리 |
| `Nodes` | 캔 블록(순번 → 남은 개수) |
| `Buildings` | `BuildingRecord` 목록 — `id`·`dataId`·`cell`(왼쪽 아래)·`level`·`pendingStart/EndUtc` |
| `LastSeenUtc` | 마지막으로 본 시각 |

- 지금은 `BaseState.Current` 하나(정적 — 플레이어별 상태가 아니라 RULES 위반 아님). 멀티에서는 호스트가 든다
- **건설 시간은 상태가 잰다**(`BeginConstruction` → `WorldClock.Schedule`). 기지 씬이 없어도(필드에 있어도) 끝나면 `level++`. 씬 쪽은 `OnBuildingChangedEvent`만 듣는다
- 불러온 뒤(M7)에는 `ResumeTimers()` 한 번

## 격자 — `BuildGrid` / `BaseGrid`

**칸마다 int 하나**(주인 번호). 칸마다 오브젝트·충돌체·타일을 만들지 않는다 — 성능 걱정의 답.

| 주인 값 | 뜻 |
|---|---|
| 0 | 빈 칸 |
| 양수 | 건물 `BuildingRecord.id` |
| `int.MinValue` (`Reserved`) | 비워 둘 자리(출격구·도착 지점·조립기 둘레) |
| 그 밖의 음수 | 자원 블록 `NodeOccupant(순번)` |

- 건물은 **정사각형**(2×2, 3×3 …). 확인·채우기 비용 = size². 50×36 기지 전체가 int 1800개
- 블록 설치(M6)도 같은 배열에 1×1로. 넓은 필드에서 칸이 수십만이 되면 청크로 나눈다
- `BaseGrid`(씬 컴포넌트) — 오브젝트 위치가 격자 가운데. 처음 접근할 때 격자를 만든다(Awake 순서 무관)
- 기즈모: 칸 선은 줄 수만큼, 플레이 중에는 주인 있는 칸을 색칠

**차지 순서가 중요하다** — 예약 칸 → 자원 블록(`ResourceFieldGenerator`, `_grid`가 있으면 칸에 맞춰 `_nodeCells`×`_nodeCells`) → 건물(`BaseBuilder`, `DefaultExecutionOrder(100)`). 블록이 시드로 늘 같은 칸을 먼저 잡아야 저장된 순번이 맞는다. **잔해도 칸을 차지한다.**

## 건물 — `BuildingDataSO` / `Building` / `BaseBuilder`

- `BuildingDataSO` — `Id`(**재사용 금지**, 아이템 Id와 따로), 크기, 프리팹, 레벨별 비용(`ItemAmount`)·짓는 초. 레벨 1 = 처음 짓기
- `Building` — 씬 표현. 상태는 기록에 있다. 짓는 중/완성 비주얼 전환. 기능 컴포넌트(수리 시설 등)는 `IsOperational`·`Level`·`OnChangedEvent`를 본다. 업그레이드 중에는 이전 레벨로 계속 돈다
- `BaseBuilder` — 기지 씬에 하나. `Place`/`Upgrade`/`Demolish`의 확인·지불(놓는 사람의 창고에서), 기록 → 오브젝트. 카탈로그는 컴포넌트의 목록(전역 조회 SO를 만들지 않았다)

## 아직 없는 것

- 배치 모드(유령 미리보기·회전 없음·입력), 건물 UI, 실제 건물 에셋 — 에디터 연결 필요
- 조립기를 건물로 옮기기(지금은 정해진 자리의 별도 오브젝트)
- 자동 채굴기(생산 = 마지막 거둔 시각 방식), 적 전초기지(기지 시드의 일부), 방어 시설 자동 전투, 습격(퀘스트·이벤트로만)
- 헐 때 되돌려 받기, 잔해 치우기
