using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 조종권. <b>플레이어 = 이것</b>, 기체(<see cref="Player"/>)는 타는 것이다. 플레이어마다 하나.
///
/// 기체 밖의 플레이어는 없다 — 늘 어떤 기체 안에 있거나, 기체가 없으면 아무것도 조종하지 않는다(조립기 화면).
/// 입력(<see cref="PlayerInput"/>)은 여기 붙어 있고, 탄 기체가 <see cref="Player.Input"/>으로 빌려 쓴다.
/// 입력은 조종권마다 한 벌 — 에셋(<see cref="_inputAsset"/>)의 사본을 만들고, 이 화면 주인(<see cref="_isLocal"/>)의 것만 장치를 읽는다.
/// 내린 기체는 입력이 끊겨 서 있는다 — 월드에 그대로 남는다(격납고에 세워 둔 기체).
///
/// HUD·카메라·인벤토리 화면은 기체를 직접 찾지 않고 <see cref="LocalMecha"/>를 보고,
/// 갈아타면 <see cref="OnLocalMechaChangedEvent"/>로 다시 붙는다.
///
/// <see cref="Local"/>은 "이 화면의 주인" 하나를 가리키는 표시용 포인터다. 상태는 각 조종권 인스턴스에 있다(RULES — 싱글턴에 플레이어별 상태 금지).
/// 멀티에서는 조종권이 여럿이고 <see cref="Local"/>만 하나다.
///
/// <b>씬을 건넌다</b>(주둔지 ↔ 필드, <see cref="SceneFlow"/>). 처음 뜬 조종권이 씬 밖(DontDestroyOnLoad)으로 나가 판 밖 상태(<see cref="Profile"/>)를 계속 든다.
/// 씬마다 조종권을 하나씩 놓아 둬도 된다 — 어느 씬에서 플레이를 시작해도 되게. 이미 건너온 조종권이 있으면 씬의 것은
/// 자기 <see cref="_startMecha"/>만 넘겨주고 사라진다. 도착한 씬의 기체에는 들고 온 기록(<see cref="PlayerProfile.Sortie"/>)을 입힌다.
/// </summary>
public class PlayerPilot : MonoBehaviour
{
    /// <summary>이 화면의 조종권.</summary>
    public static PlayerPilot Local { get; private set; }

    private static readonly List<PlayerPilot> s_all = new();

    /// <summary>살아 있는 조종권 전부. 멀티에서는 여럿.</summary>
    public static IReadOnlyList<PlayerPilot> All => s_all;

    /// <summary>이 화면의 조종권이 탄 기체. 없으면 null.</summary>
    public static Player LocalMecha => Local != null ? Local.Mecha : null;

    /// <summary>이 화면의 조종권이 갈아탔다. 내렸으면 null. 표시 쪽이 다시 붙을 때 쓴다.</summary>
    public static event Action<Player> OnLocalMechaChangedEvent;

    /// <summary>이 조종권이 갈아탔다. 내렸으면 null.</summary>
    public event Action<Player> OnMechaChangedEvent;

    [Tooltip("입력 틀. 조종권마다 사본을 만든다.")]
    [UnityEngine.Serialization.FormerlySerializedAs("_input")]
    [SerializeField] private PlayerInput _inputAsset;

    // 이 조종권의 입력(틀의 사본). 남의 조종권 것은 장치를 안 읽는다.
    private PlayerInput _input;

    [Tooltip("시작할 때 탈 기체. 비우면 씬에서 찾는다.")]
    [SerializeField] private Player _startMecha;

    [Tooltip("이 화면의 주인인가. 멀티에서 남의 조종권은 끈다.")]
    [SerializeField] private bool _isLocal = true;

    [Tooltip("씬을 건너 살아남는다(판 밖 상태를 든다). 끄면 씬과 함께 사라진다 — 테스트용.")]
    [SerializeField] private bool _persistent = true;

    // 건너온 뒤 탈 기체. 도착한 씬에 놓인 조종권 사본이 알려준다. 없으면 씬에서 찾는다.
    private Player _sceneStartMecha;

