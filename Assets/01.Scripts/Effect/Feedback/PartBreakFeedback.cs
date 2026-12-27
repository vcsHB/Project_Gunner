using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 부위가 부서지면 <b>떨어져 나간다.</b> 유닛 루트(<see cref="MechaPartHealth"/>와 같은 오브젝트)에 붙인다. 적·플레이어 공통.
///
/// 부서진 부위의 스프라이트를 어둡게 칠한 <b>복제본</b>(<see cref="PartDebris"/>)으로 날려 보내고, 원래 스프라이트는 숨긴다.
/// 원본은 곧 사라진다 — 부서진 파츠는 슬롯에서 빠지고 조립이 그 부위를 지운다. 숨기는 것은 그 사이 한 프레임 겹쳐 보이지 않게.
/// <b>그림만 만든다.</b> 잔해 적재함(게임 상태)은 게임 쪽(<see cref="PartWreckLoot"/>·<see cref="WreckLoot"/>)이 같은 이벤트에서 만든다.
/// 누가 먼저 듣든 붙는다 — 게임 쪽이 먼저면 <c>TryTakeSpawned</c>로 가져가고, 연출이 먼저면 조각을 이 프레임 대기로 두고 <c>OnSpawnedEvent</c>에서 붙인다
/// (<see cref="PartDebris.AnchorTo"/>) — 그 자리로 끌려가 비울 때까지 남는다. 적재함이 없으면 날아가 흐려진다.
/// 튕기는 속도는 게임 쪽과 같은 값(<see cref="LootWreckSpawner.PartSpeedMin"/>·<see cref="LootWreckSpawner.WreckDrift"/>).
/// 여기 난수는 전부 연출(<c>UnityEngine.Random</c>)이다 — 판정 자리는 게임 쪽이 <see cref="GameRandom.World"/>로 정했다.
///
/// 화면 흔들림은 여기가 아니다 — 내 화면만 흔들려야 하므로 카메라 쪽(<see cref="PartBreakCameraShake"/>)이 듣는다.
/// </summary>
public class PartBreakFeedback : MonoBehaviour
{
    /// <summary>어디서든 부위가 떨어졌다(자리, 기체 전체 파괴인가). 화면 전체 연출(멈칫 <see cref="HitStopFeedback"/>)이 듣는다.</summary>
    public static event System.Action<Vector2, bool> OnAnyBrokenEvent;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => OnAnyBrokenEvent = null;

    /// <summary>이 컴포넌트 밖에서 부위가 떨어졌다(보스 부위 <see cref="BossController"/>). 같은 화면 연출을 받게.</summary>
    public static void RaiseBroken(Vector2 at, bool wreck) => OnAnyBrokenEvent?.Invoke(at, wreck);

    [Header("Debris")]
    [Tooltip("떨어져 나간 조각에 곱하는 색. 어둡게.")]
    [SerializeField] private Color _debrisTint = new(0.35f, 0.35f, 0.38f, 1f);
    [Tooltip("회전 속도 범위(도/초). 방향은 무작위.")]
    [SerializeField] private Vector2 _spinRange = new(180f, 540f);
    [SerializeField, Min(0.1f)] private float _lifetime = 1.4f;

    [Header("Wreck (사망)")]
    [Tooltip("기체가 부서지면(코어 0) 몸 전체가 이 색의 잔해로 남는다. 조종사는 비상탈출했다.")]
    [SerializeField] private Color _wreckTint = new(0.22f, 0.22f, 0.25f, 1f);
    [SerializeField, Min(0.1f)] private float _wreckLifetime = 3.5f;

    [Tooltip("조립되지 않는 단일 기체(터렛·드론)의 몸. 이 아래 스프라이트가 잔해가 된다. " +
             "비우면 유닛 루트 전체(그림자는 뺀다). 메카는 코어가 쓰이므로 비워둔다.")]
    [SerializeField] private Transform _bodyRoot;

    [Header("Effect / Sound")]
    [SerializeField] private PoolType _breakEffect = PoolType.None;
    [SerializeField] private SoundDataSO _breakSound;
    [SerializeField] private PoolType _wreckEffect = PoolType.None;
    [SerializeField] private SoundDataSO _wreckSound;

    private MechaPartHealth _parts;
    private MechaAssembler _assembler;
    private Health _health;
    private PartWreckLoot _partLoot;
    private WreckLoot _wreckLoot;

