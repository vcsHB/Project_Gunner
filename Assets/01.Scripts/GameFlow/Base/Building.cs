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
    public bool IsOperational => Record != null && Record.IsOperational;
    public bool IsWorking => Record != null && Record.IsWorking;
    public float Progress => Record != null ? Record.Progress : 0f;

    public Transform WorkPoint => _workPoint != null ? _workPoint : transform;

    internal void Bind(BuildingDataSO data, BuildingRecord record)
    {
        Data = data;
        Record = record;
        Refresh();
    }

    internal void Refresh()
    {
        if (_constructionVisual != null) _constructionVisual.SetActive(!IsOperational);
        if (_builtVisual != null) _builtVisual.SetActive(IsOperational);
        if (_planMark != null) _planMark.SetActive(Record != null && Record.IsWaiting);

        OnChangedEvent?.Invoke(this);
    }
}
