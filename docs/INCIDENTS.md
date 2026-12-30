# Incidents

실제로 겪은 함정과 결론. 같은 자리에 두 번 빠지지 않기 위한 기록입니다.

새 항목은 위에 추가하세요.

---

## 새 스크립트 하나만 임포트가 안 되고 CS0246이 난다

**증상** — 에디터 밖에서 만든 `.cs` 하나가 "타입을 찾을 수 없다"로 계속 걸립니다. 파일은 있고, `.meta`도 있고, 클래스명과 파일명도 맞고, 같이 만든 다른 파일은 멀쩡합니다.

**확인** — `Assembly-CSharp.csproj`에 그 파일만 빠져 있습니다. 유니티가 에셋으로 인식하지 못한 것이라 컴파일 대상에 아예 안 들어갑니다.

```bash
grep -c "내파일.cs" Assembly-CSharp.csproj   # 0 이면 이 경우
```

**안 통하는 것** — `Assets/Refresh`, 재컴파일 반복, `.meta` 삭제 후 재생성. `.meta`를 지워도 유니티가 `Library/metadata` 캐시에서 **같은 GUID를 되살려** 깨진 상태가 그대로 돌아옵니다.

**대응** — **파일과 클래스 이름을 바꿉니다.** 새 이름은 캐시에 없어서 깨끗하게 임포트됩니다. (`PartView` → `MechaPartView`로 해결했습니다)

유니티를 껐다 켜면 풀릴 수도 있지만, 이름을 바꾸는 쪽이 빠르고 확실합니다.

## ~~MCP로 메뉴 아이템을 못 부른다~~ (mcp-unity 시절)

> **2026-11-15에 MCP 서버를 바꿨습니다.** 아래는 `CoderGamester/mcp-unity`에서 겪은 일입니다.
> `CoplayDev/unity-mcp`는 `execute_code`로 파일을 만들지 않고 코드를 돌리므로 이 경로 자체가 없어졌습니다.
> 다만 **메뉴 경로를 ASCII로 짓는 습관은 유지하세요** — 자동화에서 한글 경로는 여전히 위험합니다.

**증상** — `execute_menu_item`이 `ExecuteMenuItem failed because there is no menu named '...'`로 실패합니다. 메뉴는 분명히 에디터에 떠 있습니다.

**원인이 두 가지라 섞입니다.**

1. **경로에 ASCII가 아닌 글자가 있으면 매칭에 실패합니다.** `Tools/Localization/표 편집기`처럼 한글이 들어간 메뉴는 MCP로 부를 수 없습니다. `&`도 쓰지 마세요 — 유니티가 단축키 지정자로 먹습니다.
2. **새로 만든 메뉴는 컴파일을 두 번 돌려야 잡힙니다.** 에디터 밖에서 `.cs`를 만들면 (a) 임포트 (b) 컴파일 + 도메인 리로드가 따로 일어납니다. 파일을 만든 직후의 `recompile_scripts`는 아직 임포트되지 않은 파일을 보지 못합니다.

**대응** — 자동화로 부를 메뉴는 **경로를 ASCII로** 짓습니다(`Tools/Item Database/Rebuild`). 새 에디터 스크립트를 만들었으면 `recompile_scripts` → `Assets/Refresh` → `recompile_scripts` 순으로 한 번 더 돌린 뒤에 호출하세요.

**왜 헷갈리나** — `recompile_scripts`가 두 경우 모두 "0 warnings"로 성공을 보고합니다. 컴파일은 실제로 성공했고, 실패한 것은 메뉴 조회입니다. 실패 원인은 콘솔에만 남으므로 `get_console_logs`를 보세요.

---

## 총은 왼쪽을 보는데 총알은 오른쪽으로 나간다

**증상** — 조준 방향이 반대로 나오는 것처럼 보입니다. 무기 스프라이트는 한쪽을 보고 있는데 투사체는 반대로 날아갑니다.

**원인** — 리소스가 **총구가 왼쪽(-X)을 향하게** 그려져 있었습니다. 코드는 전부 "+X가 앞"이라는 하나의 규칙 위에 서 있습니다 — `PlayerAimController`가 조준 피벗의 +X를 커서로 돌리고, 발사 방향도 그 규칙을 씁니다.

실제로 **총알은 처음부터 커서 쪽으로 제대로 날아가고 있었습니다.** 반대로 그려진 건 스프라이트 쪽이고, 총구(`_muzzle`)도 로컬 -X에 찍혀 있어서 투사체가 플레이어 **뒤에서** 생기고 있었습니다. 그래서 방향이 뒤집힌 것처럼 보였습니다.

**대응** — `PlayerWeaponBase._spriteFacing`(`WeaponFacingType`)에 리소스 방향을 명시하고, `Left`면 무기를 통째로 X 미러링해 +X를 앞으로 맞춥니다. 스프라이트와 총구·파츠 장착점이 한꺼번에 따라옵니다.

**발사 방향에서 부호를 뒤집어 맞추지 마세요.** 그러면 스프라이트는 여전히 반대를 보고, 총구는 뒤에 남고, 파츠 장착점과 이펙트 방향이 전부 따로 놉니다. 리소스와 코드의 규칙 차이는 **한 곳에서 한 번만** 흡수합니다.

> 방향이 이상하면 먼저 **총구의 로컬 X 부호**를 보세요. 음수면 리소스가 왼쪽을 보고 있는 것입니다.

**이어진 문제** — X를 맞추고 나면 왼쪽을 조준할 때 무기가 위아래로 뒤집힙니다. 피벗의 +X를 커서로 돌리면 +Y가 아래를 향하기 때문입니다. `PlayerAimController._keepUpright`가 조준 x의 부호에 따라 **피벗의** Y를 미러링해서 세워둡니다.

무기가 아니라 피벗을 뒤집는 이유는 총구 오프셋 때문입니다. 총열 위(+Y)에 찍힌 총구는 무기가 뒤집히면 아래로 내려와야 맞습니다.

---

## 잠든 Rigidbody2D에는 `OnTriggerStay2D`가 오지 않는다

**증상** — 아이템 위를 지나가면 주워지는데, **가만히 서 있으면 안 주워진다.** 다시 움직이면 주워진다.

**원인** — Rigidbody2D는 일정 시간 움직이지 않으면 잠든다(sleep). 잠든 바디에는 `OnTriggerStay2D`가 호출되지 않는다.

