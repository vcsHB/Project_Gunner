using System;
using UnityEngine;

/// <summary>
/// 보스의 부술 수 있는 부위(다리·팔). 자기 체력이 있고, 아래 <see cref="HitBox"/>에 맞은 피해를 먼저 받는다
/// (<see cref="DamageData.bossPart"/> → <see cref="Health"/>). 부서지면 히트박스를 꺼서 뒤의 몸통이 맞는다.
/// 메카 파츠(<see cref="MechaPartHealth"/>, 슬롯 기준)와 따로 — 보스는 슬롯이 아니라 부위가 여럿이다.
/// 관리·연출은 <see cref="BossController"/>가 한다. 풀링 안 함(기체와 같이 사라진다).
/// </summary>
public class BossPart : MonoBehaviour
{
    [SerializeField, Min(1f)] private float _maxHealth = 150f;

    [Tooltip("부서지면 어둡게 칠할 그림. 비우면 아래 스프라이트 전부.")]
    [SerializeField] private SpriteRenderer[] _visuals;

    [SerializeField] private Color _brokenTint = new(0.16f, 0.13f, 0.12f, 1f);

    [Header("부서진 뒤(다듬기 1 — 멀리서도 부서진 게 보이게)")]
    [Tooltip("부서진 부위가 이 색으로 천천히 달아올랐다 식는다(불씨). 알파 0이면 안 함.")]
    [SerializeField] private Color _emberColor = new(0.9f, 0.25f, 0.1f, 1f);
    [SerializeField, Min(0.1f)] private float _emberPeriod = 1.2f;
    [Tooltip("부서진 동안 이 간격으로 연기. None이면 안 함(그림 = ART FX_Smoke).")]
    [SerializeField] private PoolType _smokeEffect = PoolType.None;
    [SerializeField, Min(0.1f)] private float _smokeInterval = 0.6f;

    /// <summary>부서졌다. (부위)</summary>
    public event Action<BossPart> OnBrokenEvent;

    private float _current;
    private Collider2D[] _colliders;
    private Color[] _originalColors;
    private float _nextSmokeAt;

    public float Current => _current;
    public float Max => _maxHealth;
    public bool IsBroken { get; private set; }

    private void Awake()
    {
        _colliders = GetComponentsInChildren<Collider2D>(true);
        if (_visuals == null || _visuals.Length == 0) _visuals = GetComponentsInChildren<SpriteRenderer>(true);

        _originalColors = new Color[_visuals.Length];
        for (int i = 0; i < _visuals.Length; i++)
            if (_visuals[i] != null) _originalColors[i] = _visuals[i].color;

        ResetPart();
    }

    public void ResetPart()
    {
        _current = _maxHealth;
        IsBroken = false;
        SetBrokenLook(false);
    }

    /// <summary>이 부위가 피해를 받았나. 부서졌으면 false(몸통이 받는다).</summary>
    public bool TryAbsorb(float damage)
    {
        if (IsBroken) return false;

        _current -= damage;
        if (_current > 0f) return true;

        _current = 0f;
        IsBroken = true;
        SetBrokenLook(true);
        OnBrokenEvent?.Invoke(this);
        return true;
    }

    private void Update()
    {
        if (!IsBroken || _visuals == null) return;

        if (_emberColor.a > 0f)
        {
            // 0 → 1 → 0. 부서진 색에서 불씨 색 쪽으로 절반까지만.
            float t = 0.5f - 0.5f * Mathf.Cos(Time.time * Mathf.PI * 2f / _emberPeriod);
            for (int i = 0; i < _visuals.Length; i++)
            {
                if (_visuals[i] == null) continue;
                Color dark = _originalColors[i] * _brokenTint;
                _visuals[i].color = Color.Lerp(dark, _emberColor * _originalColors[i].a, t * 0.5f);
            }
        }

        if (_smokeEffect != PoolType.None && Time.time >= _nextSmokeAt)
        {
            _nextSmokeAt = Time.time + _smokeInterval;
            EffectPlayer.Play(_smokeEffect, transform.position, Vector2.up);
        }
    }

    private void SetBrokenLook(bool broken)
    {
        if (_colliders != null)
            for (int i = 0; i < _colliders.Length; i++)
                if (_colliders[i] != null) _colliders[i].enabled = !broken;

        if (_visuals == null) return;
        for (int i = 0; i < _visuals.Length; i++)
            if (_visuals[i] != null) _visuals[i].color = broken ? _originalColors[i] * _brokenTint : _originalColors[i];
    }
}
