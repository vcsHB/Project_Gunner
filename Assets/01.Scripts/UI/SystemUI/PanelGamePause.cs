using UnityEngine;

/// <summary>
/// 일시정지 메뉴. ESC(<see cref="PlayerInput.OnPauseEvent"/>)로 뜬다 — <b>다른 창이 떠 있으면 그 창이 먼저 닫힌다</b>
/// (<see cref="UIPanelBase.TryCloseTop"/>). 자기도 ESC로 닫히는 창이라 한 번 더 누르면 돌아간다.
///
/// 시간은 직접 멈추지 않고 <see cref="GameTime"/>에 요청한다. 싱글에서는 멈추고, 멀티에서는 메뉴만 뜨고 게임은 흐른다.
///
/// 버튼은 임시 UI다. 씬의 Button(UnityEngine.UI)이 아래 public 메서드를 OnClick으로 부른다.
/// </summary>
public class PanelGamePause : UIPanelBase
{
    private PlayerInput _input;

    /// <summary>메뉴가 떠 있는가. 시간이 멈췄는지는 <see cref="GameTime.IsPaused"/>.</summary>
    public static bool IsOpen { get; private set; }

    private void Start()
    {
        _input = PlayerPilot.Local != null ? PlayerPilot.Local.Input : null; // 입력은 조종권의 것 — 갈아타도 그대로다

        if (_input != null)
            _input.OnPauseEvent += HandlePause;
    }

    private void OnDestroy()
    {
        if (_input != null)
            _input.OnPauseEvent -= HandlePause;

        Localization.OnChangedEvent -= RefreshLabels;

        // 떠 있는 채로 파괴되면 아무도 요청을 거두지 않는다.
        IsOpen = false;
        GameTime.ReleasePause(this);
    }

    private void HandlePause()
    {
        // 하던 조작(끌어 고르기 등)이 먼저 — 거뒀으면 창은 그대로.
        if (EscapeInterceptor.TryConsume()) return;

        // 맨 위 창을 닫았으면 거기서 끝. 이 메뉴 자신도 이 경로로 닫힌다.
        if (UIPanelBase.TryCloseTop()) return;

        Show();
    }

    protected override void OnShow()
    {
        IsOpen = true;
        GameTime.RequestPause(this);
        // 습격 중엔 저장하지 않는다(SaveGarrison) — 나가면 진행을 잃으니 버튼을 감춘다
        // 맵 에디터 시험 출격 — "에디터로"만. 새 게임·안내는 저장 판의 것이라 감춘다.
        bool test = SortieMap.IsTest;
        if (_buttonTitle != null) _buttonTitle.gameObject.SetActive(test || CanGoToTitle);
        if (_buttonNewGame != null) _buttonNewGame.gameObject.SetActive(!test);
        if (_buttonTutorial != null) _buttonTutorial.gameObject.SetActive(!test && TutorialDirector.HasUnfinished);
        RenderTitle();
        RenderTutorial();
    }

    protected override void OnHide()
    {
        _newGameArmedUntil = -1f;
        RenderNewGame(false);
        IsOpen = false;
        GameTime.ReleasePause(this);
    }

    /// <summary>버튼: 계속하기.</summary>
    public void OnClickResume() => Hide();

    #region 새 게임

    [Tooltip("새 게임 버튼. 비우면 종료 버튼(OnClick = OnClickQuit)을 복제해 그 위에 만든다.")]
    [SerializeField] private UnityEngine.UI.Button _buttonNewGame;

    private const float NewGameConfirmSeconds = 3f;
    private float _newGameArmedUntil = -1f;
    private TMPro.TextMeshProUGUI _newGameLabel;

    protected override void Awake()
    {
        base.Awake();
        EnsureNewGameButton();
        EnsureTitleButton();
        EnsureTutorialButton();
        Localization.OnChangedEvent += RefreshLabels; // 복제한 버튼은 LocalizedText를 뗐다 — 글은 여기서
    }

    private void RefreshLabels()
    {
        RenderNewGame(_newGameArmedUntil > 0f);
        RenderTitle();
        RenderTutorial();
    }

    private void EnsureNewGameButton()
    {
        if (_buttonNewGame == null) _buttonNewGame = CloneQuitButton("ButtonNewGame");
        if (_buttonNewGame == null) return;

        _buttonNewGame.onClick.AddListener(OnClickNewGame);
        _newGameLabel = _buttonNewGame.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
        RenderNewGame(false);
    }

    // 프리팹에 버튼이 없으면 종료 버튼을 복제한다 — 같은 모양·같은 목록, 종료 바로 위(먼저 만든 복제는 그 위).
    // 레이아웃이 없으면 같은 순서를 좌표로 — 새 복제가 종료 바로 위 칸, 먼저 만든 복제는 한 칸씩 올린다.
    private UnityEngine.UI.Button CloneQuitButton(string name)
    {
        UnityEngine.UI.Button quit = null;
        foreach (UnityEngine.UI.Button b in GetComponentsInChildren<UnityEngine.UI.Button>(true))
        {
            for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++)
                if (b.onClick.GetPersistentMethodName(i) == nameof(OnClickQuit)) { quit = b; break; }
            if (quit != null) break;
        }

        if (quit == null) return null;

        UnityEngine.UI.Button clone = Instantiate(quit, quit.transform.parent);
        clone.name = name;
        clone.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
        clone.transform.SetSiblingIndex(quit.transform.GetSiblingIndex());

