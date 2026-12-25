using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 함께 다니는 무리 하나 — <b>드론 편대</b>(스포너가 무리를 찍어낼 때 묶는다, <see cref="EnemyManager.Spawn"/>) 또는
/// <b>소대</b>(편성 <see cref="SquadDataSO"/>, <see cref="EnemyManager.SpawnSquad"/>).
///
/// | | 평시 | 목표를 보면 |
/// |---|---|---|
/// | 대장 | 집(스폰 자리) 근처를 느리게 순찰 | 다 같이 경보 |
/// | 나머지 | 대장 뒤 V자 대열 자리를 따라간다 | 대상 둘레로 <b>산개</b> — 자리마다 각도를 벌린다 |
///
/// 누가 하나라도 대상을 보면 <see cref="Alert"/> — 쫓는 중인 동료가 매 틱 갱신한다. 갱신이 끊기면(전원이 놓침) 대열로 돌아간다.
/// 대장이 죽으면 다음 생존자가 대장이다. 자리 번호는 <b>살아 있는 순서</b>로 매긴다 — 빠진 자리를 메운다.
///
/// MonoBehaviour가 아니다. 무리가 남긴 것은 멤버 참조뿐이고, 마지막 멤버가 사라지면 아무도 붙잡지 않는다.
///
/// <b>소대</b>는 대장이 정해져 있다(첫 멤버 = 엘리트). 다르게 하는 것:
///
/// | | 편대 | 소대 |
/// |---|---|---|
/// | 대장이 죽으면 | 다음 생존자가 대장 | <b>소대가 풀린다</b> — 호위는 각자 싸운다. 편성에 따라 광폭(무기 쉼 ×<see cref="SquadDataSO.BerserkRestScale"/>) |
/// | 싸울 때 호위 | 산개 | 대장과 대상 사이에 선다(<see cref="ScreenSpot"/>) — 몸으로 막는다 |
/// | 대열 간격·순찰 반경 | 멤버 프리팹 값 | 편성 값 |
/// </summary>
public class EnemySquad
{
    // 경보가 이만큼(초) 갱신되지 않으면 풀린다.
    private const float AlertHold = 1.5f;

    private readonly List<EnemyAIController> _members = new();

    private float _alertUntil = -1f;

    private readonly SquadDataSO _data;
    private readonly EnemyAIController _fixedLeader;

    /// <summary>순찰의 중심. 스폰 자리.</summary>
    public Vector2 Home { get; }

    public bool IsAlerted => Time.time < _alertUntil;

    /// <summary>소대(편성이 있다)인가. 편대면 null.</summary>
    public SquadDataSO Data => _data;

    /// <summary>
    /// <paramref name="data"/>가 있으면 소대 — 첫 멤버가 대장이다. 대장이 죽으면 풀린다.
    /// </summary>
    public EnemySquad(IEnumerable<EnemyAIController> members, Vector2 home, SquadDataSO data = null)
    {
        Home = home;
        _data = data;

        foreach (EnemyAIController member in members)
        {
            if (member == null) continue;

            _members.Add(member);
            member.JoinSquad(this);
        }

        if (_data == null || _members.Count == 0) return;

        _fixedLeader = _members[0];
        if (_fixedLeader.TryGetComponent(out HostileLook look)) look.SetRole(EnemyRole.Elite);
        Health health = _fixedLeader.Owner != null ? _fixedLeader.Owner.AgentHealth : null;
        if (health != null) health.OnDeadEvent += Disband;
    }

    /// <summary>순찰 고리(소대, 맵 모양). 없거나 지점 2개 미만이면 대장은 집 반경 안을 아무 데나 돈다.</summary>
    public SquadPatrolRoute Route { get; private set; }

    /// <summary>대장이 향하는 고리 지점. 상태가 바뀌어도 남는다 — 놓친 뒤엔 가장 가까운 지점부터(<see cref="SquadPatrolRoute.NearestIndex"/>).</summary>
    public int RouteIndex { get; set; }

    /// <summary>스폰 직후 한 번. 대장 자리에서 가장 가까운 지점부터 돈다.</summary>
    public void SetRoute(SquadPatrolRoute route)
    {
        Route = route != null && route.IsValid ? route : null;

        EnemyAIController leader = Leader;
        RouteIndex = Route != null && leader != null ? Route.NearestIndex(leader.transform.position) : 0;
    }

    /// <summary>대열 간격. 소대는 편성 값, 편대는 멤버 프리팹 값.</summary>
    public float SpacingFor(EnemyAIController member) => _data != null ? _data.FormationSpacing : member.FormationSpacing;

    public float PatrolRadiusFor(EnemyAIController member) => _data != null ? _data.PatrolRadius : member.PatrolRadius;

    /// <summary>이 멤버가 싸울 때 대장 앞을 막아서는가(소대 호위, 대장 생존).</summary>
    public bool Screens(EnemyAIController member) => _data != null && member != _fixedLeader && IsAlive(_fixedLeader);

