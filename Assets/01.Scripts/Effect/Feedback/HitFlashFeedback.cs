using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맞으면 <b>맞은 부위만</b> 잠깐 밝게 번쩍인다(E-1 — 어디를 쳤는지). 유닛 루트(<see cref="Health"/>와 같은 오브젝트)에 붙인다.
///
/// 범위 — 보스 부위(<see cref="DamageData.bossPart"/>)면 그 부위 그림(<see cref="BossPart.Visuals"/>)만, 보스 몸이면 부위 그림을 뺀 나머지.
/// 메카는 렌더러가 속한 소켓 슬롯(<see cref="HitBox.Part"/>와 같은 규칙 — 가장 가까운 상위 <see cref="MechaSocket"/>, 없으면 코어)이
/// <see cref="DamageData.hitPart"/>와 같은 것만. 소켓 없는 유닛은 전부 코어 = 몸 전체(예전과 같음). 맞은 자리 없는 피해(지속 피해)도 몸 전체.
/// 게스트 화면은 호스트가 보낸 맞음(<see cref="Health.PlayRemoteHit"/>)이 부위째 오므로 같은 길.
/// 번쩍이는 중 다른 부위가 맞으면 더한다(먼저 번쩍이던 부위도 같이 끝난다).
///
/// 두 길 — 렌더러 재질이
/// - <c>Gunner/CommonUnit</c>(두께 재질)이면 재질은 그대로, 렌더러별 <see cref="MaterialPropertyBlock"/>으로 <c>_HitBlinkLevel</c>만 올린다.
/// - 그 밖(Sprite-Lit-Default 등)이면 <see cref="_flashMaterial"/>(CommonUnit, 두께 0, 번쩍임 값이 박힌 재질)로 잠깐 바꾼다.
/// 바꾼 동안의 원래 재질은 <see cref="OriginalMaterial"/>로 묻는다 — <see cref="PartBreakFeedback"/>이 조각·잔해를 복사할 때
/// 번쩍이는 재질을 물려받아 하얗게 남지 않게.
///
/// 렌더러 → (슬롯, 보스 부위인가)는 처음 맞을 때 한 번 모아 둔다(<see cref="_cache"/>). 조립(<see cref="MechaAssembler.OnAssembledEvent"/>)·보스 부위 부서짐·
/// 지워진 렌더러를 만나면 다시 모은다. 그림자·실드 원은 부위 쪽 그림에서도 뺀다.
/// 실드만 맞고 몸은 안 깎였으면 번쩍이지 않는다. 시간은 실시간 — 멈칫 중에 길어지지 않는다.
/// </summary>
public class HitFlashFeedback : MonoBehaviour
{
    private static readonly int LevelId = Shader.PropertyToID("_HitBlinkLevel");
    private static readonly int BuildRemainingId = Shader.PropertyToID("_BuildRemaining");
    private const string CommonUnitShader = "Gunner/CommonUnit";

    [Tooltip("CommonUnit이 아닌 렌더러에 잠깐 씌울 재질. 번쩍임 세기는 이 재질의 Hit Blink Level.")]
    [SerializeField] private Material _flashMaterial;
    [Tooltip("CommonUnit 렌더러의 번쩍임 세기(0~1).")]
    [SerializeField, Range(0f, 1f)] private float _strength = 0.55f;
    [SerializeField, Min(0.01f)] private float _duration = 0.06f;

    private Health _health;
    private BossController _boss;
    private float _until = -1f;
    private bool _flashing;

    private struct Entry
    {
        public SpriteRenderer renderer;
        public EquipSlotType slot;
        public bool inBossPart;
    }

    private readonly List<Entry> _cache = new();
    private bool _cacheValid;
    private MechaAssembler _assembler;

    private readonly List<SpriteRenderer> _blocked = new();
    private readonly List<SpriteRenderer> _swapped = new();

    private static readonly Dictionary<SpriteRenderer, Material> s_originals = new();
    private static readonly List<SpriteRenderer> s_buffer = new();
    private static MaterialPropertyBlock s_block;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_originals.Clear();

    /// <summary>번쩍이는 중이면 원래 재질, 아니면 지금 재질. 렌더러를 복사할 때 쓴다.</summary>
    public static Material OriginalMaterial(SpriteRenderer r)
        => s_originals.TryGetValue(r, out Material m) ? m : r.sharedMaterial;

    private void Awake()
    {
        _health = GetComponent<Health>();
        _boss = GetComponentInChildren<BossController>(true);
        _assembler = GetComponentInChildren<MechaAssembler>(true);
    }

    private void OnEnable()
    {
        if (_health != null) _health.OnDamagedEvent += HandleDamaged;
        if (_assembler != null) _assembler.OnAssembledEvent += Invalidate;
        if (_boss != null) _boss.OnPartBrokenEvent += HandlePartBroken;
        _cacheValid = false;
    }

    private void OnDisable()
    {
        if (_health != null) _health.OnDamagedEvent -= HandleDamaged;
        if (_assembler != null) _assembler.OnAssembledEvent -= Invalidate;
        if (_boss != null) _boss.OnPartBrokenEvent -= HandlePartBroken;
        Restore();
    }

