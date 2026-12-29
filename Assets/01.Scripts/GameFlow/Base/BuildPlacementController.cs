using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// <b>지휘 모드</b>(건설 모드를 넓힌 것) — 주둔지의 기본 시점. 주둔지 씬에 하나.
/// 기체에 타 있지 않으면 늘 켜져 있고, 타면(시험 운전) 꺼진다. 타고 있을 때 B = 내려서 지휘로.
///
/// | 하는 일 | 입력 |
/// |---|---|
/// | 지을 건물을 고른다 | 건설 창(<see cref="PanelBuild"/>)의 줄 |
/// | 고른 건물을 마우스 칸에 미리 본다 — 놓을 수 있으면 초록, 아니면 빨강 | 마우스 |
/// | 계획한다 — 드론이 지으러 온다 | 좌클릭(같은 건물을 계속 놓을 수 있다) |
/// | 고른 것을 내려놓는다 / 아무것도 안 골랐으면 건설 모드를 끈다 | 우클릭 |
/// | 선 건물을 고른다 — 업그레이드·헐기·계획 취소·열기·출고함 받기(<see cref="PopupBuildingInfo"/>) | 아무것도 안 고르고 좌클릭 |
/// | 세워 둔 기체를 고른다 — 출격·탑승·수리(<see cref="PopupMechaInfo"/>). 건물보다 먼저 | 아무것도 안 고르고 좌클릭 |
/// | 돌린다 — 고른 건물(놓기 전)이나 고른 선 건물(벨트) | R (건설 모드에서만 — 필드 수리 키와 같다) |
/// | 영역 헐기 — 끄는 동안 사각형 안의 헐 수 있는 건물이 붉게, 떼면 헐기 계획(덜 지은 계획은 취소·환불). 끄는 중 ESC = 취소 | 우클릭 끌기 |
/// | 줌 | 휠 |
/// | 벨트를 끌어서 깐다 — 끈 방향으로 돌려 놓고, 꺾으면 앞 칸도 따라 돈다 | 좌클릭 끌기 |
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

    // 못 한 까닭 — 화면 가운데 위 토스트로.
    private void Notify(string message)
    {
        if (string.IsNullOrEmpty(message)) return;

        Toast.Warn(message);
        OnMessageEvent?.Invoke(message);
    }

    [SerializeField] private BaseBuilder _builder;

    [Tooltip("미리보기 그림. 비우면 흰 사각형을 만들어 쓴다.")]
    [SerializeField] private Sprite _ghostSprite;

    [Tooltip("놓기 미리보기(건물 그림, 반투명)의 색 — 그림 색에 곱한다. 놓을 수 있을 때 / 없을 때(U-2).")]
    [SerializeField] private Color _ghostTint = new(1f, 1f, 1f, 0.55f);
    [SerializeField] private Color _ghostBlockedTint = new(1f, 0.25f, 0.2f, 0.65f);
    [SerializeField] private Color _selectColor = new(1f, 0.9f, 0.3f, 0.35f);
    [SerializeField] private Color _removeAreaColor = new(1f, 0.25f, 0.2f, 0.18f);
    [SerializeField] private Color _removeTargetColor = new(1f, 0.2f, 0.15f, 0.5f);

    [Tooltip("휠 한 칸에 곱하는 줌 배율.")]
    [SerializeField, Min(1.01f)] private float _zoomStep = 1.15f;

    [SerializeField] private string _sortingLayer = "Effect_Front";

    [Tooltip("건설 시점에서 WASD로 옮기는 속도 — 화면 반높이의 몇 배/초.")]
    [SerializeField, Min(0.1f)] private float _panSpeed = 1.6f;

    [Tooltip("지휘 시점에서 커서가 화면 가장자리 몇 픽셀 안이면 그쪽으로 옮긴다(WASD와 같은 속도). 0이면 끈다(2026-12-16).")]
    [SerializeField, Min(0f)] private float _edgeScrollPixels = 12f;

    [Tooltip("지휘 시점 중심이 기지 격자 밖으로 나갈 수 있는 여유(칸).")]
    [SerializeField, Min(0f)] private float _panMarginCells = 6f;

    private CameraFollowEffector _cameraFollow;

    private SpriteRenderer _ghost;
    private Color _ghostColor = Color.white; // 그림 자체 색(임시 그림의 색)
    private SpriteRenderer _ghostArrow;
    private SpriteRenderer _selection;

    // 돌릴 수 있는 건물의 놓을 방향, 끌어서 깔기.
    private int _dir;
    private bool _dragging;
    private Vector2Int _dragCell;
    private bool _dragPlaced; // 끄는 중 바로 앞 칸에 깔았다(꺾을 때 그 칸을 돌린다)

    // 우클릭 끌어 헐기 — 누른 칸, 끄는 중인가, 칸을 벗어났나(아니면 그냥 우클릭).
    private bool _removing;
    private bool _removeMoved;
    private Vector2Int _removeStart;
    private Vector2Int _removeEnd;
    private SpriteRenderer _removeArea;
    private readonly List<SpriteRenderer> _removeMarks = new();
    private readonly List<BuildingRecord> _removeTargets = new();
    private Func<bool> _escapeHandler;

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
        _ghostArrow = CreateMarker("BuildGhostArrow");
        _ghostArrow.sortingOrder = 51;
        _selection = CreateMarker("BuildSelection");
        _removeArea = CreateMarker("BuildRemoveArea");
        _removeArea.sortingOrder = 48;
        _escapeHandler = HandleEscape;
    }

    private void OnEnable()
    {
        PlayerPilot.OnLocalMechaChangedEvent += HandleMechaChanged;
        BaseState.OnBuildingRemovedEvent += HandleRemoved;
        EscapeInterceptor.Register(_escapeHandler);
        Bind(PlayerPilot.Local != null ? PlayerPilot.Local.Input : null);
    }

    private void OnDisable()
    {
        _pointerOverUI = false;
        PlayerPilot.OnLocalMechaChangedEvent -= HandleMechaChanged;
        BaseState.OnBuildingRemovedEvent -= HandleRemoved;
        EscapeInterceptor.Unregister(_escapeHandler);
        Bind(null);
        SetActive(false);
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    #region 입력

    // 입력은 조종권의 것 — 씬보다 먼저 생겨 있을 수도, 나중일 수도 있다. 기체가 바뀔 때마다 다시 붙는다.
    // 지휘 모드 — 기체에 타 있지 않으면 켜지고, 타면(시험 운전) 꺼진다.
    // 확보 지역(필드)은 기체를 타고 있는 채로 B로 켜고 끈다 — 기체가 없어지면(파괴) 끈다.
    private void HandleMechaChanged(Player mecha)
    {
        Bind(PlayerPilot.Local != null ? PlayerPilot.Local.Input : null);
        if (SceneFlow.IsInGarrison) SetActive(mecha == null);
        else if (mecha == null) SetActive(false);
    }

    // 조종권이 씬의 기체에 타는(또는 안 타는) 것은 씬이 열린 직후다 — Start에서 지금 상태를 본다.
    // 창 로더(GarrisonUILoader, 실행 순서 -50)가 먼저 듣고 있어야 건설 창이 함께 뜬다.
    private void Start() => HandleMechaChanged(PlayerPilot.LocalMecha);

    private void Bind(PlayerInput input)
    {
        if (_input == input) return;

        if (_input != null)
        {
            _input.OnBuildToggleEvent -= Toggle;
            _input.OnPrimaryEvent -= HandlePrimary;
            _input.OnSecondaryEvent -= HandleSecondary;
            _input.OnRepairEvent -= HandleRotate;
            _input.OnSlotCycleEvent -= HandleScroll;
            _input.OnCenterViewEvent -= HandleCenterView;
        }

        _input = input;

        if (_input != null)
        {
            _input.OnBuildToggleEvent += Toggle;
            _input.OnPrimaryEvent += HandlePrimary;
            _input.OnSecondaryEvent += HandleSecondary;
            _input.OnRepairEvent += HandleRotate;
            _input.OnSlotCycleEvent += HandleScroll;
            _input.OnCenterViewEvent += HandleCenterView;
        }
    }

    /// <summary>Home·Space — 지휘 시점을 센터타워로. 기체에 타 있으면(Space = 활공) 무시.</summary>
    private void HandleCenterView()
    {
        if (!IsActive || PlayerPilot.LocalMecha != null || _cameraFollow == null || IsTyping()) return;

        BuildingRecord tower = BaseState.Current != null ? BaseState.Current.FindTower() : null;
        BaseBuilder builder = BaseBuilder.Current;
        if (tower == null || builder == null) return;

        Vector2 at = builder.FindSpawned(tower.id) is Building b && b != null
            ? (Vector2)b.transform.position
            : (Vector2)builder.HalfCellToWorld(tower.CenterHalf.x, tower.CenterHalf.y);
        _cameraFollow.CenterBuildView(at);
    }

    // 입력 칸에 쓰는 중이면 Space를 카메라가 가로채지 않는다.
    private static bool IsTyping()
    {
        UnityEngine.EventSystems.EventSystem es = UnityEngine.EventSystems.EventSystem.current;
        GameObject selected = es != null ? es.currentSelectedGameObject : null;
        return selected != null && selected.GetComponent<TMPro.TMP_InputField>() != null;
    }

    /// <summary>
    /// B — 주둔지: 지휘 모드에서는 할 일이 없다(늘 켜져 있다). 기체에 타 있으면(시험 운전) 내려서 지휘로 돌아간다.
    /// 확보 지역(필드): 건설 시점을 켜고 끈다(기체는 그 자리에 선다).
    /// </summary>
    public void Toggle()
    {
        if (!SceneFlow.IsInGarrison)
        {
            if (PlayerPilot.LocalMecha != null) SetActive(!IsActive);
            return;
        }

        if (PlayerPilot.LocalMecha != null && PlayerPilot.Local != null) PlayerPilot.Local.Disembark();
    }

    /// <summary>P — 켜진 터의 공사(드론 일) 전부를 멈추거나 잇는다. 게스트는 호스트에 명령으로.</summary>
    public void ToggleWorkPause()
    {
        bool pause = !BaseState.Current.IsWorkPaused;
        BaseCommand cmd = new() { type = BaseCommandType.WorkPause, arg = pause ? 1 : 0 };
        // 게스트는 보내기만으론 모른다 — 호스트 답(성공)에 알린다. 거절 까닭은 HandleReply가 띄운다.
        if (!BaseCommands.Run(cmd, ok =>
            {
                if (!ok) return;
                Toast.Show(pause
                    ? Localization.Get("ui.build.workPaused", "공사를 멈췄습니다 — 드론이 기다립니다")
                    : Localization.Get("ui.build.workResumed", "공사를 잇습니다"));
            }, out string reason))
            Notify(reason);
    }

    public void SetActive(bool active)
    {
        if (active && _builder == null) return;
        if (IsActive == active) return;

        IsActive = active;

        if (_cameraFollow == null) _cameraFollow = FindAnyObjectByType<CameraFollowEffector>();

        // 건설 시점 — 기체를 놓고 회전 없는 격자 시점으로, WASD는 카메라를 옮긴다(기체는 선다).
        if (active)
        {
            UIInputBlocker.Push();
            UIInputBlocker.PushMove();
            if (_cameraFollow != null)
            {
                _cameraFollow.EnterBuildView();
                BuildGrid grid = _builder.Grid;
                if (grid != null)
                {
                    // 쓰는 땅 상자(맵이면 걸을 수 있는 땅) + 여유 — 큰 맵의 바깥 벽만 있는 곳까지 흘러가지 않게.
                    float margin = _panMarginCells * grid.CellSize;
                    RectInt area = grid.Area;
                    _cameraFollow.SetBuildBounds(new Rect(grid.Origin.x + area.x * grid.CellSize - margin, grid.Origin.y + area.y * grid.CellSize - margin,
                        area.width * grid.CellSize + margin * 2f, area.height * grid.CellSize + margin * 2f));
                }
            }
        }
        else
        {
            UIInputBlocker.Pop();
            UIInputBlocker.PopMove();
            if (_cameraFollow != null) _cameraFollow.ExitBuildView();
            CancelRemoveDrag();
            Select(null);
            SelectRecord(null);
            SelectMecha(null);
        }

        RefreshMarkers();
        OnModeChangedEvent?.Invoke(active);
    }

    private void HandlePrimary(bool pressed)
    {
        if (!pressed)
        {
            _dragging = false;
            _dragPlaced = false;
            return;
        }

        if (!IsActive || IsPointerOverUI()) return;

        Vector2 mouse = MouseWorld();

        if (Selected != null)
        {
            Vector2Int cell = _builder.Grid.FootprintAt(mouse, Selected.Size);
            bool placed = BaseCommands.Run(BaseCommands.Build(Selected, cell, _dir), out string reason);
            if (!placed) Notify(reason);

            // 1×1 벨트·방벽은 끌어서 이어 깐다.
            if (Selected.DragPlace)
            {
                _dragging = true;
                _dragCell = cell;
                _dragPlaced = placed;
            }

            return;
        }

        // 기체가 먼저 — 건물 위에 서 있어도 기체를 고른다.
        Player mecha = MechaAt(mouse);
        if (mecha != null)
        {
            SelectRecord(null);
            SelectMecha(mecha);
            return;
        }

        SelectMecha(null);
        SelectRecord(_builder.RecordAt(_builder.Grid.WorldToCell(mouse)));
    }

    #region 기체 고르기 (지휘 모드)

    /// <summary>세워 둔 기체를 골랐다(클릭). null = 해제. 기체 창(<see cref="PopupMechaInfo"/>)이 듣는다.</summary>
    public event Action<Player> OnMechaSelectedEvent;

    [Tooltip("기체를 고르는 클릭 반경(월드).")]
    [SerializeField, Min(0.2f)] private float _mechaPickRadius = 1.3f;
    public Player SelectedMecha { get; private set; }

    public void SelectMecha(Player mecha)
    {
        if (SelectedMecha == mecha) return;

        SelectedMecha = mecha;
        OnMechaSelectedEvent?.Invoke(mecha);
    }

    // 마우스 아래 가장 가까운 기체(산 것). 기체 수가 적어 다 훑는다.
    private Player MechaAt(Vector2 world)
    {
        Player best = null;
        float bestSqr = _mechaPickRadius * _mechaPickRadius;

        foreach (Player mecha in FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsDead || mecha.IsRemoteView) continue;

            float sqr = ((Vector2)mecha.transform.position - world).sqrMagnitude;
            if (sqr > bestSqr) continue;

            bestSqr = sqr;
            best = mecha;
        }

        return best;
    }

    #endregion

    #region 영역 헐기

    // 끄는 동안 — 사각형과 그 안의 대상을 다시 고른다.
    private void UpdateRemoveDrag()
    {
        if (!_removing) return;

        Vector2Int cell = _builder.Grid.WorldToCell(MouseWorld());
        if (cell != _removeStart) _removeMoved = true;
        if (cell == _removeEnd) return;

        _removeEnd = cell;
        CollectRemoveTargets();
        ShowRemoveMarks();
    }

    private void CollectRemoveTargets()
    {
        _removeTargets.Clear();

        Vector2Int min = Vector2Int.Min(_removeStart, _removeEnd);
        Vector2Int max = Vector2Int.Max(_removeStart, _removeEnd);

        List<BuildingRecord> records = BaseState.Current.Buildings;
        for (int i = 0; i < records.Count; i++)
        {
            BuildingRecord r = records[i];
            BuildingDataSO data = _builder.FindData(r.dataId);
            if (data == null || !data.Removable) continue;

            // 영역과 겹치면(조금이라도) 대상.
            Vector2Int rMax = r.cell + Vector2Int.one * (data.Size - 1);
            if (rMax.x < min.x || rMax.y < min.y || r.cell.x > max.x || r.cell.y > max.y) continue;

            // 헐기가 이미 걸렸거나 업그레이드 중인 것은 건드리지 않는다.
            if (r.job == BuildJobType.Demolish || r.job == BuildJobType.Upgrade) continue;

            _removeTargets.Add(r);
        }
    }

    private void ShowRemoveMarks()
    {
        BuildGrid grid = _builder.Grid;
        Vector2Int min = Vector2Int.Min(_removeStart, _removeEnd);
        Vector2Int max = Vector2Int.Max(_removeStart, _removeEnd);
        Vector2Int size = max - min + Vector2Int.one;

        _removeArea.enabled = true;
        _removeArea.color = _removeAreaColor;
        _removeArea.transform.position = grid.Origin + ((Vector2)min + (Vector2)size * 0.5f) * grid.CellSize;
        Vector2 spriteSize = _removeArea.sprite.bounds.size;
        _removeArea.transform.localScale = new Vector3(size.x * grid.CellSize / spriteSize.x, size.y * grid.CellSize / spriteSize.y, 1f);

        int used = 0;
        for (int i = 0; i < _removeTargets.Count; i++)
        {
            BuildingDataSO data = _builder.FindData(_removeTargets[i].dataId);
            if (data == null) continue;

            while (_removeMarks.Count <= used)
            {
                SpriteRenderer mark = CreateMarker("BuildRemoveMark");
                mark.sortingOrder = 49;
                _removeMarks.Add(mark);
            }

            SpriteRenderer m = _removeMarks[used++];
            PlaceMarker(m, grid, _removeTargets[i].cell, data.Size);
            m.color = _removeTargetColor;
            m.enabled = true;
        }

        for (int i = used; i < _removeMarks.Count; i++)
            _removeMarks[i].enabled = false;
    }

    private void HideRemoveMarks()
    {
        _removeArea.enabled = false;
        for (int i = 0; i < _removeMarks.Count; i++)
            _removeMarks[i].enabled = false;
    }

    // ESC — 끄는 중이면 거두고, 아니면 고른 건물을 내려놓는다. 둘 다 없으면 주둔지는 쓰지 않고(일시정지로) 확보 지역은 건설 시점을 끈다.
    private bool HandleEscape()
    {
        if (!IsActive) return false;
        if (CancelRemoveDrag()) return true;
        if (Selected != null) { Select(null); return true; }
        if (!SceneFlow.IsInGarrison) { SetActive(false); return true; }
        return false;
    }

    private bool CancelRemoveDrag()
    {
        if (!_removing) return false;

        _removing = false;
        _removeTargets.Clear();
        HideRemoveMarks();
        return true;
    }

    // 다 지은 것은 헐기 계획, 아직 안 지어진 계획(드론 기다림·짓는 중)은 취소하고 돌려받는다.
    private void ApplyRemove()
    {
        int planned = 0, cancelled = 0, failed = 0;
        string lastReason = null;

        for (int i = 0; i < _removeTargets.Count; i++)
        {
            BuildingRecord r = _removeTargets[i];
            if (BaseState.Current.Find(r.id) == null) continue;

            bool unbuilt = r.level == 0;
            if (BaseCommands.Run(BaseCommands.On(BaseCommandType.Remove, r), out string reason))
            {
                if (unbuilt) cancelled++;
                else planned++;
            }
            else if (unbuilt) continue; // 거두기 실패는 조용히(이미 끝났거나 고치기)
            else
            {
                failed++;
                lastReason = reason;
            }
        }

        _removeTargets.Clear();

        if (failed > 0)
            Notify(string.Format(Localization.Get("ui.build.removeFailed", "{0}개는 헐 수 없습니다 — {1}"), failed, lastReason));
        else if (planned + cancelled == 0)
            Notify(Localization.Get("ui.build.removeNone", "헐 수 있는 건물이 없습니다"));
    }

    #endregion

    private void HandleRotate()
    {
        if (!IsActive) return;

        if (Selected != null)
        {
            if (Selected.Rotatable) _dir = (_dir + 1) & 3;
            return;
        }

        if (SelectedRecord != null && !BaseCommands.Run(BaseCommands.Rotate(SelectedRecord, SelectedRecord.dir + 1), out string reason))
            Notify(reason);
    }

    // 끄는 동안 마우스가 지난 칸마다 한 칸씩 — 빠르게 움직여 칸을 건너뛰어도 가로 먼저, 세로 다음으로 메운다.
    private void UpdateDrag()
    {
        if (!_dragging || Selected == null || _input == null || !_input.IsPrimaryHeld)
        {
            _dragging = false;
            return;
        }

        Vector2Int target = _builder.Grid.FootprintAt(MouseWorld(), 1);

        for (int guard = 0; guard < 64 && _dragCell != target; guard++)
        {
            Vector2Int delta = target - _dragCell;
            Vector2Int step = delta.x != 0 ? new Vector2Int(System.Math.Sign(delta.x), 0) : new Vector2Int(0, System.Math.Sign(delta.y));
            int dir = BuildingRecord.StepDir(step);

            // 앞 칸이 새 칸을 가리키게(꺾임).
            if (_dragPlaced) BaseCommands.Run(BaseCommands.RotateAt(_dragCell, dir), out _);

            _dir = dir;
            _dragCell += step;
            _dragPlaced = BaseCommands.Run(BaseCommands.Build(Selected, _dragCell, dir), out string reason);

            if (!_dragPlaced && reason == Localization.Get("ui.base.cost", "재료가 모자랍니다"))
            {
                Notify(reason);
                _dragging = false;
                return;
            }
        }
    }

    private void HandleScroll(int step)
    {
        if (!IsActive || _cameraFollow == null || IsPointerOverUI()) return;

        // 위로 굴리면(-1) 당긴다.
        _cameraFollow.ZoomBuildView(step < 0 ? 1f / _zoomStep : _zoomStep);
    }

    private void HandleSecondary(bool pressed)
    {
        if (!IsActive) return;

        if (pressed)
        {
            if (IsPointerOverUI()) return;

            _removing = true;
            _removeMoved = false;
            _removeStart = _removeEnd = _builder.Grid.WorldToCell(MouseWorld());
            CollectRemoveTargets();
            ShowRemoveMarks();
            return;
        }

        // 뗌 — 끈 영역(한 번 누름이면 그 칸)의 건물을 헌다. 건설 모드는 끄지 않는다(B로만).
        // 헐 것이 없는 빈 칸 우클릭은 고른 것을 내려놓는다.
        if (!_removing) return;

        _removing = false;
        HideRemoveMarks();

        if (_removeTargets.Count > 0 || _removeMoved)
        {
            ApplyRemove();
            return;
        }

        // 건물은 있는데 대상이 아니다 — 헐 수 없는 건물(조립기·센터타워)이거나 이미 공사가 걸렸다.
        BuildingRecord under = _builder.RecordAt(_removeStart);
        if (under != null)
        {
            BuildingDataSO data = _builder.FindData(under.dataId);
            Notify(data != null && !data.Removable
                ? Localization.Get("ui.build.notRemovable", "헐 수 없는 건물입니다")
                : Localization.Get("ui.build.busy", "이미 공사가 걸린 건물입니다"));
            return;
        }

        if (Selected != null) Select(null);
        else if (SelectedRecord != null) SelectRecord(null);
        else if (SelectedMecha != null) SelectMecha(null);
    }

    #endregion

    public void Select(BuildingDataSO data)
    {
        if (Selected == data) return;

        Selected = data;
        if (data != null) { SelectRecord(null); SelectMecha(null); }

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
        if (!IsActive || _input == null) return;

        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.pKey.wasPressedThisFrame && !IsTyping()) ToggleWorkPause();

        UpdateDrag();
        UpdateRemoveDrag();
        if (_cameraFollow == null) return;

        Vector2 move = _input.MoveInput + EdgeScroll();
        if (move.sqrMagnitude > 1f) move.Normalize();

        _cameraFollow.PanBuildView(move * (_panSpeed * _cameraFollow.ViewHalfHeight * Time.unscaledDeltaTime));
    }

    // 가장자리 스크롤 — 지휘 시점(기체를 안 탔을 때)만. 창 밖(포커스 없음)·끌기 중·커서가 화면 밖이면 끈다.
    private Vector2 EdgeScroll()
    {
        if (_edgeScrollPixels <= 0f || !Application.isFocused || _dragging || _removing || PlayerPilot.LocalMecha != null) return Vector2.zero;

        Vector2 p = _input.PointerPosition;
        if (p.x < 0f || p.y < 0f || p.x > Screen.width || p.y > Screen.height) return Vector2.zero;
#if UNITY_EDITOR
        // 에디터는 다른 창(인스펙터·콘솔) 위에서도 포커스가 남고, 커서가 게임 뷰를 나가면 마지막 자리(가장자리)가 남는다 → 끝없이 흐른다.
        UnityEditor.EditorWindow over = UnityEditor.EditorWindow.mouseOverWindow;
        if (over == null || over.GetType().Name != "GameView") return Vector2.zero;
#endif

        Vector2 dir = Vector2.zero;
        if (p.x <= _edgeScrollPixels) dir.x = -1f;
        else if (p.x >= Screen.width - _edgeScrollPixels) dir.x = 1f;
        if (p.y <= _edgeScrollPixels) dir.y = -1f;
        else if (p.y >= Screen.height - _edgeScrollPixels) dir.y = 1f;
        return dir;
    }

    private void LateUpdate()
    {
        CachePointerOverUI();
        if (!IsActive || Selected == null || _builder == null || _builder.Grid == null) return;

        BuildGrid grid = _builder.Grid;
        Vector2Int cell = grid.FootprintAt(MouseWorld(), Selected.Size);

        PlaceGhost(grid, cell, Selected.Size);
        _ghost.color = _ghostColor * (_builder.CanPlace(Selected, cell, out _) ? _ghostTint : _ghostBlockedTint);

        // 방향 — 가운데에서 앞쪽으로 뻗은 막대.
        _ghostArrow.enabled = Selected.Rotatable;
        if (Selected.Rotatable)
        {
            float world = grid.CellSize * Selected.Size;
            Vector2 forward = BuildingRecord.DirStep(_dir);
            _ghostArrow.transform.position = grid.FootprintCenter(cell, Selected.Size) + forward * (world * 0.25f);
            _ghostArrow.transform.rotation = Quaternion.Euler(0f, 0f, -90f * _dir);
            _ghostArrow.transform.localScale = new Vector3(world * 0.15f, world * 0.5f, 1f) / Mathf.Max(0.01f, _ghostArrow.sprite.bounds.size.x);
            _ghostArrow.color = new Color(1f, 1f, 1f, 0.85f);
        }
    }

    private void RefreshMarkers()
    {
        _ghost.enabled = IsActive && Selected != null;
        _ghostArrow.enabled = _ghost.enabled && Selected.Rotatable;
        if (_ghost.enabled)
        {
            Sprite art = BuildingPreviewCache.Preview(Selected, out _ghostColor);
            _ghost.sprite = art != null ? art : _ghostSprite != null ? _ghostSprite : WhiteSprite();
            if (art == null) _ghostColor = Color.white;
        }

        BuildingDataSO data = SelectedRecord != null && _builder != null ? _builder.FindData(SelectedRecord.dataId) : null;
        _selection.enabled = IsActive && data != null;
        if (_selection.enabled)
        {
            PlaceMarker(_selection, _builder.Grid, SelectedRecord.cell, data.Size);
            _selection.color = _selectColor;
        }
    }

    // 미리보기 — 건물 그림을 비율 그대로 자리(정사각형)에 맞춘다.
    private void PlaceGhost(BuildGrid grid, Vector2Int cell, int size)
    {
        _ghost.transform.position = grid.FootprintCenter(cell, size);

        Vector2 spriteSize = _ghost.sprite != null ? (Vector2)_ghost.sprite.bounds.size : Vector2.one;
        float scale = grid.CellSize * size / Mathf.Max(0.01f, Mathf.Max(spriteSize.x, spriteSize.y));
        _ghost.transform.localScale = new Vector3(scale, scale, 1f);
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

    // 입력 콜백(클릭·휠) 안에서 IsPointerOverGameObject를 부르면 Input System이 "지난 프레임 값"이라고 경고한다 →
    // LateUpdate에서 프레임마다 한 번 재 두고(EventSystem.Update가 이번 프레임 레이캐스트를 끝낸 뒤) 다음 프레임 콜백이 그 값을 본다.
    // 콜백은 다음 프레임 Update보다 먼저 오니 경고가 말하는 "지난 프레임 값"과 같다. 꺼지면 false로.
    private bool _pointerOverUI;

    private void CachePointerOverUI() => _pointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

    private bool IsPointerOverUI() => _pointerOverUI;
}
