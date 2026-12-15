using System;
using System.Collections.Generic;

/// <summary>벨트 위에 있는 것 하나 — 떠난 시각과 닿을 시각만. 칸마다 움직이지 않는다.</summary>
[Serializable]
public sealed class BeltCargo
{
    public ItemStack stack;
    public long departMs;
    public long arriveMs;
}

/// <summary>
/// <b>벨트 한 줄</b>(2026-12-08, 1차) — 출고함이 있는 건물(채굴기·제작소) → 벨트 칸들 → 커맨더 코어. 한 방향, 분기·합류 없음.
///
/// <b>속도 그래프 + 사건 시각.</b> 아이템을 칸마다 옮기지 않는다:
/// | 값 | 뜻 |
/// |---|---|
/// | <see cref="periodMs"/> | 한 개를 싣는 간격(처리량). 출고함에서 이 간격으로 하나씩 꺼낸다 |
/// | <see cref="TransitMs"/> | 칸 수 × 칸당 시간. 실은 것은 이만큼 뒤에 코어에 닿는다 |
/// | <see cref="nextPullMs"/> | 다음에 실을 수 있는 시각. 출고함이 비면 지금으로 당긴다(쉬는 동안 처리량을 쌓아 두지 않는다) |
///
/// 거두기는 <see cref="BaseState.SettleBelts"/> — 몇 번 불러도 같다. 꺼진 동안은 다음에 볼 때 한 번에(채굴기와 같은 식).
/// 줄의 모양(어느 칸이 어디로 이어지나)은 씬이 격자로 찾는다(<see cref="ConveyorNetwork"/>). 여기는 값과 시각만.
/// </summary>
[Serializable]
public sealed class BeltLine
{
    public int sourceId;
    public int sinkId;

    /// <summary>벨트 칸(건물 번호), 출발 쪽부터.</summary>
    public List<int> tileIds = new();

    public long msPerTile;
    public long periodMs;
    public long nextPullMs;

    public List<BeltCargo> cargo = new();

    public long TransitMs => Math.Max(1L, tileIds.Count * msPerTile);

    /// <summary>코어에 닿지 않은 줄(2026-12-16) — 실은 것은 끝 칸부터 한 칸에 하나씩 쌓이고, 칸 수만큼 차면 싣기를 멈춘다.</summary>
    public bool IsDeadEnd => sinkId == 0;

    public bool Contains(int buildingId) => sourceId == buildingId || sinkId == buildingId || tileIds.Contains(buildingId);
}
