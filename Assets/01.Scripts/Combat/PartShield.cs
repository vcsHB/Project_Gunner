using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 파츠 자체 실드 — 그 파츠에 딱 붙어 <b>그 파츠의 히트박스에 맞은 타격만</b> 받는다. 주로 적.
/// 원형 실드(<see cref="ShieldStatus"/>)가 남아 있으면 그쪽이 먼저고, 이건 원형 실드가 없을 때만 쓴다(<see cref="Health.ApplyDamage"/>).
///
/// 런타임에 붙는다 — <see cref="Enemy"/>가 유닛 데이터(<see cref="UnitDataSO.PartShields"/>)대로. 코어는 코어 파츠 루트, 팔·추진체는 <b>소켓</b>에
/// (팔은 손이 나중에 소켓 아래에 단다 — 무기를 갈아도 실드는 남고, 그림은 아래가 바뀌면 다시 만든다).
/// 판정 콜라이더를 따로 두지 않는다 — 파츠 히트박스가 곧 실드 모양이다("여유 공간 없이").
/// 그림은 파츠 스프라이트를 살짝 키운 반투명 복사본(임시).
///
/// 회복은 원형 실드와 같은 규칙(맞으면 대기 처음부터)이지만 전력을 쓰지 않는다 — 적에는 전력이 없다.
/// 파츠가 부서지면 파츠와 함께 사라진다.
/// </summary>
public class PartShield : MonoBehaviour
{
    [Serializable]
    public struct Spec
    {
        public EquipSlotType slot;
        [Min(0f)] public float max;
        [Min(0f)] public float regenDelay;
        [Min(0f)] public float regenRate;
        public ShieldTraits traits;
    }

    private static readonly Color VisualColor = new(0.45f, 0.85f, 1f, 0.35f);
    private const float VisualScale = 1.12f;

    /// <summary>(현재, 최대)</summary>
    public event Action<float, float> OnChangedEvent;

    private Spec _spec;
    private float _current;
    private float _sinceLastHit = float.MaxValue;
    private readonly List<GameObject> _visuals = new();
    private Color _visualColor = VisualColor;

    /// <summary>그림 색을 바꾼다(적 실드 = 주황빨강, <see cref="HostileLook"/>). 알파는 기본 그대로 — 다시 깔아도 유지된다.</summary>
    public void SetTint(Color color)
    {
        color.a = VisualColor.a;
        _visualColor = color;
        for (int i = 0; i < _visuals.Count; i++)
            if (_visuals[i] != null && _visuals[i].TryGetComponent(out SpriteRenderer sr)) sr.color = color;
    }

    public EquipSlotType Slot => _spec.slot;
    public ShieldTraits Traits => _spec.traits;
    public float Current => _current;
    public float Max => _spec.max;
    public bool IsUp => _current > 0f;

    /// <summary>붙인 직후 부른다. 가득 찬 채로 시작한다.</summary>
    public void Configure(Spec spec)
    {
        _spec = spec;
        _sinceLastHit = float.MaxValue;
        BuildVisuals();
        Set(spec.max);
    }

    /// <summary>실드 몫을 깎는다. 남아 있었으면 true. 넘친 몫은 버린다. 맞으면 회복 대기는 늘 처음부터.</summary>
    public bool Absorb(float share)
    {
        _sinceLastHit = 0f;
        if (_current <= 0f) return false;

        Set(_current - Mathf.Max(0f, share));
        return true;
    }

    private int _lastChildCount = -1;

    private void Update()
    {
        // 소켓 아래에 팔이 새로 붙거나 바뀌었으면 그림을 다시 깐다.
        if (CountParts() != _lastChildCount)
        {
            BuildVisuals();
            bool up = _current > 0f;
            for (int i = 0; i < _visuals.Count; i++) _visuals[i].SetActive(up);
        }

        if (_sinceLastHit < float.MaxValue) _sinceLastHit += Time.deltaTime;

        if (_current >= _spec.max || _sinceLastHit < _spec.regenDelay || _spec.regenRate <= 0f) return;

        Set(Mathf.Min(_spec.max, _current + _spec.regenRate * Time.deltaTime));
    }

    private void Set(float value)
    {
        float clamped = Mathf.Clamp(value, 0f, _spec.max);
        bool wasUp = _current > 0f;

        if (Mathf.Approximately(clamped, _current) && wasUp == clamped > 0f) return;

        _current = clamped;

        bool up = _current > 0f;
        for (int i = 0; i < _visuals.Count; i++)
            if (_visuals[i] != null && _visuals[i].activeSelf != up) _visuals[i].SetActive(up);

        OnChangedEvent?.Invoke(_current, _spec.max);
    }

    /// <summary>파츠의 스프라이트마다 반투명 복사본을 한 칸 위에 깐다. 그림자·이미 만든 것은 건너뛴다.</summary>
    private void BuildVisuals()
    {
        for (int i = 0; i < _visuals.Count; i++)
            if (_visuals[i] != null) Destroy(_visuals[i]);
        _visuals.Clear();

        _lastChildCount = CountParts();

        SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer source = renderers[i];
            if (source.sprite == null || source.name.Contains("Shadow") || source.name == VisualName) continue;

            // 다른 소켓에 달린 파츠(코어 아래의 팔)는 그 파츠 몫이다 — 코어 실드가 팔까지 감싸지 않게.
            MechaSocket socket = source.GetComponentInParent<MechaSocket>();
            if (socket != null && socket.transform != transform && socket.transform.IsChildOf(transform)) continue;

            GameObject go = new(VisualName);
            go.transform.SetParent(source.transform, false);
            go.transform.localScale = Vector3.one * VisualScale;

            SpriteRenderer copy = go.AddComponent<SpriteRenderer>();
            copy.sprite = source.sprite;
            copy.flipX = source.flipX;
            copy.flipY = source.flipY;
            copy.color = _visualColor;
            copy.sortingLayerID = source.sortingLayerID;
            copy.sortingOrder = source.sortingOrder + 1;

            _visuals.Add(go);
        }
    }

    /// <summary>실드 껍질 렌더러 이름 — <see cref="FactionGlow"/>가 빼는 데 쓴다.</summary>
    public const string VisualName = "PartShieldVisual";

    // 바로 아래 자식 수 — 실드 그림은 뺀다(지우는 것은 프레임 끝이라 이름으로 거른다).
    private int CountParts()
    {
        int count = 0;
        for (int i = 0; i < transform.childCount; i++)
            if (transform.GetChild(i).name != VisualName) count++;
        return count;
    }
}
