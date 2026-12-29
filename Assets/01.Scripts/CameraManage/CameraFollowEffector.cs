using UnityEngine;

/// <summary>
/// 카메라가 플레이어와 조준점 <b>사이</b>를 본다. 플레이어를 정확히 따라가면
/// 조준하는 쪽이 화면 가장자리라 멀리 있는 적이 안 보인다.
///
/// 치우치는 정도에 상한을 둔다. 조준점을 화면 밖까지 끌고 가면
/// 플레이어가 화면에서 밀려나 자기 위치를 놓친다.
///
/// 흔들림(CameraShakeEffector)과 겹치지 않도록 이 컴포넌트는 <b>리그의 위치·회전만</b> 옮긴다.
/// 흔들림은 그 아래 카메라의 로컬 좌표를 건드린다.
///
/// <b>회전</b> — 마우스 시점이면 기체의 차체 방향(<see cref="PlayerAimController.HullYaw"/>)이 화면 위로 오게 리그를 돌린다.
/// 카메라는 읽어서 돌기만 한다 — 시점은 기체의 것(판정)이다. 조립기 등을 보는 동안(<see cref="Focus"/>)은 지금 각도를 유지한다.
/// 치우침 상한은 화면 축 기준이라 돌린 좌표계에서 자른다.
/// </summary>
[DefaultExecutionOrder(AimExecutionOrder.CameraFollow)]
public class CameraFollowEffector : MonoBehaviour, ICameraEffector
{
    [Tooltip("따라갈 대상. 비우면 씬에서 Player를 찾는다.")]
    [SerializeField] private Transform _target;

    [Tooltip("실제로 움직일 오브젝트. 비우면 자기 자신.")]
    [SerializeField] private Transform _rig;
    [Header("따라가기")]
    [Tooltip("0이면 플레이어만, 1이면 조준점만 본다. 0.5면 정확히 중간.")]
    [SerializeField, Range(0f, 1f)] private float _aimWeight = 0.5f;

    [Tooltip("카메라가 치우칠 수 있는 최대치. x는 반너비, y는 반높이에 대한 비율이다. " +
             "절대 거리가 아니라 비율이라 해상도나 줌이 바뀌어도 화면 밖으로 나가지 않는다.")]
    [SerializeField] private Vector2 _maxAimOffsetRatio = new(0.35f, 0.35f);

    [Tooltip("따라붙는 부드러움. 작을수록 즉각적이다.")]
    [SerializeField] private float _smoothTime = 0.12f;

    [Header("회전")]
    [Tooltip("마우스 시점일 때 시점 방향이 화면 위로 오게 돈다.")]
    [SerializeField] private bool _rotateWithView = true;

    [Tooltip("회전 부드러움(초). 0이면 시점에 바로 붙는다 — 시점 자체가 이미 부드럽게 따라가므로(PlayerAimController) 여기서 또 늦추면 멀미가 난다.")]
    [SerializeField, Min(0f)] private float _rotationSmoothTime = 0f;

    [Header("마우스 시점 따라가기")]
    [Tooltip("기체를 화면 가운데에서 이만큼 아래에 둔다(반높이 비율) — 앞을 더 보여 준다. 0이면 정가운데.")]
    [SerializeField, Range(0f, 0.6f)] private float _lookAheadRatio = 0.2f;

    [Header("건설 시점")]
    [Tooltip("건설 모드에서 orthographicSize에 곱한다. 넓게 본다.")]
    [SerializeField, Min(0.1f)] private float _buildViewScale = 1.5f;

    [Tooltip("건설 시점 휠 줌 범위(건설 배율에 곱한다).")]
    [SerializeField] private Vector2 _buildZoomRange = new(0.4f, 2.5f);

    [Tooltip("건설 시점으로 돌고 옮겨 가는 부드러움(초).")]
    [SerializeField, Min(0f)] private float _buildBlendTime = 0.25f;

    [Header("화면 크기")]
    [Tooltip("씬 카메라의 orthographicSize에 곱한다. 1보다 크면 넓게 보인다(2026-12-06).")]
    [SerializeField, Min(0.1f)] private float _viewSizeScale = 1.35f;

    [Header("정조준 줌")]
    [Tooltip("정조준 중일 때 orthographicSize에 곱하는 값. 1보다 작으면 확대된다.")]
    [SerializeField, Range(0.3f, 1f)] private float _aimZoomScale = 0.85f;

    [Tooltip("줌이 바뀌는 속도.")]
    [SerializeField] private float _zoomSpeed = 6f;