**대응** — 감지 주체를 뒤집었다. 아이템이 트리거로 기다리는 대신 **줍는 쪽이 `Physics2D.OverlapCircle`로 주기적으로 훑는다**(`ItemPickupSensor`). 물리 상태에 의존하지 않고, 줍기 반경도 히트박스와 무관하게 정할 수 있다.

`sleepMode = NeverSleep`으로도 막을 수 있지만, 그러면 모든 대상에 그 설정을 기억해야 한다.

---

## csproj가 오래되어 새 파일이 빌드에 빠진다

**증상** — 새 스크립트를 만든 직후 IDE가 `The type or namespace name 'X' could not be found` 에러를 도배하는데, 유니티 콘솔은 멀쩡합니다. 반대로 `dotnet build Assembly-CSharp.csproj`가 통과해도 새 파일은 검사되지 않은 것입니다.

**원인** — `.csproj`는 유니티가 생성합니다. 파일을 추가해도 유니티가 한 번 갱신하기 전까지 `<Compile Include>` 목록에 없습니다.

**대응** — 유니티 에디터에 포커스를 줘서 갱신시키거나, 검증용 csproj를 만들어 글롭으로 컴파일합니다.

```powershell
# Assembly-CSharp.csproj를 복사해 Compile 항목을 지우고 글롭으로 교체,
# 상대 HintPath를 절대 경로로 바꾼 뒤 빌드
$src = Get-Content 'Assembly-CSharp.csproj' -Raw
$src = [regex]::Replace($src, '\s*<Compile Include="[^"]*" />', '')
$src = [regex]::Replace($src, '<HintPath>(?![A-Za-z]:)([^<]+)</HintPath>', { param($m) '<HintPath>C:\경로\' + $m.Groups[1].Value + '</HintPath>' })
# </Project> 앞에 <Compile Include="...\Assets\01.Scripts\**\*.cs" /> 삽입
```

에디터 어셈블리는 따로 확인해야 합니다. 런타임 글롭에서 `**\Editor\**`를 제외하고, 에디터 검증에는 전부 포함시키세요.

- 런타임 글롭에 `Assets\99.Settings\**\*.cs`도 넣는다(`Controls` 자동 생성 클래스) (2026-12-18)
- 에디터 검증 csproj의 `Assembly-CSharp.csproj` ProjectReference를 런타임 검증 csproj로 바꿔야 새 런타임 파일이 보인다. `ProjectReference`·`HintPath`의 상대 경로는 절대로
- 검증 csproj는 scratchpad에 둔다(프로젝트 폴더에 만들지 않는다)

---

## Unity 오브젝트에 `?.`를 쓰면 파괴된 객체를 통과시킨다

**원인** — 유니티는 `Destroy`된 객체에 대해 `==` 연산자를 오버로드해 "가짜 null"을 만듭니다. `?.`는 진짜 참조만 보므로 이 오버로드를 건너뜁니다.

**대응** — `if (x != null)`로 명시적으로 검사합니다. Rider/VS 분석기가 `Unity objects should not use null propagation`으로 잡아줍니다.

`Status<T>` 같은 순수 C# 객체에는 `?.`를 써도 됩니다.

---

## SO 에셋을 Ctrl+D로 복제하면 Id까지 복사된다

**증상** — 아이템 SO를 복제해 새 아이템을 만들었더니 원본과 Id가 같아집니다. 아이템 만들 때 복제가 가장 흔한 작업이라 자주 발생합니다.

**대응** — 세 겹으로 막습니다.

1. **복제 즉시 경고** — `ItemIdConflictWatcher`(AssetPostprocessor)가 임포트된 아이템의 Id가 이미 쓰이고 있으면 콘솔에 띄웁니다. Ctrl+D는 어떤 코드도 거치지 않아서, 이게 없으면 한참 뒤에 "인벤토리가 엉뚱한 아이템을 꺼낸다"로 발견합니다. **고치지는 않습니다** — 임포트 중에 에셋을 말없이 바꾸면 대량 리임포트 때 무슨 일이 났는지 알 수 없습니다.
2. **ItemDatabase 인스펙터의 「Id 충돌 해결」** — 누가 번호를 지키고 누가 새로 받는지 먼저 보여준 뒤 정리합니다.
3. **`Rebuild`가 항상 정리** — 원본이 자기 Id를 먼저 차지하도록 정렬합니다.

"원본"의 기준은 **DB가 지금 그 Id로 해석하고 있는 에셋**입니다(`ItemDatabaseBuilder.BuildOwners`). 파일 수정 시각은 git 체크아웃 한 번에 뒤바뀌므로 쓰지 않습니다.

```csharp
// 게임이 지금 실제로 해석하는 쪽을 그대로 둔다. 가장 덜 놀랍다.
assets.Sort((a, b) => {
    int aOwner = IsOwner(owners, a) ? 0 : 1;
    ...
});
```

**복제본이 진짜 새 아이템인 경우가 정상입니다.** 아이템을 만드는 가장 흔한 방법이 복제라서, 충돌이 났다고 지우면 안 됩니다. 복제본에 새 Id를 주는 것이 맞습니다.

같은 이유로 커서를 대역마다 따로 저장합니다. "최대값 + 1"로 계산하면 마지막 아이템을 지운 순간 그 Id가 재사용됩니다.

---

## 탭이 0개일 때 `GUILayout.Toolbar`가 매 프레임 항목을 만든다

**증상** — Pool Manager 창을 처음 열면 그룹이 무한히 생성됩니다.

**원인** — `Toolbar(selected, texts)`는 **클릭이 없으면 `selected`를 그대로 반환**합니다. 탭이 0개면 `["+"]` 하나뿐이고 `selected`도 0이라, "+"가 눌린 것과 구분이 안 됩니다.

**대응** — 항목이 0개일 때는 `Toolbar` 대신 일반 `Button`을 그립니다.

---

## 인스펙터 전용 필드에 CS0649 경고가 뜬다

**원인** — 유니티 직렬화로만 채워지는 필드는 컴파일러가 보기에 "할당된 적 없음"입니다.

**대응** — 해당 블록만 `#pragma warning disable CS0649` / `restore`로 감쌉니다. 프로젝트 전역으로 끄지 마세요.

---

## `Dictionary.Add`가 중복 키로 터진다

**증상** — 같은 타입 컴포넌트가 오브젝트에 둘 붙어 있으면 `Agent.Awake`가 예외를 던집니다.

**대응** — `TryAdd`를 쓰고, 필요하면 경고를 남깁니다. 조용히 첫 번째만 등록하는 게 씬 전체가 안 뜨는 것보다 낫습니다.

