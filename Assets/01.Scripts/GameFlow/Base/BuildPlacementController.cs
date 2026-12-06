using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// <b>건설 모드</b> — 건설 계획을 쓰는 곳(2026-12-01). 주둔지 씬에 하나. B로 켜고 끈다.
///
/// | 하는 일 | 입력 |
/// |---|---|
/// | 지을 건물을 고른다 | 건설 창(<see cref="PanelBuild"/>)의 줄 |
/// | 고른 건물을 마우스 칸에 미리 본다 — 놓을 수 있으면 초록, 아니면 빨강 | 마우스 |
/// | 계획한다 — 드론이 지으러 온다 | 좌클릭(같은 건물을 계속 놓을 수 있다) |
/// | 고른 것을 내려놓는다 / 아무것도 안 골랐으면 건설 모드를 끈다 | 우클릭 |
/// | 선 건물을 고른다 — 업그레이드·헐기·계획 취소(<see cref="PopupBuildingInfo"/>) | 아무것도 안 고르고 좌클릭 |
///
/// 켜져 있는 동안 게임플레이 입력(조준·발사)은 막는다(<see cref="UIInputBlocker"/>). 걷기는 된다.
/// 계획 자체는 <see cref="BaseBuilder"/>가 확인·지불한다 — 여기는 입력과 미리보기만.
/// </summary>
public class BuildPlacementController : MonoBehaviour
{
    public static BuildPlacementController Current { get; private set; }

    public event Action<bool> OnModeChangedEvent;
    public event Action<BuildingDataSO> OnSelectionChangedEvent;

    /// <summary>건물을 골랐다(선 것 클릭). null = 고른 것 해제.</summary>
    public event Action<BuildingRecord> OnRecordSelectedEvent;

    /// <summary>알릴 말 — 계획 실패 까닭 등.</summary>
    public event Action<string> OnMessageEvent;

    [SerializeField] private BaseBuilder _builder;

    [Tooltip("미리보기 그림. 비우면 흰 사각형을 만들어 쓴다.")]
    [SerializeField] private Sprite _ghostSprite;

    [SerializeField] private Color _validColor = new(0.3f, 1f, 0.45f, 0.45f);
    [SerializeField] private Color _invalidColor = new(1f, 0.3f, 0.3f, 0.45f);
    [SerializeField] private Color _selectColor = new(1f, 0.9f, 0.3f, 0.35f);

    [SerializeField] private string _sortingLayer = "Effect_Front";

    [Tooltip("건설 시점에서 WASD로 옮기는 속도 — 화면 반높이의 몇 배/초.")]
    [SerializeField, Min(0.1f)] private float _panSpeed = 1.6f;

    private CameraFollowEffector _cameraFollow;

    private SpriteRenderer _ghost;
    private SpriteRenderer _selection;
    private PlayerInput _input;
    private Camera _camera;

    public bool IsActive { get; private set; }
    public BuildingDataSO Selected { get; private set; }
    public BuildingRecord SelectedRecord { get; private set; }

    private void Awake()
    {
        Current = this;
        if (_builder == null) _builder = FindAnyObjectByType<BaseBuilder>();

        _ghost = CreateMarker("BuildGhost");
        _selection = CreateMarker("BuildSelection");
    }

    private void OnEnable()
    {
        PlayerPilot.OnLocalMechaChangedEvent += HandleMechaChanged;
        BaseState.OnBuildingRemovedEvent += HandleRemoved;
        Bind(PlayerPilot.Local != null ? PlayerPilot.Local.Input : null);
    }

