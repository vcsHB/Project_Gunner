using System;
using System.Collections.Generic;

/// <summary>채굴기가 캐는 블록 하나 — 순번과 거기서 나오는 아이템. 계획할 때 씬에서 적어 둔다(씬 밖에서도 캐야 해서).</summary>
[Serializable]
public struct MinerTarget
{
    /// <summary>자원 블록 생성 순번(<see cref="BaseState.Nodes"/>의 키).</summary>
    public int nodeIndex;

    public uint itemId;
}

/// <summary>
/// 자동 채굴기 하나의 상태(2026-12-07) — <b>값과 시각만</b>. 기지 상태(<see cref="BaseState.Miners"/>)가 건물 번호로 든다.
///
/// <b>타이머가 없다.</b> "마지막으로 거둔 시각"(<see cref="lastMs"/>)만 적고, 누가 볼 때(<see cref="BaseState.SettleMiner"/>)
/// <c>(지금 − 그때) ÷ 한 개 시간</c>만큼 한 번에 캔다. 꺼진 동안·필드에 나가 있던 동안도 같은 식 — 따라잡기 코드가 없다.
/// 나머지 시간은 버리지 않는다(<see cref="lastMs"/>를 캔 개수 × 한 개 시간만큼만 민다).
///
/// 옆에 붙은 블록(<see cref="targets"/>)을 순서대로 캔다. 다 캐면 블록은 잔해가 되고 채굴기는 멈춘다(2026-12-06 결정).
/// 캔 것은 출고함(<see cref="OutputBin"/>)으로 — 받기 [E] 또는 벨트(다음).
/// </summary>
[Serializable]
public sealed class MinerState
{
    public int buildingId;

    public List<MinerTarget> targets = new();

    /// <summary>레벨별 한 개 캐는 시간(밀리초). [0] = 레벨 1. 씬의 채굴기(<see cref="AutoMiner"/>)가 데이터에서 채운다.</summary>
    public long[] periodMs = Array.Empty<long>();

    /// <summary>마지막으로 거둔 시각(UTC 밀리초). 다 지은 그 시각부터 센다.</summary>
    public long lastMs;

    /// <summary>캘 블록이 남지 않았다 — 멈췄다.</summary>
    public bool exhausted;

    /// <summary>그 레벨의 한 개 시간. 표가 모자라면 마지막 값. 없으면 0(안 캔다).</summary>
    public long PeriodFor(int level)
    {
        if (periodMs == null || periodMs.Length == 0 || level <= 0) return 0;
        return periodMs[Math.Min(level, periodMs.Length) - 1];
    }
}

/// <summary>코어 기본 채굴 한 줄(<see cref="BaseState.CoreExtracts"/>) — 값과 시각만.</summary>
[Serializable]
public sealed class CoreExtractState
{
    public uint itemId;
    public long periodMs;

    /// <summary>기지 창고에 이만큼 있으면 쌓지 않는다.</summary>
    public int cap;

    public long lastMs;
}