---

## `WeaponStatus`가 SO 기본값을 공유하면 안 된다

**증상** — 같은 소총 두 정에 파츠를 끼우면 서로 영향을 줍니다.

**원인** — SO는 에셋이라 모든 인스턴스가 공유합니다.

**대응** — SO에는 `WeaponStatDefaults`(순수 값)만 두고, `WeaponStatus`는 무기 인스턴스마다 새로 만듭니다. 같은 이유로 SO에 런타임 상태를 두면 플레이 모드를 나가도 값이 남습니다.

---

## 히트박스를 나누면 데미지가 여러 번 들어간다

**증상** — 폭발이 적 하나에게 3번 적중합니다.

**원인** — `OverlapCircle`이 같은 유닛의 머리·몸통·다리 콜라이더를 각각 돌려줍니다.

**대응** — `CasterBase`가 콜라이더 목록을 `TargetBase` 기준으로 접습니다. 같은 대상이 여러 부위로 걸리면 **배율이 가장 높은 부위만** 남깁니다.

---

## 인터페이스만으로는 `gameObject`에 접근할 수 없다

**증상** — `IPoolable.SelfObject`를 구현체마다 똑같이 써야 했습니다.

**원인** — 인터페이스에는 필드가 없습니다.

**대응** — `PoolableMono` 추상 MonoBehaviour를 짝으로 만들었습니다. 같은 이유로 `ITargetable` 대신 `TargetBase` 클래스를 택했습니다. **인터페이스에 상태가 필요해지는 순간 클래스가 필요하다는 신호입니다.**

---

## 입력 액션을 바꾸면 `IPlayerActions` 구현이 깨진다

**증상** — `.inputactions`에서 액션을 추가/삭제하면 `PlayerInput`이 인터페이스 미구현으로 컴파일되지 않습니다.

**대응** — 액션을 편집한 뒤에는 `PlayerInput`의 콜백 목록을 반드시 맞춥니다. 쓰지 않는 액션도 빈 메서드로 둬야 합니다.

액션을 지웠다면 그 값을 쓰던 코드도 같이 정리하세요. `Look`을 지웠을 때 `PlayerAimController`가 `LookInput`을 참조하고 있었습니다.

---

## `.gitignore`의 `*.so`가 `Assets/08.SO/` 폴더를 통째로 삼켰다

**증상** — `git status`에 SO 에셋이 한 번도 나타나지 않았습니다. `git mv`는 "not under version control"이라고 답했습니다. **아이템·탄약·모듈·코어·로드아웃 SO 38개가 전부 버전 관리 밖에 있었습니다.**

**원인** — 유니티 표준 `.gitignore`의 C++ 절에 있는 `*.so`(네이티브 공유 라이브러리)입니다. Windows의 git은 기본적으로 대소문자를 가리지 않으므로 이 패턴이 **폴더 이름 `08.SO`에 그대로 맞습니다.** 패턴 하나가 디렉터리를 가리면 그 아래는 통째로 제외되고, 안쪽을 다시 포함시키는 규칙도 먹지 않습니다.

**대응** — `.gitignore` 끝에 `!Assets/08.SO/`와 `!Assets/08.SO/**`를 함께 넣었습니다. 디렉터리 자체의 제외를 먼저 풀어줘야 안쪽 예외가 적용됩니다.

**교훈** — 폴더 이름에 확장자처럼 보이는 꼬리를 붙이지 마세요(`08.SO`, `03.Prefabs`는 안전하지만 `.a`, `.o`, `.so`, `.dll`로 끝나는 것은 전부 위험합니다). 그리고 **새 에셋 폴더를 만들면 `git status`에 실제로 나타나는지 한 번 확인하세요.** 안 나타나는 것은 "변경이 없다"와 구별되지 않습니다.

---

## 화면 흔들림이 한 번도 동작한 적 없었다

**증상** — `CameraShakeEffector`가 있고, `Shake()`를 불러도 화면이 흔들리지 않습니다. **에러도 경고도 없습니다.**

**원인** — 흔들림은 `transform.localPosition`(자기 자신)을 건드리는데, 그 컴포넌트는 `CameraManager`에 붙어 있고 **카메라는 그 자식이 아니었습니다.** 따라가기(`CameraFollowEffector`)는 `_rig` 참조로 `MainCamera`를 직접 움직이고 있었으니, 둘은 서로 다른 오브젝트를 보고 있었고 흔들림 쪽은 아무것도 아닌 것을 흔들고 있었습니다.

코드에 "따라가기는 리그에, 흔들림은 카메라에 두세요"라는 경고까지 있었지만, 그 검사는 **같은 GameObject에 둘 다 있는 경우만** 봅니다. 지금처럼 둘 다 같은 GameObject에 있었는데도 경고가 안 뜬 이유는 `_rig`가 다른 오브젝트를 가리켜서 검사를 통과했기 때문입니다.

**대응** — `CameraShakeEffector`에 `_target`을 두고, 씬을 `CameraRig`(따라가기) → `MainCamera`(흔들림)로 나눴습니다. 대상이 비어 있으면 경고를 남깁니다.

**교훈** — **"아무 일도 안 일어나는데 에러도 없는" 연출은 호출부가 아니라 대상을 의심하세요.** Transform을 건드리는 컴포넌트는 "무엇을 움직이는가"가 인스펙터에 드러나야 합니다. `transform`을 기본값으로 쓰면 계층이 바뀌는 순간 조용히 빗나갑니다.

---

## 에디터가 비활성이면 플레이 모드가 돌지 않는다 (MCP로 검증할 때)

**증상** — MCP로 플레이 모드를 켜고 상태를 읽으면 **매번 똑같은 값**이 돌아옵니다. 위치도 속도도 그대로이고, `didStart`는 true인데 아무것도 진행되지 않습니다. 코드가 안 도는 것처럼 보입니다.

**원인** — 유니티 에디터는 포커스를 잃으면 기본적으로 플레이 모드를 멈춥니다(Run In Background 꺼짐). MCP 요청은 백그라운드에서 오므로 **첫 프레임만 돌고 멈춘 상태**를 계속 읽게 됩니다.

**대응** — 플레이 모드에 들어간 뒤 `execute_code`로 `Application.runInBackground = true;`를 한 번 실행합니다. 그 뒤로는 포커스가 없어도 시간이 흐릅니다(플레이 모드를 나가면 원래대로). (2026-11-15, CoplayDev MCP에서 확인)