    private void Invalidate() => _cacheValid = false;

    private void HandlePartBroken(BossPart part, Vector2 at) => _cacheValid = false;

    private void OnDestroy() => Restore();

    private void HandleDamaged(DamageData data)
    {
        if (data.armorDamage <= 0f) return;

        _until = Time.unscaledTime + _duration;

        if (data.bossPart != null && data.bossPart.Visuals != null && data.bossPart.Visuals.Count > 0)
        {
            IReadOnlyList<SpriteRenderer> visuals = data.bossPart.Visuals;
            for (int i = 0; i < visuals.Count; i++)
                if (visuals[i] != null && !Excluded(visuals[i])) Flash(visuals[i]);
        }
        else
        {
            bool whole = !data.hasHitPoint;
            EquipSlotType part = data.hitPart == EquipSlotType.None ? EquipSlotType.Core : data.hitPart;

            if (!_cacheValid) BuildCache();
            for (int i = 0; i < _cache.Count; i++)
            {
                Entry e = _cache[i];
                if (e.renderer == null) { _cacheValid = false; continue; } // 지워졌다 — 다음에 다시 모은다
                if (!whole && (e.inBossPart || e.slot != part)) continue;
                Flash(e.renderer);
            }
        }

        _flashing = _blocked.Count > 0 || _swapped.Count > 0;
    }

    private void Flash(SpriteRenderer r)
    {
        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r.sprite == null || r.sharedMaterial == null) return;

        if (r.sharedMaterial.shader.name == CommonUnitShader)
        {
            if (_blocked.Contains(r)) return;
            _blocked.Add(r);
            SetLevel(r, _strength);
        }
        else if (_flashMaterial != null && !s_originals.ContainsKey(r))
        {
            _swapped.Add(r);
            s_originals[r] = r.sharedMaterial;
            r.sharedMaterial = _flashMaterial;
        }
    }

    private void BuildCache()
    {
        _cache.Clear();
        GetComponentsInChildren(true, s_buffer);
        for (int i = 0; i < s_buffer.Count; i++)
        {
            SpriteRenderer r = s_buffer[i];
            if (Excluded(r)) continue;
            _cache.Add(new Entry { renderer = r, slot = SlotOf(r), inBossPart = InBossPart(r) });
        }
        s_buffer.Clear();
        _cacheValid = true;
    }

    private static bool Excluded(SpriteRenderer r)
        => r.GetComponentInParent<Shadow>(true) != null || r.GetComponentInParent<ShieldHitArea>(true) != null;

    /// <summary>렌더러가 속한 부위 — <see cref="HitBox.Part"/>와 같은 규칙.</summary>
    private static EquipSlotType SlotOf(SpriteRenderer r)
    {
        MechaSocket socket = r.GetComponentInParent<MechaSocket>();
        return socket != null && socket.Slot != EquipSlotType.None ? socket.Slot : EquipSlotType.Core;
    }

    /// <summary>보스 부위의 그림인가(몸을 맞았을 때 뺀다).</summary>
    private bool InBossPart(SpriteRenderer r)
    {
        if (_boss == null || _boss.Parts == null) return false;
        IReadOnlyList<BossPart> parts = _boss.Parts;
        for (int i = 0; i < parts.Count; i++)
        {
            BossPart p = parts[i];
            if (p == null || p.Visuals == null) continue;
            IReadOnlyList<SpriteRenderer> visuals = p.Visuals;
            for (int k = 0; k < visuals.Count; k++)
                if (visuals[k] == r) return true;
        }
        return false;
    }

    private void Update()
    {
        if (_flashing && Time.unscaledTime >= _until) Restore();
    }

    private void Restore()
    {
        if (!_flashing) return;

        for (int i = 0; i < _blocked.Count; i++)
            if (_blocked[i] != null) ClearLevel(_blocked[i]);

        for (int i = 0; i < _swapped.Count; i++)
        {
            SpriteRenderer r = _swapped[i];
            if (s_originals.TryGetValue(r, out Material m))
            {
                if (r != null) r.sharedMaterial = m;
                s_originals.Remove(r);
            }
        }

        _blocked.Clear();
        _swapped.Clear();
        _flashing = false;
    }

    /// <summary>
    /// 번쩍임 끝 — 블록을 비워 SRP Batcher로 돌려보낸다(블록 있는 렌더러는 배처에서 빠진다).
    /// <see cref="SpriteExtrusion"/>이 블록을 쓰는 렌더러만 블록을 두고 값만 0.
    /// </summary>
    private static void ClearLevel(SpriteRenderer r)
    {
        if (r.TryGetComponent(out SpriteExtrusion extrusion) && extrusion.isActiveAndEnabled) { SetLevel(r, 0f); return; }
        // 짓는 중(건설 디졸브 블록)이면 블록을 두고 값만 0 — null이면 디졸브까지 지워진다.
        s_block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(s_block);
        if (s_block.HasFloat(BuildRemainingId)) SetLevel(r, 0f);
        else r.SetPropertyBlock(null);
    }

    private static void SetLevel(SpriteRenderer r, float level)
    {
        s_block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(s_block);
        s_block.SetFloat(LevelId, level);
        r.SetPropertyBlock(s_block);
    }
}
