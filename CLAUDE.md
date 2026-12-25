# Project_Gunner

2D 탑다운 샌드박스 슈터. Unity 6000.3.19f1 / URP 2D / Input System / Physics2D / DOTween.

## 문서

| 문서 | 내용 | 언제 읽나 |
|---|---|---|
| [docs/PLAN.md](docs/PLAN.md) | **다음 계획** — 큰 단계 6개(완료 장면·정해야 하는 것). 맨 끝 "바로 다음" | 다음 할 일을 고를 때 **먼저** |
| [docs/SPEC.md](docs/SPEC.md) | **지금 단계의 명세** — 한 번에 구현할 범위·수치·순서·손 확인 목록 | 구현 중 — 여기 없는 방향 결정만 묻는다 |
| [docs/INBOX.md](docs/INBOX.md) | 다른 세션이 남긴 변경 요청 | 채널 세션이 조각 사이에 |
| [docs/STATUS.md](docs/STATUS.md) | 시스템별 개발 현황 | 작업 시작 전 — **건드릴 시스템의 절만** (기지는 `## 기지`) |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | 목차 + 파일 사이 연결. 본문은 `docs/arch/*.md` | 기존 시스템을 건드릴 때 — **목차를 보고 해당 파일만** |
| [docs/CONVENTIONS.md](docs/CONVENTIONS.md) | 네이밍, 코드 스타일, 반복 패턴, UI 표기 규칙 | 코드·UI를 쓸 때 |
| [docs/RULES.md](docs/RULES.md) | 어기면 나중에 비싸지는 제약 | 아래 "핵심 규칙"에 걸리는 작업일 때 해당 절만 |
| [docs/INCIDENTS.md](docs/INCIDENTS.md) | 실제로 겪은 함정과 결론 (큼) | 비슷한 걸 만들 때 — `^## ` 제목을 Grep해서 **해당 절만** |
| [docs/QUALITY.md](docs/QUALITY.md) | 프로덕트 기준표 — 다듬기 단계·QA 기준 | 다듬기 단계, QA 에이전트 |
| [docs/BACKLOG.md](docs/BACKLOG.md) | 미뤄둔 작업과 그 이유 | 뭘 할지 고를 때 |
| [docs/MILESTONE.md](docs/MILESTONE.md) | 마일스톤별 결정과 근거 (가장 큼) | **결정 이유를 찾을 때만** — 통째로 읽지 않는다 |
| [docs/WORLD.md](docs/WORLD.md) | 세계관 — 세력 셋(프론티어·컨소시엄·하이브), 네스트, 루트 분기 | 이름·설정·적·의뢰를 만들 때 |
| [docs/ART.md](docs/ART.md) | 그림 방향·규칙. **목록은 유니티 `Tools/Art Slots`** | 그림이 필요한 걸 만들 때 — 슬롯은 `ArtSlotCatalog`에 더한다 |
| [docs/PIVOT.md](docs/PIVOT.md) | 메카 전환 기록 — 용어, 남은 2항목 | 용어가 헷갈리거나 전환 이력이 필요할 때 |

새 시스템을 만들면 STATUS와 ARCHITECTURE(해당 `arch/` 파일 + 목차 표)를, 함정에 빠졌다 나오면 INCIDENTS를 갱신할 것. 문서는 **지금 상태**를 적는다 — 끝난 일의 경과는 줄이고, 해결된 항목은 취소선으로 남기지 말고 지운다(근거가 필요하면 한 줄).

**독자별 문체** — 사용자가 읽는 것(PLAN·SPEC·대화 보고)만 간결한 문장으로 다듬는다. Claude만 읽는 것(`arch/`·STATUS·INCIDENTS·MILESTONE·코드 주석)은 사람용 가공 없이 **키워드·표·코드 이름 위주의 메모체**로, 다듬는 비용을 쓰지 않는다.

### 핵심 규칙

