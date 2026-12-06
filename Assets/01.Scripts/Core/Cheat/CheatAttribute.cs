using System;

/// <summary>
/// 치트 하나. <b>정적 메서드에 붙이면</b> 치트 창(<c>Tools > Cheats</c>)에 버튼으로 뜬다 — 등록 코드가 없다(2026-11-30).
///
/// 인자는 없거나, 기본형(int·float·double·bool·string) 몇 개. 창이 입력 칸을 만든다. 기본값은 메서드의 기본 인자.
/// 같은 <see cref="Category"/>끼리 한 묶음, <see cref="Order"/> 순.
///
/// <code>
/// [Cheat("시간", "1시간 감기")]
/// private static void SkipHour() => WorldClock.Skip(3_600_000L);
/// </code>
///
/// 치트는 게임 상태를 바꾸는 <b>정식 경로</b>(공개 API)만 부른다 — 치트만 아는 뒷문을 만들면 치트로 본 결과가 실제와 달라진다.
/// 나중에 게임 안 콘솔·개발 빌드 메뉴가 같은 목록을 읽는다(<see cref="CheatRegistry"/>).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class CheatAttribute : Attribute
{
    public CheatAttribute(string category, string label)
    {
        Category = category;
        Label = label;
    }

    public string Category { get; }
    public string Label { get; }

    public int Order { get; set; }

    /// <summary>플레이 중이 아니어도 누를 수 있다. 기본은 플레이 중에만.</summary>
    public bool EditMode { get; set; }

    /// <summary>마우스를 올리면 뜨는 설명.</summary>
    public string Tooltip { get; set; }
}

/// <summary>
/// 치트 창의 묶음 머리에 뜨는 상태 글. <b>string을 돌려주는 인자 없는 정적 메서드</b>에 붙인다. 플레이 중 계속 갱신된다.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class CheatInfoAttribute : Attribute
{
    public CheatInfoAttribute(string category) => Category = category;

    public string Category { get; }
    public int Order { get; set; }
}