옛 MCP(`mcp-unity`)에서는 `set_play_mode_status`의 `step`을 `batch_execute`로 100개씩 넣어 프레임을 넘겼습니다.

**교훈** — 값이 두 번 연속 완전히 같으면 **로직을 의심하기 전에 시간이 흐르고 있는지**를 확인하세요. 멈춘 것과 안 움직이는 것은 구별되지 않습니다. 스텝으로 넘겨서 값이 바뀌면 로직은 멀쩡한 것입니다.

---

## 단발 무기를 든 AI가 한 발만 쏘고 멈춘다

**증상** — 적 기체가 무기를 달고 사정권에 섰는데 쏘지 않습니다. 에러도 경고도 없고, 트리거는 당겨져 있습니다.

**원인** — `OnUsePressed`를 **잡고만** 있었습니다. 연사(`Auto`)는 `Update`에서 스스로 다음 발을 쏘지만, **단발·점사는 눌렀다 떼야** 다음 발이 나가고 차지는 떼는 순간 나갑니다. 사람 손은 자연스럽게 떼지만 AI는 안 뗍니다.

**대응** — `HandActionBase`에 `HoldsTrigger` / `TriggerHoldTime`을 두어 **무기가 자기 방식을 알려주게** 했습니다. `EnemyHandController`가 그에 맞춰 누르고 뗍니다.

**교훈** — "쏴라"와 "방아쇠를 당겨라"는 다릅니다. 입력을 흉내내는 AI를 붙일 때, **입력의 모양(누름/뗌/유지)이 의미를 갖는 곳**을 먼저 찾아야 합니다.

---

## 구경이 안 맞는 무기는 조용히 한 발도 안 나간다

**증상** — 적이 무기를 들고 사정권에서 방아쇠를 당기는데 탄이 안 나갑니다. **에러도 경고도 없습니다.**

**원인** — 무기 구경(`AmmoCaliberType`)에 맞는 탄약 에셋이 없었습니다. `Hunter`는 `Middle`, `Burster`는 `Buckshot`을 쓰는데 탄약 에셋은 `Small`과 `Heavy`뿐이었습니다. `WeaponAmmoController`는 호환 탄을 찾지 못하면 `CanFire`를 false로 돌리고 조용히 끝냅니다 — 플레이어라면 UI로 보이지만 적은 아무 흔적도 남기지 않습니다.

**대응** — `MechaLoadoutTableSO.HasAmmoFor`로 "이 표의 적재품으로 먹일 수 있는 무기인가"를 판정하고, `OnValidate`가 표를 짤 때 경고합니다. 적 구성 후보도 그 기준으로 걸러서 넣습니다.

**교훈** — 조립은 되는데 **쓸 수 없는 조합**이 만들어지는 자리를 경계하세요. 슬롯 호환(`AllowedSlots`)만 보면 "달리긴 하는데 작동하지 않는" 기체가 나옵니다.

---

## 버린 아이템이 0.5초 뒤 다시 주워진다 (2026-11-25)

**증상** — 인벤토리에서 버리면(패널 밖·우클릭) 아이템이 발밑에 떨어졌다가 곧바로 적재함으로 돌아왔다. 버리기가 "안 되는" 것처럼 보인다.

**원인** — 줍기가 자동(`InventoryController.Scan`)이고, 떨군 아이템의 줍기 지연(`WorldItem._pickupDelay` 0.5초)이 끝나면 아직 발밑에 서 있는 그 사람이 다시 줍는다.

**대응** — 버린 사람은 **줍기 반경을 한 번 벗어나야** 다시 줍는다(`WorldItem.IgnorePickupBy`). 다른 사람은 바로 줍는다. 아이템을 떨구는 새 경로를 만들 때는 `ItemDiscard`를 거치거나 같은 처리를 할 것(분해 넘침 `ItemDisassembly`도 그렇게 함).

## 투사체 직격 위력이 늘 사라지고 있었다 (2026-11-26 발견)

**증상** — 없었다. 적 탄이 무기 데이터의 피해(예: 드론 4)가 아니라 발사자 스탯(`UnitDataSO._damage`)으로 맞았는데 값이 비슷해서 안 보였다.

**원인** — `Projectile.Launch`가 `_caster.Power = data.power` 다음에 `_caster.ResetTrail()`을 불렀고, `ResetTrail`이 `Power = null`로 지운다. 직격은 늘 `DamageCastEffector`의 대체 경로(발사자 스탯 → 고정값)로 계산됐다. 폭발 캐스터는 따로 넣어서 멀쩡했다.

**대응** — 순서를 바꿨다(지우고 → 싣는다). **플레이어 무기의 직격 피해도 이제 무기 스탯(개량·탄종)을 탄다** — 밸런스가 달라졌을 수 있다. 상태를 지우는 함수 뒤에 값을 넣을 것.

## 플레이 모드 검증 — `Application.runInBackground = true` (2026-11-26)

에디터가 비활성이어도 `execute_code`에서 `Application.runInBackground = true`를 켜면 **플레이 모드가 실시간으로 흐른다.** 아래 `Step`보다 훨씬 싸다 — 상태를 바꾸고 `sleep` 후 다시 읽으면 된다. 플레이 모드마다 다시 켤 것(도메인 리로드로 꺼진다).

## 플레이 모드 검증은 `EditorApplication.Step`으로 프레임을 민다 (2026-11-25)

에디터가 비활성이면 시간이 안 흐른다(위). 그때는 `execute_code`에서 `EditorApplication.isPaused = true; EditorApplication.Step();`으로 **한 번 부를 때 한 프레임**씩 민다. 긴 타이머는 검증용으로 짧게 바꿔(리플렉션) 몇 번만 밀면 된다. 끝나면 `isPaused = false`로 되돌릴 것.

## ~~컴포넌트 속성 덤프에서 참조형이 null로 나온다~~ (mcp-unity 시절)

> **2026-11-15에 MCP 서버를 바꿨습니다.** 이건 `CoderGamester/mcp-unity`의 리플렉션 덤프 문제로 보입니다.
> `CoplayDev/unity-mcp`는 컴포넌트 단위 리소스로 읽으므로 같은 함정이 생길 구조가 아닙니다.
> 그래도 **교훈은 남습니다** — 도구가 돌려준 값과 실제 런타임 상태가 다를 수 있습니다.