    // 적재함보다 먼저 만든 조각(이번 프레임). 게임 쪽이 나중에 만들면 OnSpawnedEvent에서 붙인다.
    private readonly Dictionary<EquipSlotType, PartDebris> _pendingParts = new();
    private PartDebris _pendingWreck;
    private int _pendingFrame = -1;

    private void Start()
    {
        Agent owner = GetComponentInParent<Agent>();
        if (owner == null) return;

        _parts = owner.GetCompo<MechaPartHealth>();
        _assembler = owner.GetCompo<MechaAssembler>();
        _health = owner.GetCompo<Health>();
        _partLoot = owner.GetCompo<PartWreckLoot>();
        _wreckLoot = owner.GetCompo<WreckLoot>();

        if (_health != null)
            _health.OnWreckedEvent += HandleWrecked;
        if (_partLoot != null) _partLoot.OnSpawnedEvent += HandlePartLootSpawned;
        if (_wreckLoot != null) _wreckLoot.OnSpawnedEvent += HandleWreckLootSpawned;

        if (_parts == null) return;

        _parts.OnPartDestroyedEvent += HandleDestroyed;
    }

    private void OnDestroy()
    {
        if (_health != null)
            _health.OnWreckedEvent -= HandleWrecked;
        if (_partLoot != null) _partLoot.OnSpawnedEvent -= HandlePartLootSpawned;
        if (_wreckLoot != null) _wreckLoot.OnSpawnedEvent -= HandleWreckLootSpawned;

        if (_parts == null) return;

        _parts.OnPartDestroyedEvent -= HandleDestroyed;
    }

    // 게임 쪽이 연출보다 나중에 적재함을 만들었다 — 대기 중인 조각을 붙인다.
    private void HandlePartLootSpawned(EquipSlotType slot, LootContainer loot)
    {
        if (_pendingFrame != Time.frameCount || !_pendingParts.Remove(slot, out PartDebris pieces) || pieces == null) return;
        if (_partLoot.TryTakeSpawned(slot, out LootContainer taken)) pieces.AnchorTo(taken);
    }

    private void HandleWreckLootSpawned(LootContainer loot)
    {
        if (_pendingFrame != Time.frameCount || _pendingWreck == null) return;
        PartDebris pieces = _pendingWreck;
        _pendingWreck = null;
        if (_wreckLoot.TryTakeSpawned(out LootContainer taken)) pieces.AnchorTo(taken);
    }

    private void MarkPendingFrame()
    {
        if (_pendingFrame == Time.frameCount) return;
        _pendingFrame = Time.frameCount;
        _pendingParts.Clear();
        _pendingWreck = null;
    }

    private void HandleDestroyed(EquipSlotType slot)
    {
        if (_parts != null && _parts.IsQuietBreak) return;

        Transform mount = _assembler != null ? _assembler.GetMountPoint(slot) : null;
        if (mount == null) return;

        Vector2 center = transform.position;
        Vector2 partCenter = mount.position;

        // 몸 중심에서 부위 쪽으로 튄다. 겹쳐 있으면 무작위.
        Vector2 outward = partCenter - center;
        if (outward.sqrMagnitude < 0.0001f) outward = Random.insideUnitCircle;
        outward.Normalize();

        // 한 부위의 조각은 같은 방향·회전으로 날아가야 한 덩어리로 보인다.
        Vector2 velocity = Rotate(outward, Random.Range(-30f, 30f)) * Random.Range(LootWreckSpawner.PartSpeedMin, LootWreckSpawner.PartSpeedMax);
        float spin = Random.Range(_spinRange.x, _spinRange.y) * (Random.value < 0.5f ? -1f : 1f);

        GameObject debris = new($"Debris_{slot}");
        debris.transform.SetPositionAndRotation(mount.position, mount.rotation);

        foreach (SpriteRenderer source in mount.GetComponentsInChildren<SpriteRenderer>(false))
        {
            if (source.sprite == null || !source.enabled) continue;

            CopyInto(debris.transform, source, _debrisTint);

            source.enabled = false;
        }

        PartDebris pieces = debris.AddComponent<PartDebris>();
        pieces.Launch(velocity, spin, _lifetime);
        if (_partLoot != null)
        {
            if (_partLoot.TryTakeSpawned(slot, out LootContainer loot)) pieces.AnchorTo(loot);
            else { MarkPendingFrame(); _pendingParts[slot] = pieces; } // 게임 쪽이 아직이면 OnSpawnedEvent에서
        }

        EffectPlayer.Play(_breakEffect, partCenter, outward);
        SoundManager.Play(_breakSound, partCenter);

        OnAnyBrokenEvent?.Invoke(partCenter, false);
    }

