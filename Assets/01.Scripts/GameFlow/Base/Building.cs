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

    /// <summary>
    /// 다 지은 몸의 대표 그림 — 슬롯 그림(<see cref="ArtSlotSprite"/>)이 있으면 그것(색 흰), 없으면 첫 SpriteRenderer의 임시 그림·색.
    /// 프리팹 에셋에서 부른다(Awake 전이라 슬롯을 직접 찾는다). 건설 창 칸·놓기 미리보기용.
    /// </summary>
    public Sprite PreviewSprite(out Color color)
    {
        color = Color.white;
        if (_builtVisual == null) return null;

        foreach (ArtSlotSprite slot in _builtVisual.GetComponentsInChildren<ArtSlotSprite>(true))
        {
            Sprite art = ArtSlotTableSO.GetArt(slot.Slot);
            if (art != null) return art;
        }

        SpriteRenderer sr = _builtVisual.GetComponentInChildren<SpriteRenderer>(true);
        if (sr == null) return null;
        color = sr.color;
        return sr.sprite;
    }

    internal void Bind(BuildingDataSO data, BuildingRecord record)
    {
        Data = data;
        Record = record;
        Refresh();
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