    private void OnDisable()
    {
        PlayerPilot.OnLocalMechaChangedEvent -= HandleMechaChanged;
        BaseState.OnBuildingRemovedEvent -= HandleRemoved;
        Bind(null);
        SetActive(false);
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    #region 입력

    // 입력은 조종권의 것 — 씬보다 먼저 생겨 있을 수도, 나중일 수도 있다. 기체가 바뀔 때마다 다시 붙는다.
    private void HandleMechaChanged(Player mecha)
    {
        Bind(PlayerPilot.Local != null ? PlayerPilot.Local.Input : null);
        if (mecha == null) SetActive(false);
    }

    private void Bind(PlayerInput input)
    {
        if (_input == input) return;

        if (_input != null)
        {
            _input.OnBuildToggleEvent -= Toggle;
            _input.OnPrimaryEvent -= HandlePrimary;
            _input.OnSecondaryEvent -= HandleSecondary;
        }

        _input = input;

        if (_input != null)
        {
            _input.OnBuildToggleEvent += Toggle;
            _input.OnPrimaryEvent += HandlePrimary;
            _input.OnSecondaryEvent += HandleSecondary;
        }
    }

    public void Toggle() => SetActive(!IsActive);

    public void SetActive(bool active)
    {
        // 기체가 없거나(조립 중) 다른 창이 화면을 잡고 있으면 켜지 않는다.
        if (active && (PlayerPilot.LocalMecha == null || _builder == null || PanelGamePause.IsOpen)) return;
        if (IsActive == active) return;

        IsActive = active;

        if (_cameraFollow == null) _cameraFollow = FindAnyObjectByType<CameraFollowEffector>();

        // 건설 시점 — 기체를 놓고 회전 없는 격자 시점으로, WASD는 카메라를 옮긴다(기체는 선다).
        if (active)
        {
            UIInputBlocker.Push();
            UIInputBlocker.PushMove();
            if (_cameraFollow != null) _cameraFollow.EnterBuildView();
        }
        else
        {
            UIInputBlocker.Pop();
            UIInputBlocker.PopMove();
            if (_cameraFollow != null) _cameraFollow.ExitBuildView();
            Select(null);
            SelectRecord(null);
        }

        RefreshMarkers();
        OnModeChangedEvent?.Invoke(active);
    }

    private void HandlePrimary(bool pressed)
    {
        if (!pressed || !IsActive || IsPointerOverUI()) return;

        Vector2 mouse = MouseWorld();

        if (Selected != null)
        {
            Vector2Int cell = _builder.Grid.FootprintAt(mouse, Selected.Size);
            Inventory payer = PlayerPilot.Local != null ? PlayerPilot.Local.Profile.Storage : null;

            if (_builder.PlanBuild(Selected, cell, payer, out string reason) == null)
                OnMessageEvent?.Invoke(reason);

            return;
        }

        SelectRecord(_builder.RecordAt(_builder.Grid.WorldToCell(mouse)));
    }

    private void HandleSecondary(bool pressed)
    {
        if (!pressed || !IsActive || IsPointerOverUI()) return;

        if (Selected != null) Select(null);
        else if (SelectedRecord != null) SelectRecord(null);
        else SetActive(false);
    }

    #endregion

    public void Select(BuildingDataSO data)
    {
        if (Selected == data) return;

        Selected = data;
        if (data != null) SelectRecord(null);

        RefreshMarkers();
        OnSelectionChangedEvent?.Invoke(data);
    }

    public void SelectRecord(BuildingRecord record)
    {
        if (SelectedRecord == record) return;

        SelectedRecord = record;
        RefreshMarkers();
        OnRecordSelectedEvent?.Invoke(record);
    }

    private void HandleRemoved(BuildingRecord record)
    {
        if (SelectedRecord == record) SelectRecord(null);
    }

    #region 미리보기

    // 카메라 옮기기 — 카메라(LateUpdate)보다 먼저. 멈춤과 무관하게(건설은 시간을 멈추지 않지만 메뉴 위에서도 어색하지 않게).
    private void Update()
    {
        if (!IsActive || _input == null || _cameraFollow == null) return;

        Vector2 move = _input.MoveInput;
        if (move.sqrMagnitude > 1f) move.Normalize();

        _cameraFollow.PanBuildView(move * (_panSpeed * _cameraFollow.ViewHalfHeight * Time.unscaledDeltaTime));
    }

    private void LateUpdate()
    {
        if (!IsActive || Selected == null || _builder == null || _builder.Grid == null) return;

        BuildGrid grid = _builder.Grid;
        Vector2Int cell = grid.FootprintAt(MouseWorld(), Selected.Size);

        PlaceMarker(_ghost, grid, cell, Selected.Size);
        _ghost.color = _builder.CanPlace(Selected, cell, out _) ? _validColor : _invalidColor;
    }

    private void RefreshMarkers()
    {
        _ghost.enabled = IsActive && Selected != null;

        BuildingDataSO data = SelectedRecord != null && _builder != null ? _builder.FindData(SelectedRecord.dataId) : null;
        _selection.enabled = IsActive && data != null;
        if (_selection.enabled)
        {
            PlaceMarker(_selection, _builder.Grid, SelectedRecord.cell, data.Size);
            _selection.color = _selectColor;
        }
    }

    private static void PlaceMarker(SpriteRenderer marker, BuildGrid grid, Vector2Int cell, int size)
    {
        marker.transform.position = grid.FootprintCenter(cell, size);

        // 그림 크기와 무관하게 칸 크기에 맞춘다.
        Vector2 spriteSize = marker.sprite != null ? (Vector2)marker.sprite.bounds.size : Vector2.one;
        float world = grid.CellSize * size;
        marker.transform.localScale = new Vector3(world / Mathf.Max(0.01f, spriteSize.x), world / Mathf.Max(0.01f, spriteSize.y), 1f);
    }

    private SpriteRenderer CreateMarker(string markerName)
    {
        GameObject go = new(markerName);
        go.transform.SetParent(transform, false);

        SpriteRenderer r = go.AddComponent<SpriteRenderer>();
        r.sprite = _ghostSprite != null ? _ghostSprite : WhiteSprite();
        r.sortingLayerName = _sortingLayer;
        r.sortingOrder = 50;
        r.enabled = false;
        return r;
    }

    private static Sprite s_white;

    private static Sprite WhiteSprite()
    {
        if (s_white != null) return s_white;

        Texture2D tex = new(1, 1) { filterMode = FilterMode.Point };
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        s_white = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        return s_white;
    }

    #endregion

    private Vector2 MouseWorld()
    {
        if (_camera == null) _camera = Camera.main;
        if (_camera == null || _input == null) return Vector2.zero;

        return _camera.ScreenToWorldPoint(_input.PointerPosition);
    }

    private static bool IsPointerOverUI() => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
}