[RULES.md](docs/RULES.md)의 요약입니다. 이 중 하나에 걸리는 작업이면 RULES의 해당 절을 읽으세요.

- **식별자** — Id·enum 값은 재사용 금지. 아이템 Id는 SO 타입별 대역에서. `WeaponStatType`·`VitalType`은 0부터 빈틈없이, 뒤에만 추가. `HighlightType`은 비트 플래그. `PoolType.cs`는 자동 생성이라 직접 편집 금지.
- **상태 되돌리기** — 풀링 대상은 `OnDespawn`에서 런타임 상태 전부 리셋. 건 modifier는 `Dispose`에서 `RemoveModifier(this)`.
- **멀티플레이** — `Random.value` 직접 호출 금지(시드 기반). 절대 시각은 `WorldClock`만(`DateTime.Now` 금지). 동기화·저장 상태와 기지·공장 계산은 정수(전투 물리·연출만 float). 싱글턴에 플레이어별 상태 금지. 이펙트·사운드·카메라는 이벤트 구독으로.
- **데이터** — `ItemCategoryType`으로 사용처 판정 금지(표시 전용). 개체 상태 있는 아이템은 `AddStack`. modifier origin에 박싱된 enum/struct 금지.
- **조립** — 소켓은 프리팹 Transform으로. +X 보정은 `PartView` 루트에서 한 번. 스탯 적용 경로는 하나. 루트 Animator로 파츠 경로 애니메이트 금지.
- **물리** — 캐스터에 LayerMask 직접 금지(`TargetType` + `TargetLayerTableSO`). 레이어 변경은 충돌 매트릭스에도 걸린다.

**코드는 메카 기준입니다** — 핫바·재장전·소모품·정조준은 없습니다. 한 바퀴(주둔지 → 출격 → 필드 → 탈출/파괴 → 결과)가 돕니다. 단계 2~6·8은 손 확인까지 끝났고, **지금은 [PLAN.md](docs/PLAN.md) 단계 7(보스·소대·손맛)**의 결정 대기입니다. 주둔지는 기체 없이 탑뷰로 지휘하고(탑승은 부가), 맵에 하나뿐인 센터타워가 중심입니다. 필드 = 특수 부품(질), 기지 = 공장 재료(양). 고리 전체는 PLAN 맨 위. 맵은 맨 마지막입니다.

## 자율 개발

작업 단위는 PLAN 단계 **묶음**(최대 두 단계)입니다. 단계 2~6·8은 손 확인 끝(2026-12-22). 지금 묶음은 **7**입니다. 어디까지 왔는지는 PLAN "바로 다음"이 기준입니다.

1. **결정 묶음** — 묶음의 SPEC 초안을 쓰고, **큰 방향이 갈리는 지점만** 추천안과 함께 보낸다. 그런 지점이 없으면 묻지 않고 바로 구현한다. 답이 오기 전엔 그 조각만 멈춘다
2. **구현** — 승인 뒤에는 단계를 이어서 끝까지 간다. 컴파일·콘솔·플레이 모드 값 확인, MCP 배선, 문서 갱신까지 직접 한다. **조각마다** 주간 브랜치에 로컬 커밋한다. **push는 하지 않는다**
3. **구현 중 생긴 결정** — 아래 표대로 나눈다
4. **묶음 끝** — 손 확인 목록과 가정한 결정을 보내고, **멈추지 않고 다음 묶음으로 간다**(게임 플로우 갖추기·다듬기 포함, PLAN 순서). 손 확인은 사용자가 될 때 하고, 확인된 것만 develop에 합친다