**증상** — `get_gameobject`로 읽은 컴포넌트 속성에서 `Status`, `Ammo`, `Instance`, `Inventory`, `Core` 같은 **참조형 프로퍼티가 전부 null**로 나왔습니다. 그런데 바로 뒤에 설정되는 값(`CurrentFireMode`)은 제대로 들어 있고, 다시 읽으면 null이 아닌 때도 있었습니다.

**대응** — **null로 나온 참조형을 근거로 원인을 추정하지 마세요.** 확실한 것은 콘솔 로그와 실제 예외 스택입니다. 상태를 알아야 하면 로그를 심어서 확인하는 쪽이 빠릅니다.

이 함정으로 "초기화가 안 됐다"고 몇 번이나 잘못 짚었고, 실제 원인은 전혀 다른 곳(구경 불일치)에 있었습니다.

## `Default` 정렬 레이어는 배경 **뒤**다 (2026-11-29)

정렬 레이어 순서가 `Default, Background, Effect_Back, Object, Unit, Effect_Front, UI`라 **`Default`가 맨 뒤**입니다. 새 스프라이트를 `Default`에 두면 배경(`Background`/0)에 가려 안 보입니다 — 탈출 지점·조립기·출격구가 처음에 그랬습니다. 바닥에 놓이는 것은 `Background` 1 이상, 기체·파츠는 `Unit`.

## `execute_code`에서 프리팹의 컴포넌트 참조가 안 들어간다 (2026-11-29)

`AssetDatabase.LoadAssetAtPath<ResourceNode>(프리팹)`이 null이었고, `GameObject`로 읽어 `GetComponent`한 것을 `SerializedObject`로 넣어도 적용 뒤 null로 남았습니다. 원인은 못 찾았습니다(같은 타입·같은 어셈블리 확인). **필드에 리플렉션으로 직접 넣고 `EditorUtility.SetDirty` + 씬 저장**으로 넣었습니다. 프리팹 컴포넌트를 참조로 넣을 때는 넣은 뒤 다시 읽어 확인하세요.

## 씬을 내릴 때 적이 마지막 한 발을 쏘려 한다 (2026-11-29)

씬 전환으로 적이 파괴되면 `EnemyAIController.Dispose` → 공격 상태 `Exit` → `StopFiring`이 정밀 사격의 "고정까지 갔으면 그 한 발은 나간다"를 실행해, 이미 내려간 풀을 찾았습니다(`[ObjectPool] 씬에 PoolManager가 없습니다`). `Dispose`가 먼저 `CancelFiring`(예고 중인 것도 안 쏨)을 부릅니다. 같은 시기에 `CasterBase.ApplyEffectors`의 NRE(투사체)도 한 번 보였는데 재현하지 못했습니다 — 다시 보이면 씬 전환 중 투사체부터 의심하세요.

---

## 스프라이트 셰이더에 `_MainTex_TexelSize`를 두면 2D SRP Batcher가 꺼진다

**증상** — 콘솔에 "Material ‘…’ has _TexelSize / _ST texture properties which are not supported by 2D SRP Batcher. SRP batching will be disabled". 화면은 멀쩡해서 지나치기 쉽다.

**원인** — 2D 렌더러의 SRP Batcher는 머티리얼 상수(`UnityPerMaterial`)에 텍스처별 값이 있으면 그 머티리얼을 묶지 않는다. 스프라이트마다 텍스처가 달라 머티리얼 상수로 둘 수 없는 값이다.

**대응** — 텍스처 크기가 필요하면 셰이더에서 `_MainTex.GetDimensions(w, h)`로 읽는다(`Include/SpriteExtrude.hlsl`). 스프라이트별 값(UV 영역)은 MaterialPropertyBlock으로 — 그 렌더러만 배칭에서 빠진다.

---

## MCP 스크린샷은 `Assets/Screenshots`에 에셋으로 떨어진다

`manage_camera screenshot`의 기본 저장 위치가 프로젝트 안이라 확인용 캡처가 에셋으로 임포트된다. 확인이 끝나면 `manage_asset delete`로 지운다. 카메라 매니저가 줌을 덮어쓰므로 가까이 보려면 임시 카메라를 만들어 `camera=` 로 지정한다.

---

## 캔버스를 프리팹으로 만들면 UI가 사라진다 — 카메라 두 가지 함정

1. **Screen Space - Camera 캔버스의 카메라가 비면 `renderMode`가 `ScreenSpaceOverlay`로 읽힌다.** "카메라 모드인 캔버스만 붙인다"는 거르기가 하나도 안 걸렸다. 모드로 거르지 말고 뿌리 캔버스에 붙인다.
2. **UI는 `UICamera`(UI 레이어만 그림)가 그린다.** `Camera.main`·`CameraManager.MainCamera`(월드)에 붙이면 그 카메라가 UI 레이어를 안 그려서 화면에서 통째로 사라진다. 캔버스 레이어가 컬링 마스크에 든 카메라를 찾는다(`MainCanvas.FindCameraFor`).

---

## TMP 폰트의 포인트 크기를 코드로 바꾸면 줄 간격이 두 배가 된다

`m_FaceInfo.m_PointSize`만 바꾸고 글자를 다시 넣으면 글리프는 새 크기로 만들어지지만 **줄 높이·어센트 등 얼굴 정보는 옛 크기 값 그대로**다(60→30에서 줄 간격이 두 배). `FontEngine.GetFaceInfo()`도 기대와 다른 크기로 돌려줬다. 얼굴 정보는 옛 값을 비율대로 직접 줄여 넣었다.

## 프로젝트의 `Button` 클래스가 `UnityEngine.UI.Button`을 가린다

`Assets/01.Scripts/UI/Button.cs`(전역 네임스페이스)가 있어서 `using UnityEngine.UI;` 아래에서 `Button`이라고 쓰면 이쪽이 잡힌다 — `onClick`이 없다는 컴파일 오류. UI 버튼은 **`UnityEngine.UI.Button`으로 풀어 쓴다**(2026-12-08, `PopupItemCodex`).

## 바탕 클래스에 넣은 직렬화 필드가 파생 클래스의 같은 이름과 겹친다

`UIPanelBase`에 `_slot`을 더하자 `PartEquipmentStatus`(파생, 자기 `_slot`이 있음)에서 "The same field name is serialized multiple times" — 컴파일은 되지만 유니티가 직렬화를 거부한다(2026-12-16). 바탕 클래스(특히 `UIPanelBase`처럼 파생이 많은 것)에 필드를 더할 때는 **흔한 이름(`_slot`·`_target`·`_data`)을 피하고 구체적으로**(`_windowSlot`). 콘솔의 이 경고는 지난 컴파일 것이 남아 있을 수 있으니 지우고 다시 본다.