    [Header("활공 줌")]
    [Tooltip("완전히 떴을 때 orthographicSize에 곱하는 값. 1보다 크면 멀리 보인다. 빨라진 만큼 앞을 더 보여준다. " +
             "(2026-12-06 이름을 바꿔 새 기본값 1.35가 들어가게 했다 — 예전 _glideZoomScale 1.15)")]
    [SerializeField, Range(1f, 2f)] private float _glideViewScale = 1.35f;

    [Header("사망 줌")]
    [Tooltip("죽어 있는 동안 orthographicSize에 곱하는 값. 카메라가 뒤로 빠진다.")]
    [SerializeField, Range(1f, 2.5f)] private float _deathZoomScale = 1.5f;

    [Tooltip("사망 줌으로 빠지는 속도. 평소 줌보다 느리게 — 천천히 물러나는 느낌.")]
    [SerializeField, Min(0.1f)] private float _deathZoomSpeed = 1.5f;

    private Camera _camera;
    private PlayerAimController _aim;
    private PlayerMoveController _move;
    private Player _player;

    // 기체가 아닌 곳을 잠깐 본다(조립기). 기체에 타면 풀린다.
    private bool _focusing;

    private Vector3 _velocity;
    private float _angleVelocity;

    // 마우스 시점 — 기체 자리만 부드럽게 따라가고, 앞보기 오프셋은 회전과 함께 바로 붙인다.
    // 오프셋까지 SmoothDamp에 넣으면 돌 때마다 오프셋이 기체 둘레를 휘돌며 늦게 따라와서 기체를 놓친 것처럼 보인다.
    private Vector3 _followPosition;
    private float _sourceSize = -1f;
    private bool _wasLookFollow;

    // 건설 시점 — 기체를 놓고, 회전 없이(격자에 맞게), WASD로 옮긴다(BuildPlacementController).
    private bool _buildView;
    private float _buildZoom = 1f;
    private Vector3 _buildPosition;
    private float _blendUntil;

    public bool IsBuildView => _buildView;

    /// <summary>건설 시점으로. 지금 보던 곳에서 시작한다.</summary>
    public void EnterBuildView()
    {
        if (_buildView) return;

        _buildView = true;
        _buildZoom = 1f;
        _buildPosition = _target != null ? _target.position : _rig.position;
        _blendUntil = Time.unscaledTime + _buildBlendTime;
    }

    /// <summary>기체로 돌아간다. 지금 카메라 자리에서 미끄러져 간다.</summary>
    public void ExitBuildView()
    {
        if (!_buildView) return;

        _buildView = false;
        _wasLookFollow = false;
        _blendUntil = Time.unscaledTime + _buildBlendTime;
    }

    /// <summary>건설 시점을 옮긴다(월드 유닛). 범위(<see cref="SetBuildBounds"/>) 안으로 자른다.</summary>
    public void PanBuildView(Vector2 delta)
    {
        if (_buildView) _buildPosition = ClampBuild(_buildPosition + (Vector3)delta);
    }

    /// <summary>건설 시점을 그곳으로 미끄러져 옮긴다(센터타워 창에서 기체를 고를 때).</summary>
    public void CenterBuildView(Vector2 at)
    {
        if (_buildView) _buildPosition = ClampBuild(new Vector3(at.x, at.y, _buildPosition.z));
    }

    /// <summary>건설 시점 중심이 머물 수 있는 범위(월드). 기지 격자 + 여유 — 가장자리 스크롤로 끝없이 흘러가지 않게.</summary>
    public void SetBuildBounds(Rect bounds)
    {
        _buildBounds = bounds;
        _hasBuildBounds = true;
        _buildPosition = ClampBuild(_buildPosition);
    }

    private Rect _buildBounds;
    private bool _hasBuildBounds;

    private Vector3 ClampBuild(Vector3 p)
    {
        if (!_hasBuildBounds) return p;
        return new Vector3(Mathf.Clamp(p.x, _buildBounds.xMin, _buildBounds.xMax), Mathf.Clamp(p.y, _buildBounds.yMin, _buildBounds.yMax), p.z);
    }

    /// <summary>건설 시점 줌(휠). 1보다 크면 멀리. 범위는 <see cref="_buildZoomRange"/>.</summary>
    public void ZoomBuildView(float factor)
    {
        if (_buildView) _buildZoom = Mathf.Clamp(_buildZoom * factor, _buildZoomRange.x, _buildZoomRange.y);
    }