        // 복제한 글이 언어가 바뀔 때 "종료"로 되돌아가지 않게.
        foreach (LocalizedText localized in clone.GetComponentsInChildren<LocalizedText>(true)) Destroy(localized);

        if (quit.transform.parent.GetComponent<UnityEngine.UI.LayoutGroup>() == null)
        {
            RectTransform rt = (RectTransform)clone.transform;
            Vector2 step = new(0f, rt.rect.height + 12f);
            for (int i = 0; i < _clonedButtons.Count; i++) _clonedButtons[i].anchoredPosition += step;
            rt.anchoredPosition = ((RectTransform)quit.transform).anchoredPosition + step;
            _clonedButtons.Add(rt);
        }

        return clone;
    }

    private readonly System.Collections.Generic.List<RectTransform> _clonedButtons = new();

    private void Update()
    {
        if (_newGameArmedUntil > 0f && Time.unscaledTime > _newGameArmedUntil)
        {
            _newGameArmedUntil = -1f;
            RenderNewGame(false);
        }
    }

    /// <summary>버튼: 새 게임 — 한 번 누르면 확인 문구로 바뀌고, <see cref="NewGameConfirmSeconds"/>초 안에 다시 누르면 실행(<see cref="SaveSystem.NewGame"/>).</summary>
    public void OnClickNewGame()
    {
        if (_newGameArmedUntil < 0f)
        {
            _newGameArmedUntil = Time.unscaledTime + NewGameConfirmSeconds;
            RenderNewGame(true);
            return;
        }

        _newGameArmedUntil = -1f;
        RenderNewGame(false);
        Hide();
        SaveSystem.NewGame();
    }

    private void RenderNewGame(bool armed)
    {
        if (_newGameLabel == null) return;

        _newGameLabel.text = armed
            ? Localization.Get("ui.pause.newGameConfirm", "다시 누르면 지금 기지를 지우고 새로 시작합니다")
            : Localization.Get("ui.pause.newGame", "새 게임");
    }

    #endregion

    #region 타이틀로

    private UnityEngine.UI.Button _buttonTitle;

    // 종료 바로 위(새 게임과 종료 사이). 주둔지에서만 보인다 — 필드에서 나가면 출격을 버리는 것이라 막는다.
    private void EnsureTitleButton()
    {
        _buttonTitle = CloneQuitButton("ButtonTitle");
        if (_buttonTitle == null) return;

        _buttonTitle.onClick.AddListener(OnClickTitle);
        _titleLabel = _buttonTitle.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
        RenderTitle();
    }

    private TMPro.TextMeshProUGUI _titleLabel;

    private void RenderTitle()
    {
        if (_titleLabel == null) return;
        _titleLabel.text = SortieMap.IsTest
            ? Localization.Get("ui.pause.toMapEditor", "에디터로")
            : Localization.Get("ui.pause.toTitle", "타이틀로");
    }

    private static bool CanGoToTitle => SceneFlow.IsInBase && !RaidDirector.IsUnderAttack; // 확보 지역도 — 저장이 탄 기체를 격납고에 적는다

    /// <summary>버튼: 타이틀로 — 저장하고 나간다(<see cref="SceneFlow.GoToTitle"/>). 습격 중엔 감춰져 있다.</summary>
    public void OnClickTitle()
    {
        if (SortieMap.IsTest)
        {
            Hide();
            SceneFlow.ReturnToMapEditor();
            return;
        }

        if (!CanGoToTitle) return;
        if (SceneFlow.IsInCapturedRegion && CombatWindow.IsActive)
        {
            Toast.Warn(string.Format(Localization.Get("ui.pause.inCombat", "교전 중에는 나갈 수 없습니다 — {0}초 뒤에"), CombatWindow.LeftSeconds));
            return;
        }
        Hide();
        SceneFlow.GoToTitle();
    }

    #endregion

    /// <summary>버튼: 게임 종료. 에디터에서는 플레이 모드를 끝낸다.</summary>
    public void OnClickQuit()
    {
        Hide();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => IsOpen = false;

    #region 안내 끄기

    private UnityEngine.UI.Button _buttonTutorial;
    private TMPro.TextMeshProUGUI _tutorialLabel;

    // 안내가 끝나지 않았을 때만 보인다. 끄면 그 단계에서 멈추고, 다시 켜면 거기서부터(TutorialProgress.Disabled — 저장됨).
    private void EnsureTutorialButton()
    {
        _buttonTutorial = CloneQuitButton("ButtonTutorial");
        if (_buttonTutorial == null) return;

        _buttonTutorial.onClick.AddListener(OnClickTutorial);
        _tutorialLabel = _buttonTutorial.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
        _buttonTutorial.gameObject.SetActive(false);
    }

    private void RenderTutorial()
    {
        if (_tutorialLabel == null) return;
        _tutorialLabel.text = TutorialDirector.IsDisabled
            ? Localization.Get("ui.pause.tutOn", "안내 켜기")
            : Localization.Get("ui.pause.tutOff", "안내 끄기");
    }

    /// <summary>버튼: 안내 끄기/켜기(<see cref="TutorialDirector.SetDisabled"/>).</summary>
    public void OnClickTutorial()
    {
        TutorialDirector.SetDisabled(!TutorialDirector.IsDisabled);
        RenderTutorial();
    }

    #endregion
}
