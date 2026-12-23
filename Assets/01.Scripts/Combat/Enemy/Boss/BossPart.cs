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

    [SerializeField] private Color _brokenTint = new(0.25f, 0.22f, 0.2f, 1f);

    /// <summary>부서졌다. (부위)</summary>
    public event Action<BossPart> OnBrokenEvent;

    private float _current;
    private Collider2D[] _colliders;
    private Color[] _originalColors;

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