    /// <summary>지금 화면 반높이(월드). 옮기는 속도를 줌에 맞출 때.</summary>
    public float ViewHalfHeight => _camera != null ? _camera.orthographicSize : 5f;
    private float _baseSize;
    private bool _isAiming;

    public void Intialize()
    {
        if (_rig == null)
            _rig = transform;

        _camera = CameraManager.HasInstance ? CameraManager.Instance.MainCamera : Camera.main;

        if (_camera != null)
        {
            // 두 번 불려도 곱이 쌓이지 않게 원래 크기를 기억한다.
            if (_sourceSize < 0f) _sourceSize = _camera.orthographicSize;
            _baseSize = _sourceSize * _viewSizeScale;
            _camera.orthographicSize = _baseSize;
        }

        // 흔들림은 localPosition을, 따라가기는 position을 쓴다.
        // 같은 오브젝트에 있으면 매 프레임 서로를 덮어써서 흔들림이 아예 안 보인다.
        if (_rig.GetComponent<CameraShakeEffector>() != null)
        {
            Debug.LogWarning(
                "[Camera] 따라가기와 흔들림이 같은 오브젝트에 있습니다. " +
                "따라가기는 리그(부모)에, 흔들림은 카메라(자식)에 두세요.", this);
        }
    }

    // 플레이어의 컴포넌트 초기화가 Awake에서 끝나므로 Start에서 붙는다. HUD와 같은 방식이다.
    private void Start()
    {
        if (_aim == null)
            Bind(PlayerPilot.LocalMecha);

        // 갈아타면 다시 붙는다.
        PlayerPilot.OnLocalMechaChangedEvent += Bind;
    }

    public void Bind(Player player)
    {
        Unbind();

        if (player == null) return;

        // 기체(또는 그 자식)나 잠깐 보던 곳(조립기)을 따라가던 중이면 새 기체로 옮긴다. 기체가 아닌 것을 일부러 지정했으면 그대로 둔다.
        if (_target == null || _focusing || _target.GetComponentInParent<Player>() != null)
            _target = player.transform;

        _focusing = false;

        _aim = player.GetCompo<PlayerAimController>();
        _move = player.GetCompo<PlayerMoveController>();
        _player = player;
        _player.OnTeleportedEvent += SnapToTarget;

        if (_aim != null)
        {
            _aim.OnAimingChangedEvent += HandleAimingChanged;
            HandleAimingChanged(_aim.IsAiming);
        }

        // 붙는 순간 목표 지점으로 순간이동시킨다. 안 그러면 원점에서 날아온다.
        SnapToTarget();
    }

    /// <summary>기체 대신 이곳을 본다(조립기 화면). 다음에 기체에 타면(<see cref="Bind"/>) 기체로 돌아간다. 순간이동하지 않고 미끄러져 간다.</summary>
    public void Focus(Transform target)
    {
        if (target == null) return;

        _target = target;
        _focusing = true;
    }

    public void Unbind()
    {
        if (_player != null) _player.OnTeleportedEvent -= SnapToTarget;
        _move = null;
        _player = null;

        if (_aim == null) return;

        _aim.OnAimingChangedEvent -= HandleAimingChanged;
        _aim = null;
    }

    private void OnDestroy()
    {
        PlayerPilot.OnLocalMechaChangedEvent -= Bind;
        Unbind();
    }

    private void HandleAimingChanged(bool aiming) => _isAiming = aiming;

