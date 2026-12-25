using System;
using UnityEngine;

/// <summary>
/// 매복 — 땅에 숨어 있다가 기체가 <see cref="_triggerRange"/> 안에 들어오면 튀어나온다. 한 번 나오면 다시 숨지 않는다.
///
/// 숨은 동안: 노려질 수 없다(<see cref="TargetBase.SetTargetType"/> None — 탄이 지나가고 유도탄·미니맵이 못 본다),
/// 몸(<see cref="_body"/>)·그림자를 끄고 흙더미(<see cref="_mound"/>)만 보인다. AI는 멈춘다(<see cref="EnemyAIController"/>가 <see cref="Holds"/>를 본다).
/// 튀어나옴: <see cref="_emergeTime"/> 동안 몸이 보이고 맞지만 아직 쏘지 않는다 — 피할 틈. 끝나면 보통 AI.
/// 지휘자(경계 증원·습격)가 붙으면 숨지 않고 바로 나온다 — 쫓아오라고 부른 적이 땅에 박혀 있으면 안 된다.
/// </summary>
public class UnitBurrow : MonoBehaviour, IAgentComponent
{
    [Tooltip("이 거리 안에 기체가 들어오면 튀어나온다.")]
    [SerializeField, Min(0.5f)] private float _triggerRange = 5f;

    [Tooltip("튀어나와서 움직이기까지(초). 이 사이 맞지만 쏘지 않는다.")]
    [SerializeField, Min(0f)] private float _emergeTime = 0.45f;

    [Tooltip("숨은 동안 끌 몸(그림·히트박스가 달린 쪽).")]
    [SerializeField] private GameObject _body;

    [Tooltip("숨은 동안 끌 그림자 등. 없어도 된다.")]
    [SerializeField] private GameObject[] _hideAlso;

    [Tooltip("숨은 동안만 보이는 흙더미. 없어도 된다.")]
    [SerializeField] private GameObject _mound;

    public enum BurrowState { Hidden, Emerging, Out }

    /// <summary>튀어나오기 시작했다(연출: 흙 튐·소리).</summary>
    public event Action OnEmergeEvent;

    public BurrowState State { get; private set; } = BurrowState.Hidden;

    /// <summary>AI를 붙잡고 있나 — 숨었거나 튀어나오는 중.</summary>
    public bool Holds => State != BurrowState.Out;

    public float TriggerRange => _triggerRange;

    private Agent _owner;
    private TargetBase _target;
    private EnemyAIController _ai;
    private float _left;

    public void Initialize(Agent owner) => _owner = owner;

    public void AfterInitialize()
    {
        _target = _owner.GetCompo<TargetBase>();
        _ai = _owner.GetCompo<EnemyAIController>();
        Hide();
    }

    public void Dispose() { }

    private void Hide()
    {
        State = BurrowState.Hidden;
        if (_target != null) _target.SetTargetType(TargetType.None);
        SetVisible(false);
    }

    private void SetVisible(bool body)
    {
        if (_body != null) _body.SetActive(body);
        if (_hideAlso != null)
            for (int i = 0; i < _hideAlso.Length; i++)
                if (_hideAlso[i] != null) _hideAlso[i].SetActive(body);
        if (_mound != null) _mound.SetActive(!body);
    }

    /// <summary>튀어나온다. 이미 나왔으면 아무것도 안 한다. 맞으면·검증·치트도 이걸.</summary>
    public void Emerge()
    {
        if (State != BurrowState.Hidden) return;

        State = BurrowState.Emerging;
        _left = _emergeTime;
        SetVisible(true);
        if (_target != null) _target.ResetTargetType();
        OnEmergeEvent?.Invoke();
    }

    private void Update()
    {
        if (_owner == null || _owner.IsDead) return;

        switch (State)
        {
            case BurrowState.Hidden:
                if ((_ai != null && _ai.Director != null) || PlayerWithin(_triggerRange)) Emerge();
                return;

            case BurrowState.Emerging:
                _left -= Time.deltaTime;
                if (_left <= 0f) State = BurrowState.Out;
                return;
        }
    }

    private bool PlayerWithin(float range)
    {
        Vector2 at = transform.position;
        float r2 = range * range;

        for (int i = 0; i < PlayerPilot.All.Count; i++)
        {
            Player mecha = PlayerPilot.All[i].Mecha;
            if (mecha != null && !mecha.IsDead && ((Vector2)mecha.transform.position - at).sqrMagnitude <= r2)
                return true;
        }

        return false;
    }
}
