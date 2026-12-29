using System.Collections.Generic;
using UnityEngine;

/// <summary>안내 화살표 종류 — 색·우선순위만(표시 전용, 저장 안 함).</summary>
public enum GuideTargetType
{
    Exit = 0,
    Objective = 1,
    Boss = 2,
}

/// <summary>
/// 화면 끝 화살표가 가리킬 곳 — 필드 시스템이 주인(owner) 단위로 넣고 뺀다. 그리는 것은 <see cref="HudObjective"/>.
/// 탈출구는 HUD가 <see cref="ExtractionZone.All"/>에서 직접 고른다(여기 넣지 않음). 로컬 화면용 — 동기화 상태 아님.
/// </summary>
public static class FieldGuide
{
    public struct Target
    {
        public Vector2 position;
        public GuideTargetType type;
    }

    private static readonly Dictionary<object, Target> s_targets = new();

    public static IReadOnlyDictionary<object, Target> Targets => s_targets;

    public static void Set(object owner, Vector2 position, GuideTargetType type)
    {
        if (owner == null) return;
        s_targets[owner] = new Target { position = position, type = type };
    }

    public static void Clear(object owner)
    {
        if (owner != null) s_targets.Remove(owner);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_targets.Clear();
}