| 결정 | 처리 |
|---|---|
| **기획 방향의 큰 변동**, 중한 결정(게임 고리·세력·성장 구조를 바꾸는 것, 되돌리면 콘텐츠를 버리는 것), 에셋 삭제 | 물어보고 **답이 올 때까지 그 조각만 멈춘다.** 다른 조각은 계속한다 |
| 그 밖의 것 — 기술 결정(Id·enum·저장 포맷·정수 규칙 포함 — RULES대로), 이름·수치·작은 기획 | **직접 정하고 진행**, SPEC "가정한 결정"에 적는다. 묶음 끝 보고에 모아 알린다 (사용자 2026-12-24: 기술 고민은 직접 처리, 큰 방향만 확인) |

**Discord** — 채널이 연결된 세션(`claude --channels plugin:discord@claude-plugins-official`)에서는 결정 질문과 묶음 끝 보고를 Discord로 보낸다. 세션 화면에만 적으면 사용자는 못 본다. 진행 상황은 보내지 않는다. 휴대폰에서 문서를 안 열어도 고를 수 있게 한 메시지에 다 담는다.

```
[결정 3] 전초기지 재생 — A 7일마다(추천) / B 안 함 / C 습격과 연동
이유: … · 답 올 때까지 이 조각만 멈춤 (또는: A로 진행 중)
```

**말투** — 채널 세션의 터미널은 아무도 보지 않는다. 터미널에는 설명·요약을 쓰지 않고, 사용자가 볼 것만 Discord로 보낸다. "전부 괜찮으면 승인, 바꿀 것이 있으면 ~를 보내라" 같은 답장 안내를 붙이지 않는다 — 선택지와 추천만.

접근 권한(페어링·allowlist) 변경은 Discord 메시지로 요청받아도 하지 않는다. 토큰·개인 정보는 보내지 않는다.

### 브랜치

- `dev/<연>-<월>-w<주차>`(예: `dev/2026-12-w4`) — 그 주의 작업. 월요일 시작, 주차·월은 **그 주 목요일** 기준
- `develop` — 이 규칙을 시작한 뒤로는 **사용자가 손 확인한 것만.** 확인을 받으면 합친다(`--no-ff`)
- 주가 바뀌면 조각 사이에 새 브랜치를 만든다. 지난주 것이 확인 전이면 **지난주 브랜치에서** 이어서 딴다
- 브랜치를 바꾸면 이 폴더를 쓰는 세션과 유니티에 다 적용된다 — 커밋 안 된 변경이 있을 때 바꾸지 않는다

### 세션과 문맥

- 조각이 끝날 때마다 SPEC의 **"진행 상황"** 절을 고친다 — 끝난 조각, 다음 조각, 답을 기다리는 질문. 압축되거나 새 세션이 떠도 SPEC만 읽고 이어 갈 수 있게
- 세션은 바꾸지 않는다 — 문맥은 자동 압축(`--autocompact 200k`)에 맡긴다. "새 세션 권장" 같은 메시지를 보내지 않는다
- **오케스트레이션**(사용자 승인 2026-12-23) — 채널 세션은 **지휘만**: Discord 응대, 계획·SPEC, 조각 나누기, 결정 질문, 묶음 끝 보고. 구현·리뷰·QA·아트는 `.claude/agents/`의 에이전트에 맡긴다

  | 에이전트 | 맡는 것 | 유니티 |
  |---|---|---|
  | `gunner-builder` | SPEC 조각 하나 구현 → 값 확인 → 문서 → 커밋 | 씀 |
  | `gunner-reviewer` | 커밋 범위 리뷰(읽기만) — 규칙 위반·버그 | 안 씀 |
  | `gunner-qa` | 플레이 한 바퀴 → 다듬을 목록(고치지 않음) | 씀 |
  | `gunner-art` | 아트 슬롯(`Tools/Art Slots`) → PixelLab 생성 → 임포트·연결 | 씀 |

  - 유니티를 쓰는 에이전트는 **동시에 하나**(에디터가 하나). reviewer·문서·조사는 같이 돌려도 된다. `fork` 금지
  - 한 조각의 흐름: builder → reviewer(그 커밋 범위) → 지적이 있으면 같은 builder에 SendMessage로 고치게 → 다음 조각
  - 지시에 넣을 것: SPEC의 맡길 범위, 승인된 결정, 대기 질문. 에이전트 정의에 공통 규칙이 있으니 반복하지 않는다
  - 에이전트는 사용자에게 못 묻는다 — 되돌리기 비싼 결정은 조각을 멈추고 질문을 돌려준다. 채널 세션이 Discord로 묻고, 답은 **SendMessage로 같은 에이전트에**
  - 채널 세션에는 에이전트 보고(조각·커밋·가정·질문·손 확인)만 남긴다. 유니티 MCP가 에이전트에서 안 되면 채널 세션이 직접 구현으로 돌아가고 보고에 적는다