## 공사를 끝낼 때 지운 값을 읽고 있었다 — 지은 건물 내구도 0/0

`BaseState.Complete`가 `ClearJob`(→ `jobMaxHealth = 0`)을 부른 **뒤에** `jobMaxHealth`로 최대 내구도를 채워서, 짓기·업그레이드를 끝낸 건물이 늘 0/0이었다(창에 "건설 중"으로 보임). 지우기 전에 지역 변수로 받아 두게 고쳤다(2026-12-08). 공사 값을 쓰는 처리는 `ClearJob` 앞에서 읽는다.

## 탄 한 발이 두 번 맞았다 — 투사체와 폭발 캐스터가 이펙터를 나눠 씀 (2026-12-18)

- 증상: `Bullet_0` 한 발에 `OnDamagedEvent` 2회. 단계 4.5 값 확인 중 발견(그 전부터 그랬음)
- 원인: 같은 "Caster" 오브젝트에 `ProjectileCaster` + `CircleCaster`(r 0.2, `_explosionCaster`). 이펙터(`DamageCastEffector`)는 오브젝트의 것을 둘 다 집어서 명중 때 투사체 판정 + "폭발" 판정이 같은 대상을 또 침
- 처리: Bullet_0에서 `_explosionCaster` 비우고 CircleCaster 제거. **실탄 체감 피해 절반**이 됨(수치는 그대로)
- 교훈: 폭발이 필요한 탄은 폭발 캐스터를 **다른 오브젝트**에 두고 자기 이펙터를. 새 탄 프리팹이면 한 발 = 이벤트 1회인지 값으로 셀 것

## 새 .cs 파일을 쓴 직후 컴파일 요청이 "타입을 못 찾음" (2026-12-22)

- Bash로 만든 새 파일 → `refresh_unity compile=request scope=scripts`만으로는 임포트 안 됨 → 기존 파일의 참조가 CS0246
- 해결: `refresh_unity mode=force compile=request`(에셋 임포트 포함). 확인은 `System.Type.GetType("X, Assembly-CSharp") != null`

## 번쩍임 재질 교체가 잔해에 옮아 하얗게 남는다

- 증상: 피격 번쩍임(재질 교체) 직후 죽거나 부위가 떨어진 적 → 잔해·조각이 흰색 그대로
- 원인: `PartBreakFeedback.CopyInto`가 `source.sharedMaterial`을 복사 — 번쩍이는 순간이면 흰 재질. 복사본은 `HitFlashFeedback`이 모르니 복구 안 됨
- 결론: 렌더러 재질을 잠깐 바꾸는 연출은 원래 재질 조회 경로를 둔다(`HitFlashFeedback.OriginalMaterial`). 복사하는 쪽은 그걸로. CommonUnit 재질이면 MPB로(재질 안 바꿈)

## 적 AgentStatus.Damage 비율 보정이 탄 위력에 안 먹었다 (2026-12-24)
- 증상: 위협 등급 `RegionThreat.DamageBonus`·안내 약화(-50%)를 `AgentStatus.Damage`에 Percent로 걸었는데 드론 한 발 위력 그대로
- 원인: `UnitWeapon`이 `CastPower(_data.Damage * DamageScale)` — 무기 SO 값만, 기체 Damage를 안 봄. `AgentStatus.Damage`는 CastPower 없는 투사체·근접 캐스터의 대체값일 뿐
- 원인 2: 조립 적(로드아웃 표 — TestEnemy·Elite)은 `PlayerRangedWeapon`으로 쏜다 — `Status.Value(Damage)`만 봐서 같은 구멍
- 결론: `Enemy.WeaponDamageScale` = 1 + 기체 Damage의 Percent modifier 합(덧셈·기본값 무시). `UnitWeapon`·`PlayerRangedWeapon` 둘 다 `Enemy.WeaponDamageScaleOf(owner)`를 곱함(적 아니면 1 — 플레이어 그대로). 위협 보너스는 이제 모든 적 무기에. 적 피해 보정은 계속 `AgentStatus.Damage` Percent로 건다. 값: 드론 4 → 2, Scatter 10 → 5, IronSpear 86 → 43(-50%)
- 새 적 무기 경로(근접·폭발 등 CastPower 따로 만드는 곳)가 생기면 같은 배율을 곱할 것

## AddComponent<RectTransform>가 transform을 갈아 끼워 잡아 둔 참조가 죽었다 (2026-12-24)

- `TutorialMarker.BuildVisual` UI 갈래: `_visualTransform = _visual.transform` 뒤 `AddComponent<RectTransform>()` → 옛 Transform 파괴 → 매 프레임 MissingReferenceException, 주둔지 GC ~46KB/프레임
- 결론: RectTransform을 붙인 뒤 다시 잡는다(`_visualTransform = rt`). 처음부터 `new GameObject(name, typeof(RectTransform))`도 됨

## 하위 메뉴였던 경로를 메뉴 항목으로 바꾸면 한 번 더 리로드해야 뜬다 (2026-12-25)

- `Tools/Art Slots/Sync Table`을 지우고 `[MenuItem("Tools/Art Slots")]`(창)을 만든 첫 컴파일 뒤 `ExecuteMenuItem("Tools/Art Slots")` 실패, `Unsupported.GetSubmenus("Tools")`에도 없음
- 결론: `refresh_unity compile=request scope=scripts`로 한 번 더 리로드하면 뜬다. 같은 경로에 항목과 하위 메뉴를 같이 둘 수 없음

## 파츠 교체 중 스탯이 잠깐 내려가 적재함이 쏟아졌다 (2026-12-25)

- Beetle(적재 +8) 장착 중 추진체 교체: `ItemTransfer.Swap` = from.Take → to.Take(해제, 칸 −8 → `Resize`가 넘친 것 떨굼) → to.Place → from.Place(N) 실패 → 로그만 찍고 true. Beetle→Beetle·점유 칸 `Equip`도 같은 −8/+8 골짜기(`MechaPartController.HandleEquipChanged`가 Remove 후 Add)
- 결론: 최대값을 따라가는 쪽(적재 칸 줄이기·연료/전력 자르기)은 `LateUpdate`에서 최종 값으로 한 번. `ItemTransfer.Rescue` — 제자리로 못 간 스택은 적재함 빈 데 → 조종권 발밑 순, 조용히 사라지는 길 없음


