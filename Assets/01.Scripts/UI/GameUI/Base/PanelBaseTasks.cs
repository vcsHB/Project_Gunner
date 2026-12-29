using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// <b>작업 현황</b> — 주둔지에서 시간이 걸리는 일을 한 창에 모은다. 센터타워 창의 "작업 현황" 버튼으로 연다. 보기 전용 — 취소는 각 건물 창에서.
///
/// | 묶음 | 줄 |
/// |---|---|
/// | 공사 | 공사 걸린 건물 — 짓기·업그레이드·철거. 진행 중(드론 이동 / %·남은 시간) → 드론 대기 순 |
/// | 제작 | 제작소·가공소 대기열 한 줄씩 + 반복이 재료 부족으로 멈춘 것 |
/// | 개량 | 작업장 개량 |
/// | 연구 | 연구(기지 공용 — 누르면 첫 연구소) |
/// | 수리 | 수리 시설 |
/// | 센터타워 기본 채굴 | 광석마다 창고 수/상한 · 다음 하나까지 |
/// | 출고함 | 받지 않은 것이 있는 건물 |
///
/// 줄을 누르면 창을 닫고 그 건물을 고른다(정보 창) + 카메라가 간다. 0.5초마다 다시 그린다. 묶음 제목·줄은 견본 복제 후 재사용.
/// </summary>
public class PanelBaseTasks : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;

    [Tooltip("ScrollRect의 Content(VerticalLayoutGroup).")]
    [SerializeField] private RectTransform _content;

    [Tooltip("묶음 제목 견본. 꺼 둔다.")]
    [SerializeField] private TextMeshProUGUI _headerTemplate;

    [Tooltip("줄 견본. 꺼 둔다.")]
    [SerializeField] private UIListRow _rowTemplate;

    [SerializeField] private TextMeshProUGUI _textEmpty;

    [SerializeField, Min(0.1f)] private float _refreshInterval = 0.5f;

    private struct Entry
    {
        public bool header;
        public Sprite icon;
        public string title;
        public string sub;
        public string state;
        public int buildingId;
    }

    private readonly List<Entry> _entries = new();
    private readonly List<TextMeshProUGUI> _headers = new();
    private readonly List<UIListRow> _rows = new();
    private readonly StringBuilder _sb = new();
    private float _timer;
    private int _groupStart;

    private static BaseState State => BaseState.Current;

    protected override void Awake()
    {
        base.Awake();
        if (_headerTemplate != null) _headerTemplate.gameObject.SetActive(false);
        if (_rowTemplate != null) _rowTemplate.gameObject.SetActive(false);
    }

    protected override void OnShow()
    {
        _timer = 0f;
        Render();
    }

    private void Update()
    {
        if (!IsShown) return;

        _timer -= Time.unscaledDeltaTime;
        if (_timer > 0f) return;
        Render();
    }

    #region 모으기

    private void Render()
    {
        _timer = _refreshInterval;
        _entries.Clear();

        CollectConstruction();
        CollectFabrication();
        CollectUpgrades();
        CollectResearch();
        CollectRepairs();
        CollectTowerExtract();
        CollectOutputs();

        int jobs = 0;
        for (int i = 0; i < _entries.Count; i++) if (!_entries[i].header) jobs++;

        if (_textTitle != null) _textTitle.text = $"{Localization.Get("ui.tasks.title", "작업 현황")}  <size=80%>{jobs}</size>";
        if (_textEmpty != null)
        {
            _textEmpty.gameObject.SetActive(_entries.Count == 0);
            _textEmpty.text = Localization.Get("ui.tasks.empty", "진행 중인 작업이 없습니다");
        }

        Draw();
    }

    // 묶음 제목은 줄이 하나라도 붙을 때만 남는다 — BeginGroup → 줄들 → EndGroup.
    private void BeginGroup(string title)
    {
        _groupStart = _entries.Count;
        _entries.Add(new Entry { header = true, title = title });
    }

    private void EndGroup()
    {
        int count = _entries.Count - _groupStart - 1;
        if (count <= 0) { _entries.RemoveAt(_groupStart); return; }

        Entry header = _entries[_groupStart];
        header.title = $"{header.title}  <size=80%>{count}</size>";
        _entries[_groupStart] = header;
    }

    private void Add(int buildingId, Sprite icon, string title, string sub, string state)
        => _entries.Add(new Entry { buildingId = buildingId, icon = icon, title = title, sub = sub, state = state });

    private void CollectConstruction()
    {
        BeginGroup(Localization.Get("ui.tasks.construction", "공사"));

        List<BuildingRecord> list = new();
        for (int i = 0; i < State.Buildings.Count; i++)
            if (State.Buildings[i].HasJob) list.Add(State.Buildings[i]);

        // 하는 중(끝 시각 순) → 기다리는 중(계획 순).
        list.Sort((a, b) =>
        {
            if (a.IsWorking != b.IsWorking) return a.IsWorking ? -1 : 1;
            return a.IsWorking ? a.jobEndMs.CompareTo(b.jobEndMs) : a.jobOrder.CompareTo(b.jobOrder);
        });

        int waiting = 0;
        for (int i = 0; i < list.Count; i++)
        {
            BuildingRecord r = list[i];
            string job = r.job switch
            {
                BuildJobType.Build => Localization.Get("ui.build.job.build", "건설"),
                BuildJobType.Upgrade => $"{Localization.Get("ui.build.job.upgrade", "업그레이드")} Lv{r.level + 1}",
                BuildJobType.Demolish => Localization.Get("ui.build.job.demolish", "철거"),
                BuildJobType.Repair => Localization.Get("ui.build.job.repair", "고치기"),
                _ => string.Empty,
            };

            string state;
            if (r.IsWaiting) state = string.Format(Localization.Get("ui.tasks.droneWait", "드론 대기 {0}번째"), ++waiting);
            else if (r.IsDroneFlying) state = Localization.Get("ui.tasks.droneFlying", "드론 이동 중");
            else state = BuildProgress(r); // 공사 멈춤(P) 중엔 남은 시간도 멈춘다

            Add(r.id, null, BuildingName(r), job, state);
        }

        // 재료가 모자라 못 고치는 건물.
        BaseBuilder builder = BaseBuilder.Current;
        for (int i = 0; builder != null && i < State.Buildings.Count; i++)
        {
            BuildingRecord r = State.Buildings[i];
            if (r.IsDamaged && !r.HasJob && builder.IsRepairStalled(r.id))
                Add(r.id, null, BuildingName(r), Localization.Get("ui.build.job.repair", "고치기"), Bad(Localization.Get("ui.tasks.noMaterials", "재료 부족")));
        }

        EndGroup();
    }

    private void CollectFabrication()
    {
        BeginGroup(Localization.Get("ui.tasks.fabrication", "제작·가공"));

        foreach (FabricatorState fab in State.Fabricators.Values)
        {
            string where = BuildingName(State.Find(fab.BuildingId));

            if (fab.RepeatStalled)
                Add(fab.BuildingId, null, Localization.Get("ui.tasks.repeatStalled", "반복 멈춤"), where, Bad(Localization.Get("ui.tasks.noMaterials", "재료 부족")));

            for (int i = 0; i < fab.Queue.Count; i++)
            {
                FabricationJob job = fab.Queue[i];
                ItemDataSO item = Item(job.outputItemId);
                string name = item != null ? item.DisplayName : $"#{job.outputItemId}";
                if (job.outputCount > 1) name += $" ×{job.outputCount}";
                if (fab.RepeatRecipeId == job.recipeId) name += $"  <size=80%>{Localization.Get("ui.tasks.repeat", "반복")}</size>";

                Add(fab.BuildingId, item != null ? item.IconSprite : null, name, where,
                    job.IsWorking ? Progress(job.Progress, job.endMs) : Localization.Get("ui.tasks.queued", "대기"));
            }
        }

        EndGroup();
    }

    private void CollectUpgrades()
    {
        BeginGroup(Localization.Get("ui.tasks.upgrade", "개량"));

        foreach (WorkshopState shop in State.Workshops.Values)
        {
            string where = BuildingName(State.Find(shop.BuildingId));
            for (int i = 0; i < shop.Jobs.Count; i++)
            {
                UpgradeJob job = shop.Jobs[i];
                ItemDataSO weapon = Item(job.weapon.itemId);
                UpgradeSO upgrade = UpgradeSO.Find(job.upgradeId);

                _sb.Clear();
                _sb.Append(weapon != null ? weapon.DisplayName : "?").Append(" — ")
                   .Append(upgrade != null ? upgrade.DisplayName : $"#{job.upgradeId}").Append(' ').Append(job.targetLevel);

                Add(shop.BuildingId, weapon != null ? weapon.IconSprite : null, _sb.ToString(), where, Progress(job.Progress, job.endMs));
            }
        }

        EndGroup();
    }

    private void CollectResearch()
    {
        BeginGroup(Localization.Get("ui.tasks.research", "연구"));

        int lab = FirstLabId();
        List<ResearchJob> jobs = State.Research.Jobs;
        for (int i = 0; i < jobs.Count; i++)
        {
            TechNodeSO node = TechNodeSO.Find(jobs[i].nodeId);
            string name = $"{(node != null ? node.DisplayName : $"#{jobs[i].nodeId}")} {jobs[i].targetLevel}";
            string page = node != null ? PanelResearch.PageName(node.Page) : string.Empty;
            Add(lab, null, name, page, Progress(jobs[i].Progress, jobs[i].endMs));
        }

        EndGroup();
    }

    private void CollectRepairs()
    {
        BeginGroup(Localization.Get("ui.tasks.repair", "수리"));

        foreach (RepairJob job in State.Repairs.Values)
        {
            string name = ItemInstanceRegistry.TryGet(job.coreInstanceId, out ItemInstance core) && core.Data != null
                ? core.Data.DisplayName
                : Localization.Get("ui.tasks.mecha", "기체");
            Add(job.buildingId, core != null && core.Data != null ? core.Data.IconSprite : null, name, BuildingName(State.Find(job.buildingId)), Progress(job.Progress, job.endMs));
        }

        EndGroup();
    }

    private void CollectTowerExtract()
    {
        BeginGroup(Localization.Get("ui.tasks.towerExtract", "센터타워 기본 채굴"));

        int coreId = CenterTower.Current != null && CenterTower.Current.Building != null && CenterTower.Current.Building.Record != null
            ? CenterTower.Current.Building.Record.id : 0;

        long now = WorldClock.NowMs;
        for (int i = 0; i < State.TowerExtracts.Count; i++)
        {
            TowerExtractState e = State.TowerExtracts[i];
            ItemDataSO item = Item(e.itemId);
            int have = State.Storage.CountOf(e.itemId);

            string state = have >= e.cap
                ? Localization.Get("ui.tasks.full", "상한 — 멈춤")
                : $"{Localization.Get("ui.tasks.next", "다음")} {PanelBuild.FormatSeconds(Mathf.Max(0, e.lastMs + e.periodMs - now) * 0.001)}";

            Add(coreId, item != null ? item.IconSprite : null, item != null ? item.DisplayName : $"#{e.itemId}", $"{have} / {e.cap}", state);
        }

        EndGroup();
    }

    private void CollectOutputs()
    {
        BeginGroup(Localization.Get("ui.tasks.output", "출고함 — 받을 것"));

        foreach (OutputBin bin in State.Outputs.Values)
        {
            if (bin.IsEmpty) continue;

            int total = 0;
            for (int i = 0; i < bin.Items.Count; i++) total += bin.Items[i].count;
            ItemDataSO first = Item(bin.Items[0].itemId);

            Add(bin.BuildingId, first != null ? first.IconSprite : null, BuildingName(State.Find(bin.BuildingId)),
                first != null ? (bin.Count > 1 ? $"{first.DisplayName} {Localization.Get("ui.tasks.andMore", "외")} {bin.Count - 1}" : first.DisplayName) : string.Empty,
                $"{total}{Localization.Get("ui.tasks.pieces", "개")}");
        }

        EndGroup();
    }

    #endregion

    #region 그리기

    private void Draw()
    {
        int headers = 0, rows = 0;
        for (int i = 0; i < _entries.Count; i++)
        {
            Entry e = _entries[i];
            Transform t;

            if (e.header)
            {
                TextMeshProUGUI header = HeaderAt(headers++);
                if (header == null) continue;
                header.text = e.title;
                t = header.transform;
            }
            else
            {
                UIListRow row = RowAt(rows++);
                if (row == null) continue;
                row.Payload = e.buildingId;
                row.Set(e.icon, e.title, e.sub, e.state, false);
                t = row.transform;
            }

            t.SetSiblingIndex(i);
        }

        for (int i = headers; i < _headers.Count; i++) _headers[i].gameObject.SetActive(false);
        for (int i = rows; i < _rows.Count; i++) _rows[i].gameObject.SetActive(false);
    }

    private TextMeshProUGUI HeaderAt(int index)
    {
        if (_headerTemplate == null || _content == null) return null;
        while (_headers.Count <= index) _headers.Add(Instantiate(_headerTemplate, _content));
        _headers[index].gameObject.SetActive(true);
        return _headers[index];
    }

    private UIListRow RowAt(int index)
    {
        if (_rowTemplate == null || _content == null) return null;
        while (_rows.Count <= index)
        {
            UIListRow row = Instantiate(_rowTemplate, _content);
            row.OnClickedEvent += HandleRowClicked;
            _rows.Add(row);
        }
        _rows[index].gameObject.SetActive(true);
        return _rows[index];
    }

    #endregion

    // 그 건물을 고르고(정보 창) 카메라를 옮긴다. 창은 닫는다 — 가운데를 가린다.
    private void HandleRowClicked(UIListRow row)
    {
        if (row.Payload is not int id || id == 0) return;

        BuildingRecord record = State.Find(id);
        if (record == null) return;

        Hide();

        BaseBuilder builder = BaseBuilder.Current;
        Vector2 at = builder != null
            ? (builder.FindSpawned(id) is Building b && b != null ? (Vector2)b.transform.position : (Vector2)builder.HalfCellToWorld(record.CenterHalf.x, record.CenterHalf.y))
            : Vector2.zero;

        CameraFollowEffector camera = FindAnyObjectByType<CameraFollowEffector>();
        if (camera != null && builder != null) camera.CenterBuildView(at);

        if (BuildPlacementController.Current != null) BuildPlacementController.Current.SelectRecord(record);
    }

    #region 글

    private static string Progress(float progress, long endMs)
        => $"{(progress * 100f):0}%  {PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(endMs))}";

    // 건물 공사 — 드론 일 시각(BaseState.WorkNowMs) 기준.
    private static string BuildProgress(BuildingRecord r)
        => $"{(r.Progress * 100f):0}%  {PanelBuild.FormatSeconds(BuildingRecord.JobRemainingSeconds(r.jobEndMs))}";

    private static string Bad(string text)
        => $"<color=#{ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.bad)}>{text}</color>";

    private static ItemDataSO Item(uint id)
        => id != 0 && ItemDatabaseSO.Instance != null && ItemDatabaseSO.Instance.TryGet(id, out ItemDataSO data) ? data : null;

    private static string BuildingName(BuildingRecord record)
    {
        if (record == null) return "?";
        BuildingDataSO data = BaseBuilder.Current != null ? BaseBuilder.Current.FindData(record.dataId) : null;
        return data != null ? data.DisplayName : $"#{record.dataId}";
    }

    private static int FirstLabId()
    {
        ResearchLab lab = FindAnyObjectByType<ResearchLab>();
        return lab != null && lab.Building != null && lab.Building.Record != null ? lab.Building.Record.id : 0;
    }

    #endregion
}
