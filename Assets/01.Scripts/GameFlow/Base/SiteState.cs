using System.Collections.Generic;

/// <summary>
/// <b>터 하나의 기지 상태</b> — 주둔지(<see cref="GarrisonId"/>) 또는 확보한 지역(키 = <see cref="RegionDataSO.Id"/>).
/// 건물·광맥·창고·드론·벨트·채굴·제작·작업장·수리·습격·전초·블럭 차이. 전역(연구·의뢰·지역 기록·프로젝트·보스·격납고)은 <see cref="BaseState"/>.
/// <see cref="BaseState"/>의 기존 멤버(<c>Buildings</c>·<c>Storage</c>…)는 <see cref="BaseState.ActiveSite"/>의 것을 넘긴다 — 부르는 곳은 그대로.
/// 공사·수리·제작 타이머는 <b>켜진 터만</b> 건다. 꺼진 터는 다시 켤 때 시각으로 따라잡는다(<see cref="BaseState.ResumeTimers"/>, 불러오기와 같은 길).
/// </summary>
public sealed class SiteState
{
    /// <summary>주둔지의 터 키.</summary>
    public const int GarrisonId = 0;

    public SiteState(int regionId) => RegionId = regionId;

    public int RegionId { get; }

    public bool IsGarrison => RegionId == GarrisonId;

    /// <summary>확보 퀘스트 중(핵심을 놓고 방어 중·실패) — 아직 기지가 아니다. 저장하지 않고 씬을 떠나면 버린다(<see cref="CaptureQuest"/>).</summary>
    public bool Pending { get; set; }

    public Inventory Storage { get; } = new(BaseState.StorageCapacity) { Filter = StorageRoute.BaseOnly, StackScale = BaseState.StorageStackScale };

    public Dictionary<int, int> Nodes { get; } = new();
    public List<BuildingRecord> Buildings { get; } = new();
    public Dictionary<int, FabricatorState> Fabricators { get; } = new();
    public Dictionary<int, WorkshopState> Workshops { get; } = new();
    public Dictionary<int, OutputBin> Outputs { get; } = new();
    public Dictionary<int, RepairJob> Repairs { get; } = new();
    public List<TowerExtractState> TowerExtracts { get; } = new();
    public Dictionary<int, MinerState> Miners { get; } = new();
    public List<BeltLine> BeltLines { get; } = new();
    public List<DroneState> Drones { get; } = new();

    public RaidState Raid { get; set; } = new();
    public OutpostState Outpost { get; set; } = new();

    /// <summary>지형 변경 — <see cref="MapBlockDiff"/> 정수 줄(<see cref="MapBlockDiff.Stride"/>개씩). 확보 지역만, <c>.gmap</c>을 깐 뒤 다시 입힌다. 주둔지는 비어 있다.</summary>
    public List<int> Blocks { get; } = new();

    public int DroneOverride { get; set; } = -1;

    /// <summary>공사(드론 일)를 멈춘 시각(UTC 밀리초). 0 = 돈다. <see cref="BaseState.SetWorkPaused"/>.</summary>
    public long WorkPausedMs { get; set; }

    internal readonly Dictionary<int, TimerHandle> timers = new();
    internal readonly Dictionary<int, TimerHandle> repairTimers = new();
}
