using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지금 접속한 플레이어의 판 밖 상태를 번호(<see cref="PlayerProfile.Id"/>)로 찾는 목록(2026-12-06).
/// 기지 것이 "누구 것"을 따라갈 때 쓴다 — 주인이 있는 건물에 들어온 것을 주인의 창고로(<see cref="BaseState.Deposit"/>).
///
/// <b>상태를 들지 않는다</b> — 각 플레이어의 것을 가리키기만 한다(RULES: 싱글턴에 플레이어별 상태 금지).
/// 1인 플레이에서는 조종권(<see cref="PlayerPilot.Local"/>)의 것 하나. 멀티(M8)에서는 세션이 접속·퇴장에 맞춰 넣고 뺀다.
/// 없으면(접속 안 함) null — 부르는 쪽이 출고함에 남긴다.
/// </summary>
public static class PlayerDirectory
{
    private static readonly Dictionary<int, PlayerProfile> s_profiles = new();

    public static void Register(PlayerProfile profile)
    {
        if (profile != null && profile.Id != 0) s_profiles[profile.Id] = profile;
    }

    public static void Unregister(PlayerProfile profile)
    {
        if (profile != null && s_profiles.TryGetValue(profile.Id, out PlayerProfile current) && current == profile)
            s_profiles.Remove(profile.Id);
    }

    public static PlayerProfile Find(int id) => s_profiles.TryGetValue(id, out PlayerProfile profile) ? profile : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_profiles.Clear();
}