    // 이동이 FixedUpdate에서 끝난 뒤에 따라가야 캐릭터가 떨리지 않는다.
    private void LateUpdate()
    {
        // 지휘 시점(주둔지, 기체 없음)은 따라갈 것이 없어도 돈다.
        if (_target == null && !_buildView) return;

        if (_buildView)
        {
            // 회전 없이 — 격자가 화면 축에 맞는다.
            float angle = Mathf.SmoothDampAngle(_rig.eulerAngles.z, 0f, ref _angleVelocity, _buildBlendTime);
            _rig.rotation = Quaternion.Euler(0f, 0f, angle);

            Vector3 goal = new(_buildPosition.x, _buildPosition.y, _rig.position.z);
            _rig.position = Vector3.SmoothDamp(_rig.position, goal, ref _velocity, _buildBlendTime * 0.5f);

            UpdateZoom(Time.deltaTime);
            return;
        }

        // 돌린 뒤에 자리를 잡는다 — 치우침 상한이 화면 축 기준이라.
        UpdateRotation(snap: false);

        bool lookFollow = IsLookFollow;

        // 예전 방식에서 넘어왔다(조립기를 보다가 등) — 지금 카메라 자리에서 이어 간다. 안 그러면 묵은 자리에서 날아온다.
        if (lookFollow && !_wasLookFollow)
        {
            float halfHeight = _camera != null ? _camera.orthographicSize : 5f;
            _followPosition = _rig.position - _rig.up * (halfHeight * _lookAheadRatio);
        }

        _wasLookFollow = lookFollow;

        if (lookFollow)
        {
            _followPosition = Vector3.SmoothDamp(_followPosition, _target.position, ref _velocity, _smoothTime);
            _rig.position = LookFollowPosition(_followPosition);
        }
        else
        {
            Vector3 desired = GetDesiredPosition();
            _rig.position = Vector3.SmoothDamp(_rig.position, desired, ref _velocity, _smoothTime);
        }

        Vector3 unclamped = _rig.position;
        Vector3 clamped = ClampToMap(unclamped);
        // 벽에 묶인 축의 속도는 버린다 — 남겨 두면 경계에서 돌아 나올 때 쌓인 속도로 튄다(따라가기 모드는 _followPosition을 묶지 않아 해당 없음).
        if (!lookFollow)
        {
            if (!Mathf.Approximately(clamped.x, unclamped.x)) _velocity.x = 0f;
            if (!Mathf.Approximately(clamped.y, unclamped.y)) _velocity.y = 0f;
        }

        _rig.position = clamped;

        UpdateZoom(Time.deltaTime);
    }

    [Header("맵 경계")]
    [Tooltip("필드 맵(MapGrid) 밖이 화면에 들어오지 않게 리그를 자른다. 기체는 화면 이 비율 안에 늘 남는다(반너비·반높이).")]
    [SerializeField, Range(0.5f, 1f)] private float _mapClampKeepVisible = 0.85f;

    // 필드 맵 밖을 덜 보이게 — 돌아 있는 화면의 월드 AABB 반폭으로 중심을 맵 안쪽에 묶는다.
    // 돌린 화면은 AABB가 커서 모서리에서 기체가 화면 밖으로 밀릴 수 있다 → 기체가 화면 안 비율을 넘으면 그만큼 되돌린다.
    private Vector3 ClampToMap(Vector3 center)
    {
        MapGrid grid = MapGrid.Current;
        if (grid == null || _focusing || _target == null) return center;

        Vector2 half = GetHalfExtents();
        float rad = _rig.eulerAngles.z * Mathf.Deg2Rad;
        float c = Mathf.Abs(Mathf.Cos(rad)), s = Mathf.Abs(Mathf.Sin(rad));
        Vector2 aabb = new(c * half.x + s * half.y, s * half.x + c * half.y);

        Vector2 min = grid.Origin, max = grid.Origin + new Vector2(grid.Width, grid.Height);
        Vector2 p = center;
        p.x = max.x - min.x <= aabb.x * 2f ? (min.x + max.x) * 0.5f : Mathf.Clamp(p.x, min.x + aabb.x, max.x - aabb.x);
        p.y = max.y - min.y <= aabb.y * 2f ? (min.y + max.y) * 0.5f : Mathf.Clamp(p.y, min.y + aabb.y, max.y - aabb.y);

        // 기체가 화면 안에 남게 — 화면 축에서 넘친 만큼 기체 쪽으로.
        Quaternion toScreen = Quaternion.Inverse(_rig.rotation);
        Vector2 local = toScreen * ((Vector2)_target.position - p);
        Vector2 keep = half * _mapClampKeepVisible;
        Vector2 push = new(Overflow(local.x, keep.x), Overflow(local.y, keep.y));
        if (push != Vector2.zero) p += (Vector2)(_rig.rotation * push);

        return new Vector3(p.x, p.y, center.z);
    }

    private static float Overflow(float v, float limit)
        => v > limit ? v - limit : v < -limit ? v + limit : 0f;

    private Vector3 GetDesiredPosition()
    {
        Vector2 player = _target.position;

        // 조준 컨트롤러가 없으면 그냥 플레이어를 따라간다. 무기 없이 돌아다니는 씬도 있다.
        Vector2 focus = _aim != null ? _aim.AimPosition : player;

        // 치우침도 축별로 자른다. 거리 하나로 자르면 세로가 짧은 화면에서
        // 플레이어가 위아래 화면 밖으로 밀려난다.
        // 화면 축으로 옮겨 자르고 되돌린다 — 화면이 돌아 있으면 월드 축과 다르다.
        Quaternion toScreen = Quaternion.Inverse(_rig.rotation);
        Vector2 offset = toScreen * ((focus - player) * _aimWeight);
        Vector2 max = Vector2.Scale(GetHalfExtents(), ClampRatio(_maxAimOffsetRatio));

        offset.x = Mathf.Clamp(offset.x, -max.x, max.x);
        offset.y = Mathf.Clamp(offset.y, -max.y, max.y);

        Vector2 target = player + (Vector2)(_rig.rotation * offset);

        // z는 카메라가 원래 있던 깊이를 유지한다. 2D에서 z를 건드리면 컬링이 어긋난다.
        return new Vector3(target.x, target.y, _rig.position.z);
    }