    public PlayerInput Input => _input;

    public Player Mecha { get; private set; }

    /// <summary>판 밖 상태 — 창고·격납고. 판이 끝나도 남는다.</summary>
    public PlayerProfile Profile { get; } = new();

    public bool IsLocal => _isLocal;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Local = null;
        OnLocalMechaChangedEvent = null;
        s_all.Clear();
    }

    /// <summary>
    /// 모든 플레이어의 판 밖 상태가 붙잡은 인스턴스. 새 판에 레지스트리를 비울 때 남긴다 — 창고의 무기·세워 둔 기체의 파츠가 날아가지 않게.
    /// </summary>
    public static void CollectPersistentInstances(ICollection<uint> into)
    {
        for (int i = 0; i < s_all.Count; i++)
            s_all[i].Profile.CollectInstanceIds(into);

        // 협동 호스트가 든 게스트 프로필.
        ProfileService.CollectInstanceIds(into);

        // 기지 출고함의 완성 파츠 — 플레이어 것이 아니지만 판이 바뀌어도 남는다.
        BaseState.Current.CollectInstanceIds(into);

        // 협동: 이 컴퓨터에 비춘 남의 기체.
        NetMechaView.CollectInstanceIds(into);
    }

    // 기체의 컴포넌트 초기화(Agent.Awake)보다 먼저일 수도, 나중일 수도 있다. 기체 쪽은 둘 다 받는다 —
    // 초기화 때 지금 입력을 붙이고, 그 뒤의 교체는 이벤트로 받는다(Player.OnInputChangedEvent).
    private void Awake()
    {
        // 건너온 조종권이 이미 있다 — 이 씬의 것은 탈 기체만 알려주고 빠진다.
        PlayerPilot carried = FindCarried();
        if (carried != null)
        {
            carried._sceneStartMecha = _startMecha;
            Destroy(gameObject);
            return;
        }

        if (_inputAsset == null)
            Debug.LogError("[PlayerPilot] PlayerInput이 지정되지 않았습니다.", this);

        _input = _inputAsset != null ? Instantiate(_inputAsset) : ScriptableObject.CreateInstance<PlayerInput>();
        _input.name = $"PlayerInput ({name})";
        if (_isLocal) _input.BindDevices();

        if (!s_all.Contains(this)) s_all.Add(this);

        // 기지 것(주인이 있는 건물)이 주인을 번호로 찾는다. 번호는 지금 전부 LocalId라 로컬만 — 멀티에서 세션이 번호를 주면 모두.
        if (_isLocal) PlayerDirectory.Register(Profile);

        if (_isLocal)
        {
            if (Local != null && Local != this)
                Debug.LogWarning("[PlayerPilot] 로컬 조종권이 둘입니다. 나중 것을 씁니다.", this);

            Local = this;

            // 켤 때 읽은 저장의 개인 창고·격납고(SaveSystem) — 주둔지 규칙(GarrisonZone.Start)이 격납고를 세우기 전에.
            BaseState.ApplyPendingPersonal(Profile);
        }

        if (_persistent)
        {
            transform.SetParent(null, false);
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        EnterScene(_startMecha);
    }

    private PlayerPilot FindCarried()
    {
        for (int i = 0; i < s_all.Count; i++)
        {
            PlayerPilot other = s_all[i];
            if (other != null && other != this && other._persistent && other._isLocal == _isLocal) return other;
        }

        return null;
    }

    // 글 쓰는 중엔 게임 액션을 끈다(WASD·E·B·Space…) — 이 화면 주인의 입력만.
    private void Update()
    {
        if (_isLocal && _input != null) _input.SetTyping(UITyping.IsTyping);
    }

    private void OnDestroy()
    {
        if (!s_all.Contains(this)) return; // 건너온 조종권에 자리를 내준 씬의 사본

        SceneManager.sceneLoaded -= HandleSceneLoaded;

        if (Mecha != null && Mecha.Pilot == this)
            Mecha.SetPilot(null);

        // 기체가 놓은 뒤에 없앤다 — 내릴 때 구독을 거두며 입력을 한 번 더 본다.
        if (_input != null) Destroy(_input);
        _input = null;

        s_all.Remove(this);
        PlayerDirectory.Unregister(Profile);
        if (Local == this) Local = null;
    }

    /// <summary>이 기체에 탄다. 타고 있던 기체에서는 내린다. null이면 내리기만 한다.</summary>
    public bool Board(Player mecha)
    {
        if (mecha == Mecha) return true;

        if (mecha != null && mecha.Pilot != null && mecha.Pilot != this)
        {
            Debug.LogWarning($"[PlayerPilot] {mecha.name}에는 이미 다른 조종권이 타고 있습니다.", mecha);
            return false;
        }

        if (Mecha != null && Mecha.Pilot == this)
            Mecha.SetPilot(null);

        Mecha = mecha;

        if (Mecha != null)
            Mecha.SetPilot(this);

        OnMechaChangedEvent?.Invoke(Mecha);
        if (_isLocal && Local == this) OnLocalMechaChangedEvent?.Invoke(Mecha);

        return true;
    }

    /// <summary>내린다. 기체는 그 자리에 남는다.</summary>
    public void Disembark() => Board(null);

    #region 씬 건너기

    /// <summary>
    /// 씬을 떠난다. <paramref name="carryMecha"/>면 탄 기체를 기록으로 적어 들고 간다 — 기체 오브젝트는 씬과 함께 사라진다.
    /// 아니면(부서짐) 기체를 잃는다 — <b>안전 슬롯만 창고로 옮긴다.</b>
    /// 기체를 비우지 않는다 — 비우면 적재 칸이 줄며 넘친 짐이 바닥에 떨어진다. 기록이 같은 스택을 들고 있어도 기체가 곧 사라지니 괜찮다.
    /// </summary>
    /// <param name="recordResult">판이 끝나는 이동(필드 → 주둔지)이면 결과를 적는다. 주둔지의 결과 화면이 읽는다.
    /// 탈출이면 이번 판에 얻은 것에 새 아이템 강조를 찍는다(이 화면의 조종권만).</param>
    /// <param name="startsRun">판이 시작되는 이동(주둔지 → 필드)이면 지금 적재함을 적어 둔다 — 얻은 것을 가리는 기준.</param>
    public void LeaveScene(bool carryMecha, bool recordResult = false, bool startsRun = false)
    {
        bool carried = carryMecha && Mecha != null && !Mecha.IsDead;

        if (recordResult)
        {
            // 의뢰는 기지 것 — 로컬 조종권이 한 번만 닫는다.
            // 필드에서 끊긴 게스트(다시 읽기 대기)면 지금 기지는 버릴 호스트 비춤 — 거기서 의뢰·보스를 닫지 않는다(보상·결과 줄이 내 저장에 없다).
            bool local = _isLocal && Local == this;
            bool ownBase = !SaveSystem.ReloadPending;
            if (local && ownBase) ContractService.EndRun(carried);
            List<BossKillEntry> bossKills = local && ownBase ? new List<BossKillEntry>(BaseState.Current.RunBossKillLog) : null;
            if (local) BaseState.Current.EndRunBossKills(carried && ownBase); // 보스 첫 처치 = 살아 돌아왔을 때만(결정 J)
            SupportService.RefundUnused(Profile);

            Profile.LastResult = RunResult.Capture(Mecha, carried, Time.timeSinceLevelLoad, Profile.DepartureCargo);
            if (local) Profile.LastResult.Contracts.AddRange(ContractService.TakeRunLog()); // 끊기기 전 호스트로 보낸 판 중 완료는 진짜 — 남긴다
            if (bossKills != null) Profile.LastResult.BossKills.AddRange(bossKills);
            if (carried) ConsumePrototype(Mecha, Profile.LastResult);
            if (carried) Profile.Tutorial.NoteExtracted(); // 안내 "탈출" — LastResult는 결과 창이 비운다
            Profile.DepartureCargo.Clear();

            // 강조는 표시 상태다 — 이 화면의 것만.
            if (_isLocal && Local == this)
            {
                RunResult result = Profile.LastResult;

                List<ItemStack> gained = result.Gained;
                for (int i = 0; i < gained.Count; i++)
                    Highlight.Mark(HighlightType.NewItem, HighlightKey.ForItem(gained[i]));

                // 잃은 것에 남아 있던 "새것" 점은 지운다 — 없는 아이템을 가리키게 된다.
                if (!result.Extracted)
                {
                    for (int i = 0; i < result.Items.Count; i++)
                        Highlight.Clear(HighlightType.NewItem, HighlightKey.ForItem(result.Items[i]));
                }
                else
                {
                    for (int i = 0; i < result.LostParts.Count; i++)
                        Highlight.Clear(HighlightType.NewItem, HighlightKey.ForItem(result.LostParts[i]));
                }
            }
        }

        if (SceneFlow.IsInGarrison && _isLocal) ParkMechas();

        Profile.Sortie = carried ? MechaRecord.Capture(Mecha) : null;

        if (startsRun)
        {
            Profile.DepartureCargo.Clear();
            if (Profile.Sortie != null) Profile.DepartureCargo.AddRange(Profile.Sortie.Cargo);
            if (_isLocal && Local == this) BaseState.Current.EndRunBossKills(false);
            SupportService.Load(Profile);
        }

        if (!carried && Mecha != null)
            MoveSafeSlotToStorage(Mecha);

        Disembark();
    }

    /// <summary>
    /// 확보 지역에서 저장하고 세션을 끝낸다(타이틀·끄기) — 탈출과 같은 판 끝 정리(의뢰·보스 확정·지원 환불·프로토타입), 결과 화면·기체 이동 없이.
    /// <paramref name="extracted"/> = 기체를 들고 나간 셈(교전 중이 아니고 살아 있다). 아니면 부서진 판처럼 무른다.
    /// </summary>
    public void EndRunWithoutResult(bool extracted)
    {
        bool local = _isLocal && Local == this;
        bool ownBase = !SaveSystem.ReloadPending;
        bool carried = extracted && Mecha != null && !Mecha.IsDead;

        if (local && ownBase) ContractService.EndRun(carried);
        if (local) BaseState.Current.EndRunBossKills(carried && ownBase);
        if (local) ContractService.TakeRunLog(); // 결과 화면이 없다 — 판 로그를 비운다
        SupportService.RefundUnused(Profile);
        if (carried) ConsumePrototype(Mecha, null);
        Profile.DepartureCargo.Clear();
    }

    /// <summary>
    /// 출격에서 돌아온다 — 프로토타입 모듈의 출격 수를 하나 쓴다. 0이면 칸에서 뺀다(사라진다).
    /// 파괴되면 부르지 않는다 — 장착 파츠와 함께 잃는다(<see cref="RunResult"/>).
    /// </summary>
    private static void ConsumePrototype(Player mecha, RunResult result)
    {
        EquipmentController equipment = mecha != null ? mecha.GetCompo<EquipmentController>() : null;
        if (equipment == null) return;

        ItemStack stack = equipment.GetStack(EquipSlotType.Prototype);
        if (stack.IsEmpty || stack.ResolveInstance() is not PrototypeItemInstance proto) return;

        bool spent = proto.ConsumeSortie();
        if (result != null)
        {
            result.PrototypeName = stack.Resolve() != null ? stack.Resolve().DisplayName : "?";
            result.PrototypeLeft = proto.RemainingSorties;
        }

        if (!spent) return;

        equipment.Unequip(EquipSlotType.Prototype);
        ItemInstanceRegistry.Release(stack.instanceId);
    }

    /// <summary>주둔지를 떠난다 — 세워 둔 기체(탄 것 빼고)를 격납고에 적는다. 돌아오면 GarrisonZone이 다시 세운다.</summary>
    private void ParkMechas()
    {
        foreach (Player mecha in FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha == Mecha || mecha.IsPiloted || mecha.IsDead || mecha.IsRemoteView) continue;

            Profile.Hangar.Add(MechaRecord.Capture(mecha));
        }
    }

    // 비상탈출해도 안전 슬롯은 남는다 — 기체가 사라지니 창고로. 창고가 차면 잃는다(경고).
    private void MoveSafeSlotToStorage(Player mecha)
    {
        InventoryController inventory = mecha.GetCompo<InventoryController>();
        Inventory safe = inventory != null ? inventory.SafeSlot : null;
        if (safe == null) return;

        for (int i = 0; i < safe.Capacity; i++)
        {
            ItemStack stack = safe[i];
            if (stack.IsEmpty) continue;

            if (!StorageRoute.Store(stack, Profile, markNew: false).IsEmpty)
                Debug.LogWarning($"[PlayerPilot] 창고가 차서 안전 슬롯의 아이템 {stack.itemId}을 잃었습니다.", this);
        }

        safe.Clear();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;

        // 첫 씬은 Awake에서 이미 탔다. 같은 씬에 대해 한 번 더 오는 알림이다.
        if (Mecha != null && Mecha.gameObject.scene == scene) return;

        Player start = _sceneStartMecha;
        _sceneStartMecha = null;

        EnterScene(start);
    }

    /// <summary>
    /// 이 씬의 기체에 탄다. 들고 온 기록이 있으면 먼저 입힌다 — 씬이 열린 직후(<c>sceneLoaded</c>)라 기체의 초기화는 끝났고
    /// <see cref="MechaPartController"/>의 Start(기본 구성 입히기)는 아직이다. 기록을 입히면 그쪽은 건너뛴다.
    /// </summary>
    private void EnterScene(Player mecha)
    {
        // 주둔지는 지휘 모드 — 씬의 기체에 저절로 타지 않는다.
        bool command = SceneFlow.IsInGarrison;
        if (command) mecha = null;
        else if (mecha == null) mecha = FindAnyObjectByType<Player>();

        MechaRecord sortie = Profile.Sortie;
        List<ItemStack> leftover = new();

        // 판 리셋(RunSession) — 씬에 기체가 들어올 때 한 번. 기록을 입히기 <b>전</b>이고 기록(Profile.Sortie)은 판 밖 상태라 인스턴스가 남는다.
        // 기록 없이 씬의 기체로 시작(필드 씬 직접 시작)해도 새 판. 기록 없는 주둔지 진입(새 게임·불러오기)은 되돌리지 않는다.
        // 세워 두기는 주둔지에서만 — 필드의 MechaSpawner는 원격 기체 세우기 전용(NetMechaView)이고 필드엔 기체가 놓여 있다.
        bool park = command && sortie != null && MechaSpawner.Current != null;
        if (mecha != null || park)
            RunSession.ResetWorld();

        if (mecha != null && sortie != null)
        {
            MechaPartController parts = mecha.GetCompo<MechaPartController>();
            if (parts != null) parts.BeginFromRecord(sortie, leftover);
        }
        else if (park)
        {
            // 씬에 놓인 기체가 없다(주둔지) — 들고 온 기록으로 도착 지점에 세운다.
            // 지휘 모드 — 세우기만 하고 타지 않는다. 들고 온 짐은 창고로 내린다(탄약은 다음 출격용으로 남긴다).
            Player parked = MechaSpawner.Current.Spawn(sortie, MechaSpawner.Current.ArrivalPosition, leftover);
            if (parked != null) StorageRoute.UnloadCargo(parked, Profile);
            mecha = null;
        }

        // 못 실은 것은 창고로. 창고도 차면 잃는다 — 경고는 남긴다.
        for (int i = 0; i < leftover.Count; i++)
        {
            if (!StorageRoute.Store(leftover[i], Profile, markNew: false).IsEmpty)
                Debug.LogWarning($"[PlayerPilot] 기체에도 창고에도 못 넣은 아이템 {leftover[i].itemId}을 잃었습니다.", this);
        }

        Profile.Sortie = null;
        Board(mecha);
    }

    #endregion
}
