using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 강조 상태의 중심. 플레이어의 눈길을 끌 곳(새 아이템, 받을 퀘스트…)을 모은다. 표시는 <see cref="HighlighterBase"/>가 한다.
///
/// 강조가 생기는 길은 둘이다.
///
/// | 길 | 어떻게 | 언제 |
/// |---|---|---|
/// | <b>찍기</b> | 컨텐츠가 <see cref="Mark"/>/<see cref="Clear"/>를 부른다 | 한 번 일어난 일 — "탈출해서 이걸 얻었다" |
/// | <b>관측</b> | 데이터 모델이 <see cref="IHighlightSource"/>로 등록하면, 여기서 값을 물어보고 바뀔 때 알림을 받는다 | 늘 참인 상태 — "받을 수 있는 퀘스트가 3개" |
///
/// 한 (종류, 대상)의 값 = 찍은 수 + 등록된 소스들이 답한 수. 0이면 강조가 없다.
///
/// <b>씬을 건너도 남는다</b>(정적). 주둔지로 돌아와서 뜨는 새 아이템 점이 그렇다. 플레이 시작 때 비운다.
/// <b>이 화면의 것</b>이다 — 표시 상태라 로컬에만 있다. 판정·저장에 쓰지 않는다(RULES — 싱글턴에 플레이어별 상태 금지는 게임 상태 이야기다).
/// </summary>
public static class Highlight
{
    /// <summary>(종류, 대상)의 값이 바뀌었을 수 있다. 대상이 <see cref="HighlightKey.Any"/>면 그 종류 전체를 다시 보라는 뜻.</summary>
    public static event Action<HighlightType, HighlightKey> OnChangedEvent;

    private static readonly Dictionary<(HighlightType, HighlightKey), int> s_marks = new();
    private static readonly Dictionary<HighlightType, int> s_markTotals = new();
    private static readonly List<(HighlightType type, IHighlightSource source, Action<HighlightKey> handler)> s_sources = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_marks.Clear();
        s_markTotals.Clear();
        s_sources.Clear();
        OnChangedEvent = null;
    }

    #region 찍기

    /// <summary>강조를 더한다. 종류는 플래그 하나만.</summary>
    public static void Mark(HighlightType type, HighlightKey key, int count = 1)
    {
        if (!IsSingle(type) || key.IsNone || key.IsAny || count <= 0) return;

        Set(type, key, Get(type, key) + count);
    }

    /// <summary>값을 정한다. 0이면 지운다.</summary>
    public static void Set(HighlightType type, HighlightKey key, int count)
    {
        if (!IsSingle(type) || key.IsNone || key.IsAny) return;

        int before = Get(type, key);
        count = Mathf.Max(0, count);
        if (before == count) return;

        if (count == 0) s_marks.Remove((type, key));
        else s_marks[(type, key)] = count;

        s_markTotals.TryGetValue(type, out int total);
        s_markTotals[type] = total - before + count;

        OnChangedEvent?.Invoke(type, key);
    }

    public static void Clear(HighlightType type, HighlightKey key) => Set(type, key, 0);

    /// <summary>그 종류의 찍은 것을 전부 지운다. 관측 소스는 건드리지 않는다.</summary>
    public static void ClearAll(HighlightType type)
    {
        if (!IsSingle(type)) return;

        List<(HighlightType, HighlightKey)> removed = null;
        foreach ((HighlightType, HighlightKey) entry in s_marks.Keys)
        {
            if (entry.Item1 != type) continue;
            (removed ??= new()).Add(entry);
        }

        if (removed == null) return;

        for (int i = 0; i < removed.Count; i++) s_marks.Remove(removed[i]);
        s_markTotals[type] = 0;

        OnChangedEvent?.Invoke(type, HighlightKey.Any);
    }

    private static int Get(HighlightType type, HighlightKey key)
        => s_marks.TryGetValue((type, key), out int count) ? count : 0;

    #endregion

    #region 관측

    /// <summary>데이터 모델을 등록한다. 등록한 쪽이 사라질 때 <see cref="Unregister"/>.</summary>
    public static void Register(HighlightType type, IHighlightSource source)
    {
        if (!IsSingle(type) || source == null) return;

        for (int i = 0; i < s_sources.Count; i++)
            if (s_sources[i].type == type && s_sources[i].source == source) return;

        // 등록을 풀 때 떼야 하므로 처리기를 함께 둔다.
        Action<HighlightKey> handler = key => OnChangedEvent?.Invoke(type, key);
        s_sources.Add((type, source, handler));
        source.OnHighlightChangedEvent += handler;

        OnChangedEvent?.Invoke(type, HighlightKey.Any);
    }

    public static void Unregister(HighlightType type, IHighlightSource source)
    {
        for (int i = s_sources.Count - 1; i >= 0; i--)
        {
            if (s_sources[i].type != type || s_sources[i].source != source) continue;

            source.OnHighlightChangedEvent -= s_sources[i].handler;
            s_sources.RemoveAt(i);
            OnChangedEvent?.Invoke(type, HighlightKey.Any);
        }
    }

    #endregion

    #region 읽기

    /// <summary>
    /// 강조 값. <paramref name="mask"/>는 여러 종류를 합칠 수 있다. 대상이 <see cref="HighlightKey.Any"/>면 그 종류 전체 합계.
    /// </summary>
    public static int Count(HighlightType mask, HighlightKey key)
    {
        if (mask == HighlightType.None || key.IsNone) return 0;

        int sum = 0;

        foreach (HighlightType type in Flags)
        {
            if ((mask & type) == 0) continue;

            if (key.IsAny)
            {
                s_markTotals.TryGetValue(type, out int total);
                sum += total;
            }
            else
            {
                sum += Get(type, key);
            }

            for (int i = 0; i < s_sources.Count; i++)
                if (s_sources[i].type == type) sum += Mathf.Max(0, s_sources[i].source.GetHighlightCount(key));
        }

        return sum;
    }

    public static bool Has(HighlightType mask, HighlightKey key) => Count(mask, key) > 0;

    #endregion

    private static readonly HighlightType[] Flags = BuildFlags();

    private static HighlightType[] BuildFlags()
    {
        List<HighlightType> flags = new();
        foreach (HighlightType value in Enum.GetValues(typeof(HighlightType)))
            if (IsSingle(value)) flags.Add(value);

        return flags.ToArray();
    }

    private static bool IsSingle(HighlightType type) => type != HighlightType.None && (type & (type - 1)) == 0;

    /// <summary>마스크를 플래그 하나씩 돈다. 지울 때(<see cref="HighlighterBase.Acknowledge"/>) 쓴다.</summary>
    public static IEnumerable<HighlightType> Split(HighlightType mask)
    {
        foreach (HighlightType type in Flags)
            if ((mask & type) != 0) yield return type;
    }
}

/// <summary>
/// 관측되는 데이터 모델. 강조 값을 직접 들고 있지 않고 <b>물어보면 답한다</b> — 퀘스트 게시판이 "받을 수 있는 퀘스트 수"를 답하는 식.
/// 값이 바뀌면 <see cref="OnHighlightChangedEvent"/>를 쏜다(대상을 모르면 <see cref="HighlightKey.Any"/>).
/// </summary>
public interface IHighlightSource
{
    event Action<HighlightKey> OnHighlightChangedEvent;

    /// <summary>이 대상의 값. <see cref="HighlightKey.Any"/>면 전체 합계.</summary>
    int GetHighlightCount(HighlightKey key);
}