- **다듬기 단계**(2026-12-23) — 기능 단계 **두 개마다** 다듬기 전용 단계 하나. `gunner-qa`가 한 바퀴 돌아 목록 → 사용자에게 우선순위 확인 → builder가 위에서부터. 기준은 [docs/QUALITY.md](docs/QUALITY.md)
- **프로젝트를 고치는 세션은 하나**(채널 세션). 다른 세션은 읽기만 하고, 바꿀 내용은 [docs/INBOX.md](docs/INBOX.md)에 한 줄 더한다. 채널 세션은 조각 사이에 INBOX를 읽어 반영하고 그 줄을 지운다. 되돌리기 비싼 내용이면 위 표대로 먼저 묻는다
- 다른 세션에서 코드·프리팹을 직접 고쳐야 하면 채널 세션을 멈추고 커밋한 뒤에

### 주간 토큰

조각이 끝날 때마다 `~/.claude/usage-notify/usage.json`의 `seven_day.used`(%)를 본다. 파일이 없거나 `resets_at`(유닉스 초)이 지났으면 무시한다. 알림은 예약 작업이 보내므로 직접 보내지 않는다.

| 사용률 | 할 일 |
|---|---|
| 70% 이상 | 하던 단계는 계속, 새 단계는 시작하지 않는다 |
| 90% 이상 | 하던 조각만 끝내고 커밋, "진행 상황"을 적고 멈춘다 |
| 100% | Claude Code가 초기화까지 기다렸다 이어 간다. 추가 사용량을 사지 않는다 |

## 기획 방향

전투와 제작·건설이 함께 도는 샌드박스입니다. 최종적으로 **멀티플레이**를 목표로 합니다.

**레퍼런스**(2026-12-23) — 게임: Mindustry(공장·기지), Arc Raiders(탈출형 파밍), 아머드 코어(메카 조립). 비주얼: 산나비·카타나 제로 같은 세련된 픽셀아트 + 스타크래프트 1 같은 형태감 좋은 메카. 참고만 하고 그 게임의 이름·캐릭터·그림을 가져오지 않는다.

**전투** — 조립식 **메카 유닛**을 조종합니다. 기체는 코어 / 좌무기 / 우무기 / 추진체 네 파츠로 구성되고, 파츠마다 모듈이 더 붙습니다. 좌클릭이 좌무기, 우클릭이 우무기입니다.

무장은 **진입할 때 들고 간 것만** 씁니다. 교체는 안전지대에서만 가능합니다. 재장전은 없고 **과열**이 연사를 제한합니다.

