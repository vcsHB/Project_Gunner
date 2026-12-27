using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적이 부서지면 그 잔해에 <b>적재함</b>(<see cref="LootContainer"/>)을 단다. 적 유닛 루트(<see cref="PartBreakFeedback"/>와 같은 오브젝트)에 붙인다.
///
/// 무엇이 들어가나 (자원 분리)
/// <list type="bullet">
/// <item>유닛 데이터의 전리품 표(<see cref="UnitDataSO.RollLoot"/>) — <b>특수 부품</b>(<see cref="SalvageDataSO"/>)을 준다.</item>
/// <item><b>고철</b> 조금.</item>
/// </list>
/// 가공재(강철·회로…)는 나오지 않는다 — 기지(가공소)에서만 만든다(PLAN 게임의 고리: 필드 = 질, 기지 = 양).
/// 달고 있던 파츠·무기가 통째로 나오지도 않는다.
///
/// 굴림·멈출 자리는 <see cref="GameRandom.World"/>다(전리품·판정 위치는 월드를 만드는 판정).
/// <b>게임 쪽이다</b> — 부서지는 순간(<see cref="Health.OnWreckedEvent"/>)을 직접 듣고 적재함 오브젝트를 만든다(<see cref="LootWreckSpawner"/>).
/// 연출(<see cref="PartBreakFeedback"/>)과 누가 먼저 듣는지에 기대지 않는다 — 연출이 나중이면 <see cref="TryTakeSpawned"/>, 먼저였으면 <see cref="OnSpawnedEvent"/>로 잔해 그림을 붙인다.
/// </summary>
public class WreckLoot : MonoBehaviour, IAgentComponent
{
    [SerializeField] private ItemDataSO _scrap;
    [SerializeField] private Vector2Int _scrapCount = new(0, 2);

    /// <summary>기체 잔해 적재함을 만들었다. 연출이 잔해 그림을 붙인다 — 연출이 먼저 들었을 때의 길.</summary>
    public event Action<LootContainer> OnSpawnedEvent;

    private Agent _owner;
    private Health _health;
    private MechaAssembler _assembler;

    private LootContainer _fresh;
    private int _freshFrame = -1;

    private static readonly List<ItemStack> s_buffer = new();

    // 꺼 둔 컴포넌트면 전리품은 바닥에(Enemy.DropLoot). 주의: Enemy.HandleWrecked의 Destroy 뒤엔 enabled도 false다 — 구독이 Enemy보다 앞서야 한다(Agent.Awake 안 순서: 컴포넌트 → Agent).
    public bool HandlesLoot => enabled;

    public void Initialize(Agent owner) => _owner = owner;

    public void AfterInitialize()
    {
        _health = _owner.GetCompo<Health>();
        _assembler = _owner.GetCompo<MechaAssembler>();

        if (_health != null) _health.OnWreckedEvent += HandleWrecked;
    }

    public void Dispose()
    {
        if (_health != null) _health.OnWreckedEvent -= HandleWrecked;
    }

    /// <summary>이번 프레임 만든 잔해가 있으면 넘긴다(한 번만). 연출이 잔해 그림을 붙인다.</summary>
    public bool TryTakeSpawned(out LootContainer container)
    {
        container = _freshFrame == Time.frameCount ? _fresh : null;
        _fresh = null;
        return container != null;
    }

    /// <summary>협동 게스트: 호스트가 보낸 거울 적재함을 이 잔해 것으로 내놓는다 — 부서짐 연출과 같은 프레임에(<see cref="NetWorldTransport"/>).</summary>
    public void OfferSpawned(LootContainer container)
    {
        if (container == null) return;
        _fresh = container;
        _freshFrame = Time.frameCount;
        OnSpawnedEvent?.Invoke(container);
    }

    private void HandleWrecked()
    {
        if (!HandlesLoot) return;
        if (_owner is Enemy view && view.IsRemoteView) return; // 협동 비춤 — 잔해는 호스트가 만들어 보낸다

        s_buffer.Clear();
        Roll(s_buffer);

        // 자리는 항상 굴린다 — 호출 횟수가 결과에 따라 달라지지 않게.
        Vector2 velocity = GameRandom.World.InsideUnitCircle() * LootWreckSpawner.WreckDrift;

        // 메카는 코어 자리(연출이 잔해를 거기서 만든다), 단일 기체는 유닛 자리.
        MechaPartView core = _assembler != null ? _assembler.Core : null;
        Vector2 start = core != null ? (Vector2)core.transform.position : (Vector2)_owner.transform.position;

        _fresh = LootWreckSpawner.Spawn("Wreck", start, velocity, s_buffer); // 비면 null — 빈 잔해는 그림만 흐려진다
        _freshFrame = Time.frameCount;
        if (_fresh != null) OnSpawnedEvent?.Invoke(_fresh);

        s_buffer.Clear();
    }

    private void Roll(List<ItemStack> results)
    {
        if (_scrap != null && _scrap.IsRegistered)
        {
            int scrap = GameRandom.World.Range(Mathf.Min(_scrapCount.x, _scrapCount.y), Mathf.Max(_scrapCount.x, _scrapCount.y) + 1);
            if (scrap > 0) results.Add(new ItemStack(_scrap.Id, scrap));
        }

        if (_owner is Enemy enemy && enemy.Data != null)
            enemy.Data.RollLoot(results, enemy.Threat, enemy.GrantsExclusiveReward);
    }
}