    /// <summary>
    /// 막아설 자리(월드) — 대장에서 <paramref name="target"/> 쪽으로 <see cref="SquadDataSO.ScreenDistance"/>, 호위끼리 옆으로 벌린다.
    /// </summary>
    public Vector2 ScreenSpot(EnemyAIController member, Vector2 target)
    {
        Vector2 leader = _fixedLeader.transform.position;
        Vector2 toTarget = target - leader;
        float distance = toTarget.magnitude;
        if (distance < 0.01f) return member.transform.position;

        Vector2 forward = toTarget / distance;
        Vector2 side = new(-forward.y, forward.x);

        // 대상 바로 앞까지 나가지 않는다 — 대장과 대상의 가운데를 넘지 않게.
        float reach = Mathf.Min(_data.ScreenDistance, distance * 0.5f);

        int slot = SlotOf(member) - 1; // 대장 0 → 호위 0부터
        int escorts = Mathf.Max(1, AliveCount - 1);
        float offset = (slot - (escorts - 1) * 0.5f) * _data.ScreenSpread;

        return leader + forward * reach + side * offset;
    }

    // 소대 대장이 쓰러졌다 — 호위는 각자. 광폭이면 무기 쉼을 줄인다.
    private void Disband()
    {
        Health health = _fixedLeader != null && _fixedLeader.Owner != null ? _fixedLeader.Owner.AgentHealth : null;
        if (health != null) health.OnDeadEvent -= Disband;

        int escort = 0;
        for (int i = 0; i < _members.Count; i++)
        {
            EnemyAIController member = _members[i];
            if (member == _fixedLeader) continue;

            if (IsAlive(member))
            {
                if (_data.BerserksAt(escort) && member.Weapon != null) member.Weapon.RestScale = _data.BerserkRestScale;
                member.LeaveSquad(this);
            }

            escort++;
        }

        _members.Clear();
    }

    /// <summary>지금 대장. 편대 = 살아 있는 첫 멤버, 소대 = 정해진 대장(죽으면 풀려서 null). 전멸이면 null.</summary>
    public EnemyAIController Leader
    {
        get
        {
            if (_data != null) return IsAlive(_fixedLeader) ? _fixedLeader : null;

            for (int i = 0; i < _members.Count; i++)
                if (IsAlive(_members[i])) return _members[i];

            return null;
        }
    }

    public int AliveCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _members.Count; i++)
                if (IsAlive(_members[i])) count++;

            return count;
        }
    }

    public bool IsLeader(EnemyAIController member) => member != null && Leader == member;

    /// <summary>살아 있는 멤버 중 몇 번째인가(대장 0). 무리에 없거나 죽었으면 -1.</summary>
    public int SlotOf(EnemyAIController member)
    {
        int slot = 0;

        for (int i = 0; i < _members.Count; i++)
        {
            if (!IsAlive(_members[i])) continue;
            if (_members[i] == member) return slot;

            slot++;
        }

        return -1;
    }

    /// <summary>
    /// 대열 자리(월드). 대장 뒤로 V자 — 1·2번이 첫 줄 좌우, 3·4번이 둘째 줄. 대장이 보는 쪽 기준이라 방향을 틀면 대열도 돈다.
    /// </summary>
    public Vector2 FormationSlot(EnemyAIController member, float spacing)
    {
        EnemyAIController leader = Leader;
        if (leader == null || leader == member) return member.transform.position;

        int slot = SlotOf(member);
        if (slot <= 0) return leader.transform.position;

        int rank = (slot + 1) / 2;
        float side = slot % 2 == 1 ? 1f : -1f;

        // 대장 기준 좌표 — +X가 앞. 뒤로 물러나며 옆으로 벌어진다.
        Vector2 local = new(-rank * spacing * 0.8f, side * rank * spacing);

        float angle = leader.Move.FacingAngle * Mathf.Deg2Rad;
        float cos = Mathf.Cos(angle);
        float sin = Mathf.Sin(angle);
        Vector2 world = new(local.x * cos - local.y * sin, local.x * sin + local.y * cos);

        return (Vector2)leader.transform.position + world;
    }

    /// <summary>산개할 때 대상 둘레에서 벌릴 각도(도). 자리 번호가 가운데를 중심으로 좌우로 퍼진다.</summary>
    public float ScatterOffset(EnemyAIController member, float step)
    {
        int slot = SlotOf(member);
        int count = AliveCount;
        if (slot < 0 || count <= 1) return 0f;

        return (slot - (count - 1) * 0.5f) * step;
    }

    /// <summary>대상을 봤다. 쫓는 동안 매 틱 부른다.</summary>
    public void Alert() => _alertUntil = Time.time + AlertHold;

    private static bool IsAlive(EnemyAIController member) => member != null && !member.IsDead;
}
