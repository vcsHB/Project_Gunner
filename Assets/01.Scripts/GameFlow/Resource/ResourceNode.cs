using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 자원 블록. 도구(<see cref="ToolHandAction"/>)로 캐면 자원이 하나씩 나온다. 다 캐면 <b>잔해로 남는다</b> — 사라지지 않고, 더는 캐지지 않는다.
///
/// | 값 | 뜻 |
/// |---|---|
/// | <see cref="Remaining"/> | 남은 개수 |
/// | 단단함 | 하나를 캐는 데 드는 양 — 도구의 초당 캐는 양으로 나눈 만큼 걸린다 |
///
/// 캔 것은 캔 기체의 적재함으로, 꽉 차면 그 자리에 떨어진다. 자원 아이템은 재료(<see cref="MaterialDataSO"/>)다.
/// 놓는 쪽은 <see cref="ResourceFieldGenerator"/> — 블록은 길을 막지 않는다(지나갈 수 있다).
/// 판정은 무기와 따로다 — 탄은 블록을 보지 않는다.
/// </summary>
public class ResourceNode : MonoBehaviour
{
    private static readonly List<ResourceNode> s_minable = new();

    /// <summary>(남은 개수). 다 캐면 0. 판 밖에 남는 블록(주둔지)이 저장에 쓴다.</summary>
    public event Action<int> OnRemainingChangedEvent;

    /// <summary>협동 — 합류 게스트가 호스트 필드 블록을 캐면 호스트에 묻는다(호스트가 깎고 자원을 준다). 혼자·호스트는 null이거나 false.</summary>
    public interface INetMine
    {
        bool IsRemote(ResourceNode node, Agent miner);
        void RequestMine(ResourceNode node, int count);
    }

    public static INetMine Net;

    [SerializeField] private SpriteRenderer _renderer;

    [Tooltip("다 캔 뒤 색에 곱한다.")]
    [SerializeField] private Color _depletedTint = new(0.35f, 0.35f, 0.38f, 1f);

    [Tooltip("다 캔 뒤 크기.")]
    [SerializeField, Range(0.2f, 1f)] private float _depletedScale = 0.7f;

    [Tooltip("캐는 동안 흔들리는 폭(유닛).")]
    [SerializeField, Min(0f)] private float _shake = 0.04f;

    private MaterialDataSO _ore;
    private float _hardness = 1f;
    private float _progress;
    private float _lastMinedTime = -1f;
    private Vector3 _visualHome;

    public MaterialDataSO Ore => _ore;

    /// <summary>블록 색(생성기가 정한 광석 색). 지도가 쓴다.</summary>
    public Color Color { get; private set; } = Color.white;
    public int Remaining { get; private set; }
    public int Total { get; private set; }
    public bool IsDepleted => Remaining <= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_minable.Clear();

    /// <summary>캘 수 있는 블록 중 <paramref name="from"/>에서 <paramref name="radius"/> 안의 가장 가까운 것.</summary>
    public static ResourceNode FindNearest(Vector2 from, float radius)
    {
        ResourceNode best = null;
        float bestDistance = float.MaxValue;

        for (int i = 0; i < s_minable.Count; i++)
        {
            ResourceNode node = s_minable[i];
            float distance = ((Vector2)node.transform.position - from).magnitude;

            // 블록의 크기만큼 닿는다 — 가운데까지가 아니라 가장자리까지.
            if (distance - node.transform.lossyScale.x * 0.5f > radius || distance >= bestDistance) continue;

            bestDistance = distance;
            best = node;
        }

        return best;
    }

    private void Awake()
    {
        if (_renderer == null) _renderer = GetComponentInChildren<SpriteRenderer>();
        if (_renderer != null) _visualHome = _renderer.transform.localPosition;
    }

    /// <param name="footprint">발자국 한 변(월드) — 정렬 기준 아래 끝 = 가운데 - 반 변. 기지 광석은 2칸.</param>
    public void Setup(MaterialDataSO ore, int total, int remaining, float hardness, Color color, float footprint = 1f)
    {
        _ore = ore;
        _hardness = Mathf.Max(0.01f, hardness);
        Total = Mathf.Max(1, total);
        Remaining = Mathf.Clamp(remaining, 0, Total);

        Color = color;
        if (_renderer != null) _renderer.color = color;
        // 발자국 아래 끝 = 가운데 - 반 변(V-2a, 건물과 같은 정렬).
        StructureSort.ApplyFootprint(gameObject, transform.position, footprint);

        if (IsDepleted) ApplyDepleted();
        else if (!s_minable.Contains(this)) s_minable.Add(this);
    }

    private void OnDisable() => s_minable.Remove(this);

    private void OnEnable()
    {
        if (_ore != null && !IsDepleted && !s_minable.Contains(this)) s_minable.Add(this);
    }

    /// <summary>캔다. 단단함만큼 차면 하나가 <paramref name="miner"/>의 적재함으로 간다.</summary>
    public void Mine(float amount, Agent miner)
    {
        if (IsDepleted || _ore == null || amount <= 0f) return;

        _lastMinedTime = Time.time;
        _progress += amount / _hardness;

        // 합류 게스트 — 다 찬 만큼 호스트에 묻는다. 남은 개수는 호스트 소식(SetRemaining)으로만 준다.
        if (Net != null && Net.IsRemote(this, miner))
        {
            int count = Mathf.Min(Mathf.FloorToInt(_progress), Remaining);
            if (count <= 0) return;
            _progress -= count;
            Net.RequestMine(this, count);
            return;
        }

        while (_progress >= 1f && Remaining > 0)
        {
            _progress -= 1f;
            Remaining--;
            Give(miner);
            OnRemainingChangedEvent?.Invoke(Remaining);
        }

        if (IsDepleted) ApplyDepleted();
    }

    /// <summary>밖에서 줄었다(자동 채굴기 — <see cref="BaseState.OnNodeChangedEvent"/>). 다 캤으면 잔해가 된다. 늘지는 않는다.</summary>
    public void SetRemaining(int remaining)
    {
        remaining = Mathf.Clamp(remaining, 0, Total);
        if (remaining >= Remaining) return;

        Remaining = remaining;
        _lastMinedTime = Time.time;

        if (IsDepleted) ApplyDepleted();
    }

    private void Give(Agent miner)
    {
        InventoryController inventory = miner != null ? miner.GetCompo<InventoryController>() : null;
        int left = inventory != null && inventory.Inventory != null ? inventory.Inventory.Add(_ore.Id, 1) : 1;

        // 적재함이 찼다 — 발밑에 떨어뜨린다. 조용히 사라지면 안 된다.
        if (left > 0)
            WorldItemSpawner.Spawn(new ItemStack(_ore.Id, left), transform.position);
    }

    private void ApplyDepleted()
    {
        _progress = 0f;
        s_minable.Remove(this);

        if (_renderer != null)
        {
            _renderer.color *= _depletedTint;
            _renderer.transform.localScale = Vector3.one * _depletedScale;
            _renderer.transform.localPosition = _visualHome;
        }
    }

    // 캐는 동안만 떤다. 결정적인 흔들림(시간 기반) — 판정에 쓰는 난수가 아니다.
    private void LateUpdate()
    {
        if (_renderer == null || IsDepleted) return;

        bool shaking = Time.time - _lastMinedTime < 0.1f;
        _renderer.transform.localPosition = shaking
            ? _visualHome + new Vector3(Mathf.Sin(Time.time * 70f), Mathf.Cos(Time.time * 53f), 0f) * _shake
            : _visualHome;
    }
}