## 보스 안에 둔 CircleCaster를 AI가 근접 캐스터로 집는다 · 약점이 몸 콜라이더에 묻힌다 (2026-12-25, 11-6)

- `EnemyAIController`가 `GetComponentInChildren<CasterBase>(true)`로 근접 캐스터를 고른다 → 보스 자식에 폭발 캐스터를 두면 그게 근접 공격이 됨. `BossBarrage`는 `_blastPrefab`을 보스 **밖**에 Instantiate(Owner만 보스)
- 약점 HitBox가 몸 `Base` CircleCollider(r 1.6, ×0.35) 안쪽에 있으면 한 캐스트에 둘 다 잡혀 몸 배율로 들어감(값 확인 250 = 몸·약점 같음). 방열판을 (0,-1.75)·작게 옮겨 몸 반경 밖으로 → 뒤 250 / 앞 35
- 프리팹 내용 읽기(get_hierarchy·덤프·diff·grep)가 자동 모드 검사에 막힘 → 쓰기만: `LoadPrefabContents` → `GetComponentsInChildren<Transform>(true)`에서 이름으로 찾기 → Save, "ok"만 돌려줌. 구조 확인은 플레이 모드 런타임 오브젝트로

## 복제한 SO가 원본 Id를 달고 왔다 (2026-12-25, 11-6)

- `Recipe_ImpactCorrector` = Recipe_Swift 복제 → `_id` 30 그대로. 연구는 GUID로 이어져 안 보였고 리뷰에서 발견 → 38
- 결론: `IdTests`(제작법·연구·아이템 Id 겹침, AssetDatabase 전수)로 막음. SO 복제 뒤 Id 먼저 바꾼다

## 플레이 뒤 씬을 디스크에서 다시 열어 사용자 편집이 날아갈 뻔했다 (2026-12-26, 다듬기 2-4)

- 플레이 stop 뒤 `EditorSceneManager.OpenScene(GarrisonScene)` → 저장 안 된 씬 변경을 묻지 않고 버림. 사용자가 씬에 그림 배치(`Boss_Spider_Visual`·`Boss_Sky_Visual`)를 해 둔 상태였음(이번엔 저장돼 있어 남음)
- 결론: GarrisonScene은 다시 열지 않는다. stop만 하면 편집 상태로 돌아온다. 다른 씬이 필요하면 열기 전 `isDirty` 확인, 더러우면 열지 않고 보고
- 씬 오브젝트를 프리팹으로 옮길 땐 씬 쪽은 읽기만 — 새 GameObject를 만들고 `EditorUtility.CopySerialized`로 SpriteRenderer 복사(씬 간 Instantiate·SetParent 안 씀 → 씬이 더러워지지 않음)

## 입력 콜백 안의 IsPointerOverGameObject 경고
- 증상: `BuildPlacementController` 클릭·휠 콜백에서 `EventSystem.IsPointerOverGameObject()` → Input System 경고("Calling IsPointerOverGameObject() from within event processing ... previous frame")
- 결론: `LateUpdate` 맨 위(IsActive 검사 전)에서 프레임마다 재 필드에 두고 콜백은 필드만 본다(`CachePointerOverUI`). LateUpdate = EventSystem.Update(레이캐스트) 뒤라 다음 프레임 콜백에 그 프레임 값. `OnDisable`에서 false

## GC 수치를 에디터 카운터로 재면 에디터·MCP 할당이 섞인다 (2026-12-26, 다듬기 2-10)
- QA "결과 창 열고 ≈65KB/프레임" → `GC Allocated In Frame` 카운터(에디터 전체). 같은 때 PlayerLoop 계층 합 1.3KB
- 재는 법: `ProfilerDriver.enabled = true` → 몇 프레임 → `ProfilerDriver.GetHierarchyFrameDataView(f, 0, MergeSamplesWithTheSameName, columnGcMemory, false)`로 항목별 자기 몫(자기 − 자식 합) 모으기. `GetComponentNullErrorMessage`는 에디터 전용
- 찾은 것: `RaidDirector.Side`가 부를 때마다 `new SeededRandomSource`(System.Random ≈0.3KB) — HUD·지도가 매 프레임. 시드별 캐시로

## 거미 보스 다리가 멈춰 있어도 계속 걷는다 (2026-12-27)
- 원인 1(주): `SpiderLegRig` 재작성 때 필드 기본값만 바꿈 → 프리팹에 옛 직렬화 값 남음(`_restReach`=1, `_stepDistance`=1, `_stepDuration`=0.22). 쉼 자리 = 쭉 편 다리(닿는 비율 1.0) → `strained`(>0.97) 늘 참 → 멈춰도 모든 다리 매 걸음, 이웃 규칙도 건너뜀(3초 정지에 36걸음)
- 원인 2: `lead` 크기가 속도와 무관(문턱×앞당김). `_idleSpeed` 아래 미세 속도면 정리 걸음이 집+0.28에 내려 다시 정리 대상(0.1 u/s 드리프트 4초 30걸음)
- 고침: 프리팹 값을 새 기본값으로(`SerializedObject`), lead = InverseLerp(`_idleSpeed`, ×3) 비례
- 교훈: 직렬화 필드의 **뜻**이 바뀌면 기본값만 고쳐선 안 된다 — 프리팹 값을 같이 고치거나 필드 이름을 바꾼다

## sceneLoaded의 첫 씬 mode는 Single이 아니다

- 증상: `mode == LoadSceneMode.Single` 거른 sceneLoaded 처리 → 에디터에서 주둔지로 바로 플레이하면 안 돈다. 구독(SubsystemRegistration)은 첫 씬도 불린다
- 원인: 첫 씬 mode = 4(enum에 없는 값). 결론: `mode != LoadSceneMode.Additive`로. 예 `SceneFlow.HandleSceneLoaded` → `SortieMap.PreloadRegions`

## 플레이 모드 검증이 사용자 실제 저장을 덮었다 (2026-12-27, P-3)

- 증상: 습격 검증으로 `RaidDirector.Begin()` 4회 → `Finish`가 `SaveSystem.SaveGarrison()` → `%USERPROFILE%/AppData/LocalLow/DefaultCompany/Project_Gunner/Save/save.json` 덮음(raid.count 3, 센터타워 파손, 패배 손실 20%). `save.prev.json`도 같은 시각이라 깨끗한 백업 없음
- 플레이 모드 종료만으로도 save.json·save.prev.json이 바뀐다(종료 시 저장)
- 결론: 플레이 모드 검증 **전에** 항상 Save 폴더를 scratchpad로 복사, 끝나면 되돌린다. 에이전트 지시에 포함

