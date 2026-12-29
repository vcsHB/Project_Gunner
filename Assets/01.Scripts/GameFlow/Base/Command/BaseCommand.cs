using System;

/// <summary>기지 조작 종류 — 선(게스트 → 호스트)으로 오간다. 값 재사용 금지, 뒤에만 추가.</summary>
public enum BaseCommandType
{
    None = 0,
    Build = 1,
    Upgrade = 2,
    Demolish = 3,
    CancelPlan = 4,
    Remove = 5,
    Rotate = 6,
    ResearchStart = 7,
    ResearchCancel = 8,
    FabEnqueue = 9,
    FabCancel = 10,
    FabRepeat = 11,
    WorkshopStart = 12,
    WorkshopCancel = 13,
    OutputTake = 14,
    ContractAccept = 15,
    ContractAbandon = 16,
    ProjectBegin = 17,
    Deposit = 18,
    Pay = 19,
    ContractComplete = 20,
    WorkPause = 21,
}

/// <summary>
/// 기지 조작 한 건 — 값만(참조 없음). 실행은 <see cref="BaseCommands.Execute"/>.
///
/// | 종류 | building | data | 그 밖 |
/// |---|---|---|---|
/// | Build | — | 건물 Id | x·y 칸, arg 방향 |
/// | Upgrade·Demolish·CancelPlan·Remove | 건물 번호 | — | Remove = 안 지었으면 거두고 지었으면 헐기 |
/// | Rotate | 건물 번호(0이면 x·y 칸에 선 것) | — | arg 방향 |
/// | ResearchStart | 연구소 번호 | 기술 Id | |
/// | ResearchCancel | 연구소 번호 | 기술 Id(확인용) | index = 작업 칸 |
/// | FabEnqueue·FabRepeat | 제작소 번호 | 제작법 Id | |
/// | FabCancel | 제작소 번호 | — | job = 작업 order |
/// | WorkshopStart | 작업장 번호 | 개량 Id | index = 개인 창고 칸, job = 그 칸의 아이템 Id(확인용) |
/// | WorkshopCancel | 작업장 번호 | 개량 Id(확인용) | index = 작업 칸 |
/// | OutputTake | 출고함 건물 번호 | — | index(&lt;0 전부) |
/// | ContractAccept·Abandon·ProjectBegin | — | 의뢰·공사 Id | |
/// | ContractComplete | — | 의뢰 Id | 게스트가 자기 판에서 끝낸 것 — 호스트는 상태·평판만(보상은 게스트가 이미 받음). 받아 둔 것만 |
/// | Deposit·Pay | — | 아이템 Id(기지 물자) | arg = 개수. 게스트가 자기 쪽에서 기지 창고에 넣고 뺀 것(적재함 내리기·즉시 수리 등)을 호스트에 옮긴다 |
/// | WorkPause | — | — | arg = 1 멈춤 / 0 이음. 켜진 터의 드론 공사 전부(<see cref="BaseState.SetWorkPaused"/>) |
/// </summary>
[Serializable]
public sealed class BaseCommand
{
    public BaseCommandType type;

    /// <summary>보낸 쪽이 매기는 번호 — 답(<see cref="BaseCommandReply"/>)을 맞춘다.</summary>
    public int seq;

    public int building;
    public int data;
    public int x;
    public int y;
    public int arg;
    public int index = -1;
    public long job;

    /// <summary>실패해도 알리지 않는다(끌어 깔기의 꺾기처럼 덤으로 보낸 것).</summary>
    public bool quiet;

    /// <summary>보낸 쪽이 서 있는 터(regionId, 0 = 주둔지) — 호스트가 다른 터에 있으면 터 명령은 거절(C-8). <see cref="BaseCommands.Run(BaseCommand, out string)"/>가 채운다.</summary>
    public int site;

    public UnityEngine.Vector2Int Cell => new(x, y);
}

/// <summary>호스트의 답. 실패면 게스트가 까닭을 토스트로.</summary>
[Serializable]
public sealed class BaseCommandReply
{
    public int seq;
    public BaseCommandType type;
    public bool ok;
    public string reason;
    public bool quiet;
}
