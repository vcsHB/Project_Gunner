using UnityEngine;

/// <summary>
/// 팔을 조준점 쪽으로 조금 돌리고, 쏠 때 반동으로 튀게 한다 — <b>표현</b>(2026-12-17).
///
/// 팔(소켓 아래 <see cref="HandActionBase"/>)의 로컬 회전만 쓴다. 기준은 상체 정면(<see cref="MechaRotationController.CoreAngle"/>):
/// 팔 자리 → 조준점 방향과 상체 정면의 차이를 ±<see cref="_maxAngle"/>로 잘라 부드럽게 따라간다. 조준점이 몸 가까이면 정면(<see cref="AimPointRule"/>).
/// 탄은 무기가 따로 총구 → 조준점으로 쏜다(<see cref="PlayerRangedWeapon.FireDirection"/>) — 팔 각도가 판정을 끌고 가지 않는다.
///
/// 로컬 z 회전은 팔 자신의 좌우 반전(스케일)과 무관하게 부모 공간에서 반시계다 — 조상에 음수 스케일이 없다는 전제.
/// 실행 순서는 기체 회전(<see cref="AimExecutionOrder.MechaRotation"/>) 다음.
/// </summary>
[DefaultExecutionOrder(AimExecutionOrder.MechaRotation + 10)]
[RequireAgentComponent(typeof(PlayerHandController))]
public class MechaArmAim : MonoBehaviour, IAgentComponent
{
    [Tooltip("상체 정면에서 팔이 돌 수 있는 최대 각도(도).")]
    [SerializeField, Range(0f, 45f)] private float _maxAngle = 20f;

    [Tooltip("팔이 목표 각도를 따라가는 속도(도/초).")]
    [SerializeField, Min(1f)] private float _followSpeed = 240f;

    [Tooltip("반동 1당 팔이 바깥으로 튀는 각도(도).")]
    [SerializeField, Min(0f)] private float _kickPerRecoil = 4f;

    [Tooltip("튐의 최대 각도(도).")]
    [SerializeField, Min(0f)] private float _maxKick = 12f;

    [Tooltip("튐이 돌아오는 속도(도/초).")]
    [SerializeField, Min(1f)] private float _kickRecover = 60f;

    private Player _player;
    private PlayerAimController _aim;
    private MechaRotationController _rotation;
    private PlayerHandController _hands;

    private float[] _angles;
    private float[] _kicks;
    private PlayerRangedWeapon[] _subscribed;

    public void Initialize(Agent owner) => _player = owner as Player;

    public void AfterInitialize()
    {
        if (_player == null) return;

        _aim = _player.GetCompo<PlayerAimController>();
        _rotation = _player.GetCompo<MechaRotationController>();
        _hands = _player.GetCompo<PlayerHandController>();
        if (_hands == null) return;

        int n = _hands.MountCount;
        _angles = new float[n];
        _kicks = new float[n];
        _subscribed = new PlayerRangedWeapon[n];

        _hands.OnHandChangedEvent += HandleHandChanged;
        for (int i = 0; i < n; i++) Subscribe(i, _hands.HandAt(i));
    }

    public void Dispose()
    {
        if (_hands != null)
        {
            _hands.OnHandChangedEvent -= HandleHandChanged;
            for (int i = 0; i < _subscribed.Length; i++) Subscribe(i, null);
        }

        _hands = null;
    }

    private void HandleHandChanged(EquipSlotType slot, HandActionBase hand)
    {
        for (int i = 0; i < _hands.MountCount; i++)
        {
            if (_hands.SlotAt(i) != slot) continue;
            _angles[i] = 0f;
            _kicks[i] = 0f;
            Subscribe(i, hand);
        }
    }

    private void Subscribe(int index, HandActionBase hand)
    {
        if (_subscribed[index] != null) _subscribed[index].OnFiredEvent -= KickHandler(index);
        _subscribed[index] = hand as PlayerRangedWeapon;
        if (_subscribed[index] != null) _subscribed[index].OnFiredEvent += KickHandler(index);
    }

    // 팔마다 고정된 처리기 — 구독을 정확히 걷으려면 같은 위임 인스턴스여야 한다.
    private System.Action<float>[] _handlers;
    private System.Action<float> KickHandler(int index)
    {
        _handlers ??= new System.Action<float>[_subscribed.Length];
        return _handlers[index] ??= recoil => Kick(index, recoil);
    }

    private void Kick(int index, float recoil)
        => _kicks[index] = Mathf.Min(_kicks[index] + Mathf.Max(0.25f, recoil) * _kickPerRecoil, _maxKick);

    private void LateUpdate()
    {
        if (_hands == null || _aim == null || _rotation == null) return;

        float dt = Time.deltaTime;
        float coreAngle = _rotation.CoreAngle;
        // 아무도 안 탄 기체(주둔지에 세워 둔 것)는 조준점이 멈춘 값이라 정면.
        bool usePoint = _player.IsControlled && AimPointRule.UsesPoint(_aim);

        for (int i = 0; i < _angles.Length; i++)
        {
            HandActionBase hand = _hands.HandAt(i);
            if (hand == null) continue;

            float target = 0f;
            if (usePoint)
            {
                Vector2 to = _aim.AimPosition - (Vector2)hand.transform.position;
                if (to.sqrMagnitude > 0.01f)
                    target = Mathf.Clamp(Mathf.DeltaAngle(coreAngle, Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg), -_maxAngle, _maxAngle);
            }

            _angles[i] = Mathf.MoveTowards(_angles[i], target, _followSpeed * dt);
            _kicks[i] = Mathf.MoveTowards(_kicks[i], 0f, _kickRecover * dt);

            // 바깥으로 튄다 — 왼팔은 반시계(+), 오른팔은 시계(−).
            float outward = _hands.SlotAt(i) == EquipSlotType.ArmRight ? -1f : 1f;
            hand.transform.localRotation = Quaternion.Euler(0f, 0f, _angles[i] + _kicks[i] * outward);
        }
    }
}