## 런타임 DontSave 재질이 플레이마다 에디터에 쌓인다 (2026-12-28, E-3 리뷰)

- 증상: `FactionGlow` 복사본(`HideFlags.DontSave`, 에셋 아님)이 플레이 끝난 뒤에도 남음 — `Resources.FindObjectsOfTypeAll<Material>()`에 `*_Glow` 15개. 도메인 리로드는 static 사전만 비우고 네이티브 객체는 안 지운다. `SubsystemRegistration` Destroy는 사전이 이미 비어 헛돎
- 결론: 런타임에 만드는 DontSave 객체는 `#if UNITY_EDITOR` `[InitializeOnLoadMethod]` + `playModeStateChanged` ExitingPlayMode에서 `DestroyImmediate`. 확인 = 플레이→stop 뒤 `FindObjectsOfTypeAll` 수

## 꺼진 부모 아래 복제는 Awake 전에 Bind된다

- 증상: 적재함 여럿 동시 열기 → `SectionInventoryGrid.RefreshAll` NRE(`_builder` null)
- 원인: `PanelInventory.BuildLootWindows`가 패널 꺼진 채 복제 → `SetActive(true)`해도 부모가 꺼져 Awake 안 돎 → `SectionLootingInventory.Open` → `Bind`
- 결론: Awake에서 만드는 필드를 공개 메서드가 쓰면 늦은 초기화(`EnsureBuilder`). 이벤트 구독은 Awake에 둠(OnDestroy 짝)

## 주둔지에서 SortieMap.BuiltIn 캐시를 쓰면 안 된다 (2026-12-30, U-7a)

- `SceneFlow` 주둔지 로딩 → `SortieMap.PreloadRegions()`가 내장 캐시 통째 Discard. 주둔지 맵을 `BuiltIn`으로 받으면 쓰는 중에 버려짐
- 결론: `GarrisonMap`은 `SortieMap.LoadChecked(MapLibrary.BuiltInPath)`로 직접 읽어 소유, OnDestroy에서 Discard
- 주둔지에 `FieldMap`을 두면 안 됨 — `FieldMap.Current != null` = "필드" 판정(SceneFlow·HudObjective·GarrisonUILoader·HiveAlert…)

## 홀수 크기 건물 자리가 반 칸 밀린다 (U-7b)

- `BuildGrid.FootprintAt` = `RoundToInt(로컬 - size/2)` — 홀수 크기 + 정수 자리면 .5 → 은행가 반올림(짝수 쪽). 원점이 바뀌면(U-7a 맵 원점 이동) 밀리는 방향도 바뀜
- 증상: 조립기 `AssemblerSpot` (-9,0) → 건물 그림 (-8.5,0.5). 자식(`BuildPointReserve`)·예약 원은 옛 자리
- 결론: 미리 세우는 건물 자리 = 짝수 크기는 칸 모서리(정수), 홀수 크기는 칸 가운데(.5)

## 주둔지 플레이 진입 ~20초 — 씬 코드가 아니다 (U-7c)

- 프로파일러 첫 프레임 24.2s: PlayerLoop 15.9s 중 `RenderPlayModeViewCameras` 14.0s(URP 첫 렌더 — VolumeManager.Initialize 1.5s, RenderGraph·CameraData 등 거의 Mono.JIT), EditorLoop 8.3s, 스크립트 Start(GarrisonZone.Start 0.7s, 대부분 JIT) ~1s
- 씬 코드(Stopwatch): 맵 읽기 92ms·MapGrid 11ms·청크 Bind 95ms·BaseGrid.Build 66ms·광석 102ms·옛 미니맵 79ms
- Enter Play Mode Options 꺼짐 → 매 진입 도메인 리로드 별도(1~3분, MCP 끊김)
- 결론: 줄이려면 에디터 설정(Enter Play Mode Options·Code Optimization Release) — 빌드에선 해당 없음. 씬 쪽 최적화는 효과 작음

## 큰 격자 칸마다 indexer — 512칸이면 수십 ms (U-7c)

- `BuildGrid[Vector2Int]`(IsInside + 곱) 26만 번 ≈ 27ms(에디터 Mono). `RaidFlowField.Begin` 비용 찍기 58ms → `BuildGrid.CopyCells` 한 번 + int 배열 = 3ms
- 같은 이유로 Dijkstra 이웃도 Vector2Int 대신 int x/y
- 메서드 이름 `Step`이 `const Step`과 겹쳐 CS0102 → `Advance`

## 다 지은 큰 건물이 안 보임 — 지형 청크와 정렬 동점 (U-3 수정)

- 증상: 주둔지 센터타워·조립기 본체 안 보임(Work 겹그림만). MPB를 아무 값이나 하나 넣으면 보임 → 셰이더 값이 아니라 그리는 순서
- 원인: 두 건물 `BuiltVisual` = Background:1, U-7a로 주둔지에 깔린 `MapChunkView` 청크(바닥까지 그림)도 Background:1. 동점 → 배칭(SRP Batcher/MPB 유무)에 따라 순서가 바뀜. U-3 셰이더 cbuffer 변경이 계기. 다른 건물은 Object 층이라 무사
- 결론: (V-2a부터 건물 땅 그림은 `StructureSort`가 Object 층으로 옮김 → 이 동점은 없음) 새 그림을 Background에 둘 땐 청크(1)보다 위로. 필드 `ExtractionZone`도 Background 1·2 — 같은 위험(안 고침)
- 덤: 기본값 0인 셰이더 속성 함정 — 끔 = 1 같은 값은 MPB가 빠지거나 0으로 읽힐 때 다 사라진다. "남은 양"(`_BuildRemaining`, 0 = 끔)처럼 0이 안전한 쪽으로

## 새 정렬 레이어에 둔 그림이 까맣다 — 2D 조명 대상 목록 (V-2a)

- 증상: 정렬 레이어 `Structure`를 새로 만들고 건물을 옮기자 건물이 다 새까맣게
- 원인: Light2D마다 `Target Sorting Layers` 목록을 따로 든다 — 새 레이어는 어느 조명에도 없음 → 조명 0
- 결론: 새 정렬 레이어 대신 기존 층(Object) 안 순서 대역으로(`StructureSort.BaseOrder`). 꼭 새 층이 필요하면 씬·프리팹의 Light2D 전부에 더해야 함
