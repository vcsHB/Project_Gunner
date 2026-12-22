using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맞으면 몸 전체가 <b>잠깐 하얗게</b> 번쩍인다. 유닛 루트(<see cref="Health"/>와 같은 오브젝트)에 붙인다.
///
/// 스프라이트 재질을 단색 재질(<see cref="_flashMaterial"/>, GUI/Text Shader — 알파만 쓰고 색은 재질 색)로 잠깐 바꿨다 되돌린다.
/// 렌더러는 번쩍일 때마다 다시 모은다 — 조립 메카는 파츠가 바뀌고 부서진다. 그림자·실드 원은 뺀다.
/// 실드만 맞고 몸은 안 깎였으면 번쩍이지 않는다(실드가 따로 반응한다).
/// </summary>
public class HitFlashFeedback : MonoBehaviour
{
    [SerializeField] private Material _flashMaterial;
    [SerializeField, Min(0.01f)] private float _duration = 0.06f;

    private Health _health;
    private float _until = -1f;
    private bool _flashing;

    private readonly List<SpriteRenderer> _renderers = new();
    private readonly List<Material> _originals = new();
    private static readonly List<SpriteRenderer> s_buffer = new();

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

    private void HandleDamaged(DamageData data)
    {
        if (_flashMaterial == null || data.armorDamage <= 0f) return;

        _until = Time.time + _duration;
        if (_flashing) return;

        GetComponentsInChildren(false, s_buffer);
        for (int i = 0; i < s_buffer.Count; i++)
        {
            SpriteRenderer r = s_buffer[i];
            if (!r.enabled || r.sprite == null) continue;
            if (r.GetComponentInParent<Shadow>() != null || r.GetComponentInParent<ShieldHitArea>() != null) continue;

            _renderers.Add(r);
            _originals.Add(r.sharedMaterial);
            r.sharedMaterial = _flashMaterial;
        }

        s_buffer.Clear();
        _flashing = true;
    }

    private void Update()
    {
        if (_flashing && Time.time >= _until) Restore();
    }

    private void Restore()
    {
        if (!_flashing) return;

        for (int i = 0; i < _renderers.Count; i++)
            if (_renderers[i] != null) _renderers[i].sharedMaterial = _originals[i];

        _renderers.Clear();
        _originals.Clear();
        _flashing = false;
    }
}
