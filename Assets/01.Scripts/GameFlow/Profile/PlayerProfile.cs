using System.Collections.Generic;

/// <summary>
/// <b>판 밖 상태</b> — 판이 끝나도, 씬이 바뀌어도 남는 플레이어 한 명의 것. 조종권(<see cref="PlayerPilot.Profile"/>)이 든다.
///
/// | | 무엇 |
/// |---|---|
/// | <see cref="Storage"/> | 개인 창고. 장비·모듈. 재료·탄약은 기지 창고(공용)로 간다 |
/// | <see cref="Hangar"/> | 세워 둔 기체들(격납고). 조립해 두고 나중에 탄다 |
/// | <see cref="Sortie"/> | 씬을 건너는 동안의 탄 기체. 떠나는 씬에서 적고 도착한 씬에서 다시 세운다(씬 분리 단계) |
///
/// 손상·개량은 아이템 인스턴스에 있다. 이 안의 스택이 가리키는 인스턴스는 새 판에 지우지 않는다(<see cref="CollectInstanceIds"/>).
/// 저장은 아직 없다 — 지금은 게임을 끄면 사라진다. 모양은 그대로 저장할 수 있게 둔다(스택 + 인스턴스).
/// 플레이어마다 하나다. 싱글턴에 두지 않는다(RULES). 기지 것(자원 블록·건물)은 <see cref="BaseState"/>에 — 기지는 함께 쓴다.
/// </summary>
public class PlayerProfile
{
    /// <summary>창고 칸 수. 확장은 나중에 정한다.</summary>
    public const int StorageCapacity = 60;

    /// <summary>1인 플레이의 플레이어 번호. 멀티에서는 세션이 정한다.</summary>
    public const int LocalId = 1;

    /// <summary>
    /// 플레이어 번호 — 기지 것에 "누구 것"을 적을 때(수리 기록의 주인 등). 0은 주인 없음.
    /// 저장·동기화되는 값이라 정수다.
    /// </summary>
    public int Id { get; set; } = LocalId;

    /// <summary>개인 창고 — 장비·모듈(·특수 부품). 재료·탄약은 기지 창고(<see cref="BaseState.Storage"/>, 공용). <see cref="StorageRoute"/>.</summary>
    public Inventory Storage { get; } = new(StorageCapacity) { Filter = StorageRoute.PersonalOnly };

    public List<MechaRecord> Hangar { get; } = new();

    /// <summary>씬을 건너는 중인 탄 기체. 없으면 null.</summary>
    public MechaRecord Sortie { get; set; }

    /// <summary>지난 판의 결과. 주둔지 결과 화면이 한 번 보여 주고 비운다.</summary>
    public RunResult LastResult { get; set; }

    /// <summary>출격할 때의 적재함(스택 복사). 탈출할 때 "이번 판에 얻은 것"을 가리는 기준(<see cref="RunResult.Gained"/>). 표시용 — 인스턴스를 붙잡지 않는다.</summary>
    public List<ItemStack> DepartureCargo { get; } = new();

    /// <summary>담아 둔 출격 지원(<see cref="SupportType"/> 값, 최대 <see cref="SupportService.Slots"/>). 저장된다.</summary>
    public List<int> SupportPicks { get; } = new();

    /// <summary>이번 출격에 실은 지원(값을 낸 것). 돌아오면 안 쓴 것을 환불하고 비운다. 저장하지 않는다.</summary>
    public List<SupportCharge> SupportLoaded { get; } = new();

    /// <summary>안내 진행(단계·끝남·꺼짐). 저장된다. 기본 = 끝남 — 새 게임 구성이 켠다(<see cref="TutorialDirector"/>).</summary>
    public TutorialProgress Tutorial { get; } = new();

    /// <summary>이 프로필이 붙잡고 있는 아이템 인스턴스. 새 판에 레지스트리를 비울 때 남긴다.</summary>
    public void CollectInstanceIds(ICollection<uint> into)
    {
        for (int i = 0; i < Storage.Capacity; i++)
        {
            ItemStack stack = Storage[i];
            if (!stack.IsEmpty && stack.instanceId != 0) into.Add(stack.instanceId);
        }

        for (int i = 0; i < Hangar.Count; i++)
            Hangar[i]?.CollectInstanceIds(into);

        Sortie?.CollectInstanceIds(into);
    }
}
