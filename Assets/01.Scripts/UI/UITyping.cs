using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 글을 쓰는 중인가 — 글자·숫자 키를 단축키·게임 입력으로 쓰지 않는다. 한 곳에서 본다.
/// 고른 UI가 글이 들어가는(<see cref="TMP_InputField.isFocused"/>) 입력 칸이거나 핑 입력 창(<see cref="PopupMapPing.IsTyping"/>)이 떠 있다.
/// <see cref="PlayerPilot"/>가 매 프레임 <see cref="PlayerInput.SetTyping"/>으로 넘기고, 키보드를 직접 읽는 쪽(HudComms 등)은 여기를 본다.
/// </summary>
public static class UITyping
{
    private static GameObject s_lastSelected;
    private static TMP_InputField s_lastField;

    public static bool IsTyping
    {
        get
        {
            if (PopupMapPing.IsTyping) return true;

            EventSystem es = EventSystem.current;
            GameObject selected = es != null ? es.currentSelectedGameObject : null;
            if (selected == null) return false;
            if (selected != s_lastSelected)
            {
                s_lastSelected = selected;
                s_lastField = selected.GetComponent<TMP_InputField>();
            }
            // 창을 닫아도 고른 채로 남을 수 있다 — 글이 들어가는 중일 때만.
            return s_lastField != null && s_lastField.isFocused;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_lastSelected = null;
        s_lastField = null;
    }
}