    /// <summary>
    /// 기체 파괴. 몸 전체(코어와 거기 붙은 모든 부위)를 어두운 잔해로 바꿔 그 자리에 남긴다 — 거의 안 움직이고 천천히 돈다.
    /// 원본은 숨긴다. 새 판에서 장비가 갈리며 원본은 어차피 새로 만들어진다.
    /// 죽는 순간이 아니라 <b>부서지는 순간</b>(<see cref="Health.OnWreckedEvent"/>)이다 — 활공 중이면 추락이 끝난 자리.
    /// </summary>
    private void HandleWrecked()
    {
        MechaPartView core = _assembler != null ? _assembler.Core : null;

        // 메카는 코어와 거기 붙은 것 전부, 단일 기체는 지정한 몸(없으면 유닛 전체).
        Transform root = core != null ? core.transform : (_bodyRoot != null ? _bodyRoot : transform);

        GameObject wreck = new("Wreck");
        wreck.transform.SetPositionAndRotation(root.position, root.rotation);

        foreach (SpriteRenderer source in root.GetComponentsInChildren<SpriteRenderer>(false))
        {
            if (source.sprite == null || !source.enabled) continue;

            // 그림자·실드 원은 몸이 아니다. 유닛 전체를 훑을 때 섞여 들어온다.
            if (source.GetComponentInParent<Shadow>() != null) continue;
            if (source.GetComponentInParent<ShieldHitArea>() != null) continue;

            CopyInto(wreck.transform, source, _wreckTint);
            source.enabled = false;
        }

        Vector2 drift = Random.insideUnitCircle * LootWreckSpawner.WreckDrift;
        float spin = Random.Range(-40f, 40f);
        PartDebris pieces = wreck.AddComponent<PartDebris>();
        pieces.Launch(drift, spin, _wreckLifetime);
        if (_wreckLoot != null)
        {
            if (_wreckLoot.TryTakeSpawned(out LootContainer loot)) pieces.AnchorTo(loot);
            else { MarkPendingFrame(); _pendingWreck = pieces; }
        }

        EffectPlayer.Play(_wreckEffect, root.position, Vector2.up);
        SoundManager.Play(_wreckSound, root.position);

        OnAnyBrokenEvent?.Invoke(root.position, true);
    }

    /// <summary>스프라이트 하나를 어둡게 칠한 복제본으로 <paramref name="parent"/> 밑에. 진영 발광은 끈다(죽은 쇠붙이). 보스 다리 잔해(<see cref="SpiderLegRig"/>)도 쓴다.</summary>
    public static void CopyInto(Transform parent, SpriteRenderer source, Color tint)
    {
        GameObject piece = new(source.name);
        piece.transform.SetParent(parent, false);
        piece.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
        piece.transform.localScale = Divide(source.transform.lossyScale, parent.lossyScale);

        SpriteRenderer copy = piece.AddComponent<SpriteRenderer>();
        ArtSlotSprite.CopyShape(source, copy); // 그림 + Sliced 크기
        copy.flipX = source.flipX;
        copy.flipY = source.flipY;
        copy.sharedMaterial = HitFlashFeedback.OriginalMaterial(source); // 번쩍이는 중이면 흰 재질을 물려받지 않게
        copy.sortingLayerID = source.sortingLayerID;
        copy.sortingOrder = source.sortingOrder;
        copy.color = source.color * tint;
        if (copy.sharedMaterial != null && copy.sharedMaterial.HasProperty(GlowStrengthId))
        {
            var block = new MaterialPropertyBlock();
            block.SetFloat(GlowStrengthId, 0f);
            copy.SetPropertyBlock(block);
        }
    }

    private static readonly int GlowStrengthId = Shader.PropertyToID("_GlowStrength");

    private static Vector3 Divide(Vector3 a, Vector3 b)
        => new(a.x / Safe(b.x), a.y / Safe(b.y), a.z / Safe(b.z));

    private static float Safe(float v) => Mathf.Abs(v) < 0.0001f ? 1f : v;

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }
}