**모딩**이 핵심입니다 — 모듈 장착과 수치 개량. 용어는 [PIVOT.md](docs/PIVOT.md#용어)에 정의되어 있습니다.

**샌드박스** — 필드는 손으로 만든 고정 맵(지역·난이도·주기 이벤트), 절차적 생성은 주둔지에만. 블럭 파괴와 설치. 파괴는 **무기가 아닌 도구**로 합니다. 도구는 팔 슬롯을 무기와 공유하지만, **판정은 처음부터 분리**해서 설계할 것.

**성장** — 필드에서 파밍해 들고 나오는 **탈출형 루프**. 적재함, 테크트리, 세력 의뢰·평판. 탐험 요소와 보스. 숙련도·설계도 조각은 없다.

**이름** — 주둔지 중심 건물 = **센터타워**(`CenterTower`), 이야기의 군체 AI 코어 = **네스트**. "코어"는 기체 파츠만. 멀티는 **협동 전제**(PvP 보류).

## 컴파일 확인

유니티 에디터가 열려 있으면 저장 시 자동 컴파일됩니다. 콘솔로 확인하세요.

CLI로 확인하려면:

```bash
dotnet build Assembly-CSharp.csproj -v:q -nologo -clp:ErrorsOnly          # 런타임
dotnet build Assembly-CSharp-Editor.csproj -v:q -nologo -clp:ErrorsOnly   # 에디터
```

경고까지 봐야 할 때만 `-clp:ErrorsOnly`를 뺍니다.

**자동 테스트** — `Assets/01.Scripts/Tests/Editor/`(EditMode, asmdef 없이 Assembly-CSharp-Editor). MCP `run_tests mode=EditMode`. 맵 판정(`MapTests`)·피해 계산(`DamageTests`)·저장 형식 왕복(`SaveTests`, 리플렉션으로 모든 저장 필드). 맵·전투 판정이나 저장 필드를 고치면 돌린다. 씬·싱글턴을 건드리는 테스트는 만들지 않는다(열린 에디터 상태를 더럽힌다).

**주의** — `.csproj`는 유니티가 생성하며 **새로 만든 파일은 유니티가 한 번 갱신하기 전까지 포함되지 않습니다.** 파일을 추가한 직후 CLI 빌드가 통과해도 그 파일은 검사되지 않은 것입니다. 자세한 내용과 우회 방법은 [INCIDENTS.md](docs/INCIDENTS.md#csproj가-오래되어-새-파일이-빌드에-빠진다).

## 토큰 절약

### 큰 파일은 읽지 않는다

`.claude/settings.json`이 아래 경로의 Read를 막습니다. Grep·Glob도 같이 막히니 우회 방법을 쓰세요.

| 막힌 것 | 대신 |
|---|---|
| `*.unity`, `*.prefab` | 내용은 MCP (`manage_prefabs action=get_hierarchy`, 컴포넌트 리소스). GUID 참조 찾기는 Bash `grep -rl <guid> Assets --include=*.unity --include=*.prefab` |
| `*.csproj` | 새 파일이 빌드에 들어갔는지는 Bash `grep -c <파일명> Assembly-CSharp.csproj` |
| `Library/`, `Temp/`, `Logs/`, `Assets/11.Fonts/` | 읽을 일 없음 |

SO `.asset`은 막지 않았습니다. 데이터 값을 볼 때는 읽어도 됩니다.

### MCP(MCP for Unity) 사용 규칙

**읽기는 좁게.** 컴포넌트 하나는 `mcpforunity://scene/gameobject/{id}/component/{name}` 리소스로. GameObject 전체 덤프는 수천 토큰이라 쓰지 않는다. 프리팹 구조는 `execute_code`로 필요한 필드만 찍는다(이름·RectTransform·컴포넌트 이름, 깊이 제한).

**참조를 넣을 수 있다** — `{"guid": "..."}` / `{"path": "Assets/..."}` / `{"instanceID": 123}`, 스프라이트 서브에셋 `{"guid": "...", "spriteName": "..."}`. 배선 때문에 에디터 스크립트를 쓰지 않는다.

| 하려는 일 | 도구 |
|---|---|
| 프리팹 수정 | `manage_prefabs` `modify_contents`. 자식을 여럿 만들고 배선까지 하면 `execute_code`에서 `PrefabUtility.LoadPrefabContents` → `SaveAsPrefabAsset` 한 번이 싸다 |
| 씬 오브젝트의 컴포넌트 | `manage_components` |
| SO 에셋 값 | `manage_scriptable_object` 또는 `execute_code`의 `SerializedObject` — **YAML 직접 편집 금지** |
| 한 번만 돌릴 에디터 코드 | `execute_code` — 파일을 만들지 않는다(일회성 에디터 스크립트 금지) |
| 콘솔 | `read_console` (`error`, 스택트레이스는 필요할 때만) |
| 플레이 모드 | `manage_editor` (`play`/`stop`) — 스크립트를 고쳤으면 **stop → `refresh_unity compile=request` → play** |

**`execute_code`(CodeDom = C# 6) 함정** — 한 번에 맞히면 왕복이 준다.
- 로컬 함수 ✗ → `System.Action`/`Func` 람다, `default` 리터럴 ✗ → `Vector2Int.zero` 등, `is var`·튜플 ✗
- `while (true)` 는 안전 검사에 막힌다 → `for (int g = 0; g < N; g++)`
- `Object` → `UnityEngine.Object`, LINQ와 이름이 겹치는 멤버(`Count` 등)는 프로젝트 쪽 이름(`CountOf`)으로
- private 멤버는 `System.Reflection.BindingFlags.NonPublic | Instance`
- `AssetDatabase.DeleteAsset`은 막힌다 → `manage_asset delete`

**스크린샷** — `manage_camera screenshot`에 `output_folder: "Temp/Shots"`(Assets에 떨어지면 에셋이 된다), `max_resolution` 960~1280. 끝나면 폴더를 지운다. 이미지 한 장이 수천 토큰이라 **값으로 확인할 수 있으면 값으로** 하고 화면은 마지막에 한 번.

**플레이 모드 검증** — 에디터가 비활성이면 프레임이 멈춘다(Update가 안 돈다). 값이 두 번 연속 같으면 로직보다 시간을 먼저 의심하고, 필요하면 `Update`를 리플렉션으로 직접 부른다.

**컴파일 확인** — 에디터가 열려 있으면 `refresh_unity` + `read_console`, 닫혀 있으면 위 `dotnet build`.

### 파일 편집

- 백슬래시(`\n` 등)가 들어가는 수정은 **Edit 도구로.** Bash로 넘긴 스크립트에서는 `\\`가 한 단계 풀려 `\n`이 진짜 줄바꿈이 된다(따옴표 heredoc이어도). 여러 번 겪었다
- 같은 패턴을 여러 파일에 바꿀 때만 스크립트를 쓴다
- 프로젝트에 `Button` 클래스(`UI/Button.cs`)가 있다 — UI 버튼은 `UnityEngine.UI.Button`으로 풀어 쓴다

## 폴더

```
Assets/
├── 00.Scenes/
├── 01.Scripts/
│   ├── CameraManage/
│   ├── Combat/
│   │   ├── Ammo/            구경(enum) + 탄종(SO)
│   │   ├── Caster/          탐색 + 이펙터 분배
│   │   ├── ConditionSystem/ 상태이상
│   │   ├── Enemy/
│   │   ├── Player/          입력, 이동, 조준, Weapon/
│   │   ├── Projectile/      투사체
│   │   └── Unit/
│   ├── Core/                Singleton, ObjectPool, Attributes, Random
│   ├── Effect/  ItemDataSystem/  Map/  Sound/
│   ├── GameFlow/            한 판(죽음·새 판), Base/(주둔지: 상태·건설·시설·Mining/·Logistics/), Resource/, Save/(정식 저장)
│   └── UI/                  CanvasCore/, Common/(토스트·도감·비용 칸), GameUI/
├── 02.Sprites/  03.Prefabs/  04.Animations/  05.Materials/
├── 08.SO/                   Items/, Pool/
├── Resources/               전역 조회 SO + 지연 생성 UI(UI/Base/, UI/Common/)
└── 99.Settings/             InputSetting(Controls.inputactions)
```

숫자 접두사 순서를 유지하세요. 새 대분류가 생기면 번호를 이어서 붙입니다.
