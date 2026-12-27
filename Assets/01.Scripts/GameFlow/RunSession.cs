using System;
using System.Collections.Generic;

/// <summary>
/// 판(월드) 단위 상태의 시작점. 기체 수명과 떨어져 있다 — 기체가 몇 대 서든, 한 플레이어가 새 판을 맞든
/// 월드를 되돌리는 건 여기 한 곳이다.
///
/// 되돌리는 것: <see cref="ItemInstanceRegistry"/>(판 밖 상태가 붙잡은 것 + <c>keep</c> 제외), <see cref="GameRandom"/> 시드.
///
/// 부르는 곳(지금):
/// | 언제 | 누가 |
/// |---|---|
/// | 씬 진입(들고 온 기록 / 필드 씬 직접 시작) | <see cref="PlayerPilot"/>.EnterScene |
/// | 죽음 → 그 자리 새 판 | <see cref="RunController"/>.RespawnPlayer |
///
/// 멀티(넷코드 단계): 판 리셋은 서버만 부르고, 개인 리스폰은 리셋 없이 따로 간다.
/// </summary>
public static class RunSession
{
    /// <summary>
    /// 시드 주입 자리. 비우면(null) 판마다 <see cref="Environment.TickCount"/>.
    /// 서버가 정한 시드·재현이 필요한 시험은 리셋 전에 여기 넣는다.
    /// </summary>
    public static int? SeedOverride { get; set; }

    /// <summary>마지막 리셋에 뿌린 시드. 협동 호스트가 게스트에게 보낸다(<see cref="NetWorldTransport"/>).</summary>
    public static int CurrentSeed { get; private set; }

    /// <summary>다음 리셋 한 번만 쓸 시드(쓰면 비움). 협동 게스트가 호스트 판에 합류할 때(<see cref="NetWorldTransport"/>). <see cref="SeedOverride"/>보다 앞선다.</summary>
    public static int? NextSeed { get; set; }

    // 도메인 리로드를 끈 플레이 모드에서도 지난 세션의 주입값이 남지 않게.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        SeedOverride = null;
        NextSeed = null;
        CurrentSeed = 0;
    }

    /// <summary>
    /// 새 판. 이전 판의 아이템 인스턴스를 지우고 시드를 다시 뿌린다.
    /// <paramref name="keepInstances"/>는 판을 건너 살아남는 것(안전 슬롯). 창고·격납고·출고함은 알아서 남긴다.
    /// 장비·적재함을 비우는 건 부르는 쪽이 먼저 한다.
    /// </summary>
    public static void ResetWorld(IReadOnlyCollection<uint> keepInstances = null)
    {
        HashSet<uint> keep = keepInstances != null ? new HashSet<uint>(keepInstances) : new HashSet<uint>();
        PlayerPilot.CollectPersistentInstances(keep);

        ItemInstanceRegistry.ClearExcept(keep);
        CurrentSeed = NextSeed ?? SeedOverride ?? Environment.TickCount;
        NextSeed = null;
        GameRandom.Reseed(CurrentSeed);
    }
}
