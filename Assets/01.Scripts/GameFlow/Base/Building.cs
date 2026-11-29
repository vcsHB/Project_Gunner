using System;
using UnityEngine;

/// <summary>
/// 씬에 선 건물 — 기록(<see cref="BuildingRecord"/>)의 <b>표현</b>. 상태는 기록에 있고 이건 보여 주기만 한다.
/// 기능 컴포넌트(수리 시설 등)는 같은 오브젝트에서 이걸 찾아 <see cref="IsOperational"/>·<see cref="Level"/>·<see cref="OnChangedEvent"/>를 본다.
///
/// 짓는 중에는 <see cref="_constructionVisual"/>, 다 지으면 <see cref="_builtVisual"/>. 처음 짓는 중(레벨 0)에는 기능이 꺼진다.
/// 업그레이드 중에는 이전 레벨로 계속 돈다.
/// </summary>
public class Building : MonoBehaviour
{
    /// <summary>레벨이 오르거나 짓기 시작했다.</summary>
    public event Action<Building> OnChangedEvent;

    [SerializeField] private GameObject _constructionVisual;
    [SerializeField] private GameObject _builtVisual;

    public BuildingDataSO Data { get; private set; }
    public BuildingRecord Record { get; private set; }

    public int Level => Record != null ? Record.level : 0;
    public bool IsOperational => Record != null && Record.IsOperational;
    public bool IsPending => Record != null && Record.IsPending;
    public float Progress => Record != null ? Record.Progress : 0f;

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

        OnChangedEvent?.Invoke(this);
    }
}