    // 마우스 시점으로 기체를 따라가는 중인가. 조립기 등을 보는 동안(Focus)은 예전 방식.
    private bool IsLookFollow => _aim != null && _aim.MouseLook && !_focusing;

    // 기체 자리 + 화면 위(정면)로 앞보기. 조준점과 무관하다 — 조준 거리(코어)가 길어도 카메라가 기체를 놓치지 않는다.
    private Vector3 LookFollowPosition(Vector3 follow)
    {
        float halfHeight = _camera != null ? _camera.orthographicSize : 5f;
        Vector3 ahead = _rig.up * (halfHeight * _lookAheadRatio);
        return new Vector3(follow.x + ahead.x, follow.y + ahead.y, _rig.position.z);
    }

    private void UpdateRotation(bool snap)
    {
        if (!_rotateWithView || _focusing || _aim == null || !_aim.MouseLook) return;

        // 차체 방향(도)이 화면 위(+Y, 90도)로 오게. 조준이 아니라 차체 — 조준은 화면 안에서 비틀려 보인다.
        float desired = _aim.HullYaw - 90f;
        float current = _rig.eulerAngles.z;

        // 건설 시점에서 막 돌아왔다 — 그 동안은 부드럽게 돌아간다.
        float smooth = Time.unscaledTime < _blendUntil ? Mathf.Max(_rotationSmoothTime, _buildBlendTime * 0.5f) : _rotationSmoothTime;

        float angle = snap || smooth <= 0f
            ? desired
            : Mathf.SmoothDampAngle(current, desired, ref _angleVelocity, smooth);

        _rig.rotation = Quaternion.Euler(0f, 0f, angle);
    }

    /// <summary>지금 카메라가 보여주는 반너비·반높이. 줌이 바뀌면 같이 바뀐다.</summary>
    private Vector2 GetHalfExtents()
    {
        float halfHeight = _camera != null ? _camera.orthographicSize : 5f;
        float aspect = _camera != null ? _camera.aspect : 16f / 9f;

        return new Vector2(halfHeight * aspect, halfHeight);
    }

    // Vector2에는 Range를 걸 수 없다. 음수나 1을 넘는 값이 들어오면 화면 밖으로 나가므로 여기서 막는다.
    private static Vector2 ClampRatio(Vector2 ratio)
        => new(Mathf.Clamp01(ratio.x), Mathf.Clamp01(ratio.y));

    private void UpdateZoom(float deltaTime)
    {
        if (_camera == null || !_camera.orthographic) return;

        float target = _isAiming ? _baseSize * _aimZoomScale : _baseSize;
        if (_buildView) target = _baseSize * _buildViewScale * _buildZoom;

        // 고도는 이동이 가진 값을 읽기만 한다. 이동이 카메라를 부르지 않는다.
        if (_move != null)
            target *= Mathf.Lerp(1f, _glideViewScale, _move.Altitude01);

        // 사망은 상태를 읽기만 한다. 죽음이 카메라를 부르지 않는다.
        // 줌아웃은 부서진 뒤부터 — 추락하는 동안은 따라간다.
        bool dead = _player != null && _player.AgentHealth != null && _player.AgentHealth.IsWrecked;
        if (dead)
            target = _baseSize * _deathZoomScale;

        _camera.orthographicSize = Mathf.Lerp(
            _camera.orthographicSize, target, 1f - Mathf.Exp(-(dead ? _deathZoomSpeed : _zoomSpeed) * deltaTime));
    }

    /// <summary>지금 목표 지점으로 바로 옮긴다. 붙을 때와 리스폰(순간이동) 때.</summary>
    public void SnapToTarget()
    {
        if (_target == null) return;

        _velocity = Vector3.zero;
        _angleVelocity = 0f;
        UpdateRotation(snap: true);

        _followPosition = _target.position;
        _wasLookFollow = IsLookFollow;
        _rig.position = ClampToMap(IsLookFollow ? LookFollowPosition(_followPosition) : GetDesiredPosition());
    }
}
