using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 타이틀 화면(<see cref="SceneFlow.TitleScene"/>, 빌드 첫 씬). 이어 하기 · 새 게임 · 설정 · 종료.
///
/// | 버튼 | 하는 일 |
/// |---|---|
/// | 이어 하기 | 저장이 있을 때만 보인다 → <see cref="SaveSystem.Continue"/> |
/// | 새 게임 | 저장이 있으면 확인 상자 → <see cref="BeginNewGame"/>(프롤로그 → 주둔지) |
/// | 맵 에디터 | <see cref="SceneFlow.OpenMapEditor"/> — 판과 상관없음 |
/// | 설정 | 자리만(소리·감도) — 아직 아무것도 바꾸지 않는다 |
/// | 종료 | 에디터에서는 플레이 모드를 끝낸다 |
///
/// 조종권·HUD가 없는 씬이라 <see cref="UIPanelBase"/>를 쓰지 않는다. Esc는 떠 있는 상자(확인·설정)를 닫는다.
/// </summary>
public class PanelTitle : MonoBehaviour
{
#pragma warning disable CS0649
    [Header("메뉴")]
    [SerializeField] private UnityEngine.UI.Button _buttonContinue;
    [SerializeField] private UnityEngine.UI.Button _buttonNewGame;
    [SerializeField] private UnityEngine.UI.Button _buttonSettings;
    [SerializeField] private UnityEngine.UI.Button _buttonMapEditor;
    [SerializeField] private UnityEngine.UI.Button _buttonQuit;

    [Header("새 게임 확인")]
    [SerializeField] private GameObject _confirm;
    [SerializeField] private UnityEngine.UI.Button _buttonConfirmYes;
    [SerializeField] private UnityEngine.UI.Button _buttonConfirmNo;

    [Header("설정")]
    [SerializeField] private GameObject _settings;
    [SerializeField] private UnityEngine.UI.Button _buttonSettingsClose;

    [Header("프롤로그")]
    [Tooltip("새 게임 때만 띄운다. 없으면 바로 주둔지.")]
    [SerializeField] private PanelPrologue _prologue;

    [Header("아래 글")]
    [SerializeField] private TMPro.TextMeshProUGUI _version;
#pragma warning restore CS0649

    private void Awake()
    {
        Bind(_buttonContinue, OnClickContinue);
        Bind(_buttonNewGame, OnClickNewGame);
        Bind(_buttonSettings, () => Open(_settings));
        Bind(_buttonMapEditor, OnClickMapEditor);
        Bind(_buttonQuit, OnClickQuit);
        Bind(_buttonConfirmYes, BeginNewGame);
        Bind(_buttonConfirmNo, CloseBoxes);
        Bind(_buttonSettingsClose, CloseBoxes);

        // 주 버튼은 하나 — 저장이 있으면 이어 하기, 없으면 새 게임.
        bool hasSave = SaveSystem.HasSave;
        if (_buttonContinue != null) _buttonContinue.gameObject.SetActive(hasSave);
        UIButtonStyle newGameStyle = _buttonNewGame != null ? _buttonNewGame.GetComponent<UIButtonStyle>() : null;
        if (newGameStyle != null) newGameStyle.Kind = hasSave ? UIButtonKind.Secondary : UIButtonKind.Primary;
        if (_version != null) _version.text = "v" + Application.version;

        CloseBoxes();
    }

    private static void Bind(UnityEngine.UI.Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null) button.onClick.AddListener(action);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && (_prologue == null || !_prologue.IsPlaying)) CloseBoxes();
    }

    private void OnClickContinue()
    {
        if (SceneFlow.IsLoading) return;
        SaveSystem.Continue();
    }

    private void OnClickNewGame()
    {
        if (SceneFlow.IsLoading) return;

        // 저장이 있으면 지우기 전에 한 번 묻는다. 없으면 바로.
        if (SaveSystem.HasSave) Open(_confirm);
        else BeginNewGame();
    }

    /// <summary>새 게임 — 프롤로그를 띄우고, 끝나거나 건너뛰면 <see cref="SaveSystem.NewGame"/>(저장은 그때 지운다).</summary>
    private void BeginNewGame()
    {
        CloseBoxes();
        if (_prologue != null) _prologue.Play(SaveSystem.NewGame);
        else SaveSystem.NewGame();
    }

    private void OnClickMapEditor()
    {
        if (SceneFlow.IsLoading) return;
        SceneFlow.OpenMapEditor();
    }

    private void OnClickQuit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void Open(GameObject box)
    {
        CloseBoxes();
        if (box == null) return;
        if (box == _confirm) ShowDim(box);
        box.SetActive(true);
    }

    private void CloseBoxes()
    {
        if (_confirm != null) _confirm.SetActive(false);
        if (_settings != null) _settings.SetActive(false);
        if (_dim != null) _dim.SetActive(false);
    }

    // 새 게임 확인 상자 뒤 어둡게 — 뒤 버튼이 비쳐 상자가 묻혔다(다듬기 P-2). 처음 쓸 때 상자 바로 앞 형제로 만든다. 뒤 클릭도 막는다.
    private GameObject _dim;
    private static readonly Color DimColor = new(0f, 0f, 0f, 0.65f);

    private void ShowDim(GameObject box)
    {
        if (_dim == null)
        {
            _dim = new GameObject("ConfirmDim", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            RectTransform rt = (RectTransform)_dim.transform;
            rt.SetParent(box.transform.parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-4000f, -4000f); // 부모가 화면보다 작아도 다 덮게
            rt.offsetMax = new Vector2(4000f, 4000f);
            _dim.GetComponent<UnityEngine.UI.Image>().color = DimColor;
        }
        // 상자 바로 앞 형제로 — 다시 열 때 dim이 이미 앞에 있으면 상자 자리로 옮기면 상자 위로 가 버린다(리뷰 P-2)
        int boxIndex = box.transform.GetSiblingIndex();
        int dimIndex = _dim.transform.GetSiblingIndex();
        _dim.transform.SetSiblingIndex(dimIndex < boxIndex ? boxIndex - 1 : boxIndex);
        _dim.SetActive(true);
    }
}
