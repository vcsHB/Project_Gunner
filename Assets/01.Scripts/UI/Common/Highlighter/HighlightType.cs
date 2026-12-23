using System;

/// <summary>
/// 강조의 종류. <b>비트 플래그</b>다 — 표시 하나(<see cref="HighlighterBase"/>)가 여러 종류를 함께 볼 수 있다(탭 배지 = 퀘스트 | 새 아이템).
///
/// 값은 재사용하지 않고 뒤에만 붙인다(RULES — 식별자). 0(None)은 "아무것도 아님".
/// </summary>
[Flags]
public enum HighlightType
{
    None = 0,

    /// <summary>받을 수 있거나 진행이 바뀐 퀘스트.</summary>
    Quest = 1 << 0,

    /// <summary>새로 얻은 아이템. 탈출하고 들고 나온 것. 커서를 올리면 사라진다.</summary>
    NewItem = 1 << 1,

    /// <summary>안내가 가리키는 곳(<see cref="TutorialMarker"/>). 키 = <see cref="HighlightKey.Of"/>(<see cref="TutorialMarker.HighlightBand"/>, 대상).</summary>
    Tutorial = 1 << 2,
}
