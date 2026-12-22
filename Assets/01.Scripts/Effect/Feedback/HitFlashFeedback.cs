using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맞으면 몸 전체가 <b>잠깐 밝게</b> 번쩍인다. 유닛 루트(<see cref="Health"/>와 같은 오브젝트)에 붙인다.
///
/// 두 길 — 렌더러 재질이
/// - <c>Gunner/CommonUnit</c>(두께 재질)이면 재질은 그대로, 렌더러별 <see cref="MaterialPropertyBlock"/>으로 <c>_HitBlinkLevel</c>만 올린다.
/// - 그 밖(Sprite-Lit-Default 등)이면 <see cref="_flashMaterial"/>(CommonUnit, 두께 0, 번쩍임 값이 박힌 재질)로 잠깐 바꾼다.
/// 바꾼 동안의 원래 재질은 <see cref="OriginalMaterial"/>로 묻는다 — <see cref="PartBreakFeedback"/>이 조각·잔해를 복사할 때
/// 번쩍이는 재질을 물려받아 하얗게 남지 않게.
///
/// 렌더러는 번쩍일 때마다 다시 모은다 — 조립 메카는 파츠가 바뀌고 부서진다. 그림자·실드 원은 뺀다.
/// 실드만 맞고 몸은 안 깎였으면 번쩍이지 않는다. 시간은 실시간 — 멈칫 중에 길어지지 않는다.
/// </summary>
public class HitFlashFeedback : MonoBehaviour
{
    private static readonly int LevelId = Shader.PropertyToID("_HitBlinkLevel");
    private const string CommonUnitShader = "Gunner/CommonUnit";

    [Tooltip("CommonUnit이 아닌 렌더러에 잠깐 씌울 재질. 번쩍임 세기는 이 재질의 Hit Blink Level.")]
    [SerializeField] private Material _flashMaterial;
    [Tooltip("CommonUnit 렌더러의 번쩍임 세기(0~1).")]
    [SerializeField, Range(0f, 1f)] private float _strength = 0.55f;
    [SerializeField, Min(0.01f)] private float _duration = 0.06f;

    private Health _health;
    private float _until = -1f;
    private bool _flashing;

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

    private void Awake() => _health = GetComponent<Health>();

    private void OnEnable()
    {
        if (_health != null) _health.OnDamagedEvent += HandleDamaged;
    }

    private void OnDisable()
    {
        if (_health != null) _health.OnDamagedEvent -= HandleDamaged;
        Restore();
    }

    private void OnDestroy() => Restore();

    private void HandleDamaged(DamageData data)
    {
        if (data.armorDamage <= 0f) return;

        _until = Time.unscaledTime + _duration;
        if (_flashing) return;

        GetComponentsInChildren(false, s_buffer);
        for (int i = 0; i < s_buffer.Count; i++)
        {
            SpriteRenderer r = s_buffer[i];
            if (!r.enabled || r.sprite == null || r.sharedMaterial == null) continue;
            if (r.GetComponentInParent<Shadow>() != null || r.GetComponentInParent<ShieldHitArea>() != null) continue;

            if (r.sharedMaterial.shader.name == CommonUnitShader)
            {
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

        s_buffer.Clear();
        _flashing = true;
    }

    private void Update()
    {
        if (_flashing && Time.unscaledTime >= _until) Restore();
    }

    private void Restore()
    {
        if (!_flashing) return;

        for (int i = 0; i < _blocked.Count; i++)
            if (_blocked[i] != null) SetLevel(_blocked[i], 0f);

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

    private static void SetLevel(SpriteRenderer r, float level)
    {
        s_block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(s_block);
        s_block.SetFloat(LevelId, level);
        r.SetPropertyBlock(s_block);
    }
}
