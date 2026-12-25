using System;
using UnityEngine;

/// <summary>
/// 씬에 선 건물 — 기록(<see cref="BuildingRecord"/>)의 <b>표현</b>. 상태는 기록에 있고 이건 보여 주기만 한다.
/// 기능 컴포넌트(수리 시설 등)는 같은 오브젝트에서 이걸 찾아 <see cref="IsOperational"/>·<see cref="Level"/>·<see cref="OnChangedEvent"/>를 본다.
///
/// | 비주얼 | 언제 |
/// |---|---|
/// | <see cref="_constructionVisual"/> | 아직 레벨 0(계획·처음 짓는 중) |
/// | <see cref="_builtVisual"/> | 다 지었다 |
/// | <see cref="_planMark"/> | 공사가 계획돼 드론을 기다린다 |
///
/// 처음 짓는 중에는 기능이 꺼진다. 업그레이드·헐기 중에는 이전 레벨로 계속 돈다.
/// 드론이 빔을 쏠 자리는 <see cref="WorkPoint"/>.
/// </summary>
public class Building : MonoBehaviour
{
    /// <summary>레벨이 오르거나 공사가 바뀌었다.</summary>
    public event Action<Building> OnChangedEvent;

    [SerializeField] private GameObject _constructionVisual;
    [SerializeField] private GameObject _builtVisual;
    [SerializeField] private GameObject _planMark;

    [Tooltip("드론이 빔을 쏘는 곳. 비우면 이 오브젝트.")]
    [SerializeField] private Transform _workPoint;

    public BuildingDataSO Data { get; private set; }
    public BuildingRecord Record { get; private set; }

    public int Level => Record != null ? Record.level : 0;
    public bool IsBuilt => Record != null && Record.IsBuilt;
    public bool IsBroken => Record != null && Record.IsBroken;
    public bool IsOperational => Record != null && Record.IsOperational;

    /// <summary>맞는 몸. 다 지으면 생긴다. 밟고 다니는 것(벨트)은 없다.</summary>
    public BuildingBody Body { get; private set; }
    public bool IsWorking => Record != null && Record.IsWorking;
    public float Progress => Record != null ? Record.Progress : 0f;

    public Transform WorkPoint => _workPoint != null ? _workPoint : transform;

    internal void Bind(BuildingDataSO data, BuildingRecord record)
    {
        Data = data;
        Record = record;
        EnsureLabel();
        Refresh();
    }

    // 이름표 — 2×2 이상만(벨트·벽 제외). 자원 블록과 헷갈리지 않게(다듬기 1). 모양은 Resources/World/BuildingLabel.
    private const string LabelPath = "World/BuildingLabel";
    private static GameObject s_labelPrefab;
    private TMPro.TextMeshPro _label;

    private void EnsureLabel()
    {
        if (Data == null || Data.Size < 2) return;
        if (_label == null)
        {
            if (s_labelPrefab == null) s_labelPrefab = Resources.Load<GameObject>(LabelPath);
            if (s_labelPrefab == null) return;
            _label = Instantiate(s_labelPrefab, transform).GetComponent<TMPro.TextMeshPro>();
            _label.transform.localPosition = new Vector3(0f, -Data.Size * 0.5f - 0.6f, 0f); // 건물 바로 아래
            _label.rectTransform.sizeDelta = new Vector2(Data.Size + 2f, 0.7f);
        }
        _label.text = Data.DisplayName;
    }

    // 이름표는 월드 글이라 UIPanelBase가 다시 그려 주지 않는다.
    private void OnEnable() => Localization.OnChangedEvent += RefreshLabel;
    private void OnDisable() => Localization.OnChangedEvent -= RefreshLabel;

    private void RefreshLabel()
    {
        if (_label != null && Data != null) _label.text = Data.DisplayName;
    }

    internal void Refresh()
    {
        if (_constructionVisual != null) _constructionVisual.SetActive(!IsBuilt);
        if (_builtVisual != null) _builtVisual.SetActive(IsBuilt);
        TintBroken(IsBroken);

        if (IsBuilt && Data != null && !Data.IsWalkable && Body == null) Body = BuildingBody.Create(this);
        if (Body != null) Body.Sync();

        if (_planMark != null) _planMark.SetActive(Record != null && Record.IsWaiting);

        OnChangedEvent?.Invoke(this);
    }

    // 부서진 건물은 어둡게 남는다. 원래 색은 처음 어두워질 때 적어 둔다.
    private const float BrokenDim = 0.35f;
    private SpriteRenderer[] _tinted;
    private Color[] _originalColors;
    private bool _dimmed;

    private void TintBroken(bool broken)
    {
        if (_dimmed == broken || _builtVisual == null) return;
        _dimmed = broken;

        if (_tinted == null)
        {
            _tinted = _builtVisual.GetComponentsInChildren<SpriteRenderer>(true);
            _originalColors = new Color[_tinted.Length];
            for (int i = 0; i < _tinted.Length; i++) _originalColors[i] = _tinted[i].color;
        }

        for (int i = 0; i < _tinted.Length; i++)
        {
            Color c = _originalColors[i];
            if (_tinted[i] != null) _tinted[i].color = broken ? new Color(c.r * BrokenDim, c.g * BrokenDim, c.b * BrokenDim, c.a) : c;
        }
    }
}
