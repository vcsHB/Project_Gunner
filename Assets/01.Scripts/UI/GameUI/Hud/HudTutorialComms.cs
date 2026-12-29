using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// 안내 통신 상자 — 왼쪽 아래, 창 위(GameCanvas/PopupGroup). 중개인 초상(아트 슬롯 <c>Portrait_Broker</c>) + 이름 + 타자 글 + 목표 줄.
/// 막지 않는다(멈춤·입력 막기 없음). 상자를 누르거나 Enter → <b>글만</b> 넘긴다(타자 끝내기 → 다음 글). 단계는 상태로만 넘어간다(<see cref="TutorialDirector"/>).
/// 마지막 글에서 한 번 더 넘기면 <see cref="TutorialDirector.Acknowledge"/> — 정보만 주는 단계(<see cref="TutorialCondAcknowledged"/> 조건)만 그걸로 끝난다.
/// 첫 단계에만 "건너뛰기"(<see cref="TutorialDirector.Skip"/>). <see cref="GarrisonUILoader"/>가 두 씬에서 만든다.
/// </summary>
public class HudTutorialComms : MonoBehaviour, IPointerClickHandler
{
    public const string PortraitSlot = "Portrait_Broker";
    private const float CharsPerSecond = 40f;

    [SerializeField] private GameObject _body;
    [SerializeField] private UnityEngine.UI.Image _portrait;
    [SerializeField] private TextMeshProUGUI _speaker;
    [SerializeField] private TextMeshProUGUI _line;
    [SerializeField] private TextMeshProUGUI _objective;
    [SerializeField] private UnityEngine.UI.Button _skip;
    [SerializeField] private TextMeshProUGUI _skipLabel;

    [Tooltip("주둔지 건설 모드에서 오른쪽으로 비키는 거리 — 왼쪽 아래는 건설 창(PanelBuild, 폭 560) 자리. 건설 모드가 아니면(탑승·지휘) 제자리 — 가운데 아래 기체 HUD를 안 가린다.")]
    [SerializeField] private float _garrisonOffsetX = 552f;

    [Tooltip("첫 습격 단계(StartsFirstRaid)에서 다음 글로 저절로 넘어가기 전 지금 글을 최소 보여 주는 시간(초, unscaled).")]
    [SerializeField, Min(0f)] private float _autoAdvanceHold = 4f;

    [Tooltip("중개인 한 줄(Remark)을 다 찍은 뒤 띄워 두는 시간(초, unscaled). 누르면 바로 닫힌다.")]
    [SerializeField, Min(0f)] private float _remarkHold = 10f;

    // 중개인 한 줄 — 튜토리얼 단계와 따로, 잠깐 상자를 빌려 쓴다(귀환 요약 등). 화면 상태라 로컬.
    private static string s_remark;
    private static System.Action s_remarkShown;
    private static event System.Action OnRemarkEvent;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { s_remark = null; s_remarkShown = null; OnRemarkEvent = null; }

    /// <summary>중개인 한 줄을 띄운다 — 단계 글보다 앞, 다 읽고 <see cref="_remarkHold"/>초 또는 누르면 단계 글로 돌아간다.
    /// <paramref name="onShown"/> = 상자가 실제로 그 줄을 띄울 때 한 번(상자가 꺼져 있으면 켜질 때). 그 전에 다른 줄이 덮으면 안 불린다.</summary>
    public static void Remark(string line, System.Action onShown = null)
    {
        if (string.IsNullOrEmpty(line)) return;
        s_remark = line;
        s_remarkShown = onShown;
        OnRemarkEvent?.Invoke();
    }

    /// <summary>지금 띄운 중개인 한 줄(없으면 null, 확인용).</summary>
    public static string CurrentRemark => s_remark;

    private bool _showingRemark;
    private TutorialStepSO _step;
    private int _lineIndex;
    private float _typed;     // 보인 글자 수(소수)
    private int _lineLength;
    private float _lineStartedAt;
    private Vector2 _basePos;
    private bool _offset;

    // 상자 안의 클릭 받는 그림(건너뛰기 버튼 빼고) — 넘길 글이 없으면 끈다(주둔지 월드 클릭을 먹지 않게).
    private UnityEngine.UI.Graphic[] _clickTargets;
    private bool _clickable = true;

    // PopupGroup(전체 창 위)에 있어 아이템 팝업·메뉴·파괴 화면까지 덮는다 → 그것들이 떠 있는 동안 숨고 클릭도 안 받는다(리뷰 P-2).
    private CanvasGroup _group;
    private bool _covered;

    private void Awake()
    {
        if (_body != null)
        {
            System.Collections.Generic.List<UnityEngine.UI.Graphic> found = new();
            foreach (UnityEngine.UI.Graphic g in _body.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                if (g.raycastTarget && (_skip == null || !g.transform.IsChildOf(_skip.transform))) found.Add(g);
            _clickTargets = found.ToArray();
        }

        _basePos = ((RectTransform)transform).anchoredPosition;
        _group = GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        if (_skip != null) _skip.onClick.AddListener(TutorialDirector.Skip);
        Sprite art = ArtSlotTableSO.GetArt(PortraitSlot);
        if (_portrait != null && art != null)
        {
            _portrait.sprite = art;
            _portrait.color = Color.white;
            _portrait.preserveAspect = true;
        }
        // 그림이 아직 없으면 빈 네모를 보이지 않는다 — 초상 자리를 끄고 글을 왼쪽으로 당긴다.
        else if (_portrait != null) HidePortrait();
    }

    private void HidePortrait()
    {
        var pr = _portrait.rectTransform;
        float shift = pr.rect.width + 8f;
        _portrait.gameObject.SetActive(false);
        foreach (var t in new Component[] { _speaker, _line, _objective })
        {
            if (t == null) continue;
            var r = (RectTransform)t.transform;
            if (r.parent != pr.parent) continue;
            r.offsetMin = new Vector2(r.offsetMin.x - shift, r.offsetMin.y);
            if (r.anchorMin.x == r.anchorMax.x) r.offsetMax = new Vector2(r.offsetMax.x - shift, r.offsetMax.y);
        }
    }

    private void OnEnable()
    {
        TutorialDirector.OnStepChangedEvent += OnStepChanged;
        Localization.OnChangedEvent += Redraw;
        OnRemarkEvent += BeginRemark;
        if (s_remark != null) BeginRemark();
        else OnStepChanged();
    }

    private void OnDisable()
    {
        TutorialDirector.OnStepChangedEvent -= OnStepChanged;
        Localization.OnChangedEvent -= Redraw;
        OnRemarkEvent -= BeginRemark;
    }

    private void BeginRemark()
    {
        System.Action shown = s_remarkShown;
        s_remarkShown = null;
        shown?.Invoke();
        _showingRemark = true;
        ResetTyping();
        if (_body != null) _body.SetActive(true);
        Redraw();
    }

    private void EndRemark()
    {
        s_remark = null;
        _showingRemark = false;
        _step = null; // 단계 글을 처음부터 다시
        OnStepChanged();
    }

    private void ResetTyping()
    {
        _lineIndex = 0;
        _typed = 0f;
        _lineStartedAt = Time.unscaledTime;
    }

    private void OnStepChanged()
    {
        TutorialDirector director = TutorialDirector.Current;
        TutorialStepSO step = director != null ? director.Step : null;
        if (step == _step && step != null) return;

        _step = step;
        if (_showingRemark) return; // 한 줄이 끝나면 새 단계로
        ResetTyping();
        if (_body != null) _body.SetActive(step != null);
        Redraw();
    }

    private void Redraw()
    {
        if (_step == null && !_showingRemark) return;

        if (_speaker != null) _speaker.text = Localization.Get("tut.speaker", "중개인");

        string[] keys = _showingRemark ? null : _step.LineKeys;
        string line = _showingRemark ? s_remark ?? ""
            : keys != null && _lineIndex < keys.Length ? Localization.Get(keys[_lineIndex], keys[_lineIndex]) : "";
        if (_line != null)
        {
            _line.text = line;
            _line.ForceMeshUpdate();
            _lineLength = _line.textInfo.characterCount;
            _line.maxVisibleCharacters = Mathf.FloorToInt(_typed);
        }

        if (_objective != null)
        {
            bool has = !_showingRemark && !string.IsNullOrEmpty(_step.ObjectiveKey);
            _objective.gameObject.SetActive(has);
            if (has) _objective.text = "> " + Localization.Get(_step.ObjectiveKey, _step.ObjectiveKey);
        }

        if (_skip != null)
        {
            TutorialDirector director = TutorialDirector.Current;
            _skip.gameObject.SetActive(!_showingRemark && director != null && director.IsFirstStep);
        }
        if (_skipLabel != null) _skipLabel.text = Localization.Get("tut.skip", "건너뛰기");
    }

    private void Update()
    {
        UpdatePosition();
        UpdateCovered();
        if ((_step == null && !_showingRemark) || _line == null) return;

        // 덮인 동안(결과 화면 등)은 타자도 시간도 멈춘다 — 닫히고 나서 읽히게.
        if (_covered) { _lineStartedAt += Time.unscaledDeltaTime; return; }

        if (_typed < _lineLength)
        {
            _typed = Mathf.Min(_lineLength, _typed + CharsPerSecond * Time.unscaledDeltaTime);
            _line.maxVisibleCharacters = Mathf.FloorToInt(_typed);
            if (_showingRemark) _lineStartedAt = Time.unscaledTime;
        }

        if (_showingRemark)
        {
            SetClickable(true);
            if (_typed >= _lineLength && Time.unscaledTime - _lineStartedAt >= _remarkHold) EndRemark();
            else if (EnterPressed()) AdvanceText();
            return;
        }

        AutoAdvanceForRaid();

        TutorialDirector director = TutorialDirector.Current;
        SetClickable(HasMoreText || (director != null && director.AwaitingAcknowledge));

        // Enter — UI 골라진 것(버튼·입력 칸 등 Selectable)이 있으면 그쪽 Submit 것. 클릭한 버튼은 골라진 채 남아 Enter가 그 버튼을 다시 누르므로 겹치지 않게 비켜 준다.
        if (EnterPressed()) AdvanceText();
    }

    private bool EnterPressed()
    {
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            && !PanelGamePause.IsOpen && !_covered && !UiOwnsSubmit();
    }

    /// <summary>주둔지 건설 모드(왼쪽 아래 건설 창)일 때만 오른쪽으로 비킨다.</summary>
    private void UpdatePosition()
    {
        BuildPlacementController build = SceneFlow.IsInGarrison ? BuildPlacementController.Current : null;
        bool offset = build != null && build.IsActive;
        if (offset == _offset) return;
        _offset = offset;
        ((RectTransform)transform).anchoredPosition = _basePos + new Vector2(offset ? _garrisonOffsetX : 0f, 0f);
    }

    /// <summary>위에 떠야 할 것(아이템 메뉴·정보·나누기, 파괴 화면, 결과 화면)이 있으면 숨고 클릭을 안 받는다.</summary>
    private void UpdateCovered()
    {
        bool covered = PopupItemContext.IsOpen
            || (PopupItemInformation.HasInstance && PopupItemInformation.Instance.IsShown)
            || (PopupItemSplit.Instance != null && PopupItemSplit.Instance.IsShown)
            || PanelDeathScreen.IsShown
            || PanelRunResult.IsOpen; // 결과 화면은 화면 전체 — 닫기 안내(아래 가운데)를 가렸다
        if (covered == _covered) return;
        _covered = covered;
        _group.alpha = covered ? 0f : 1f;
        _group.blocksRaycasts = !covered;
    }

    /// <summary>
    /// 첫 습격 단계 — 글 1(조작) → 예고가 시작되면 글 2 → 적이 오면 글 3. 지금 글이 다 찍히고 <see cref="_autoAdvanceHold"/>초 지나야 넘긴다.
    /// </summary>
    private void AutoAdvanceForRaid()
    {
        if (!_step.StartsFirstRaid || RaidDirector.Current == null) return;
        string[] keys = _step.LineKeys;
        if (keys == null) return;

        RaidPhase phase = RaidDirector.Current.Phase;
        int want = phase == RaidPhase.Active ? 2 : phase == RaidPhase.Warning ? 1 : 0;
        want = Mathf.Min(want, keys.Length - 1);
        if (_lineIndex >= want || _typed < _lineLength || Time.unscaledTime - _lineStartedAt < _autoAdvanceHold) return;

        _lineIndex++;
        _typed = 0f;
        _lineStartedAt = Time.unscaledTime;
        Redraw();
    }

    /// <summary>켜진 Selectable이 골라져 있다 — Enter = 그것의 Submit.</summary>
    private static bool UiOwnsSubmit()
    {
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (selected == null || !selected.activeInHierarchy) return false;
        UnityEngine.UI.Selectable selectable = selected.GetComponent<UnityEngine.UI.Selectable>();
        return selectable != null && selectable.IsInteractable();
    }

    /// <summary>넘길 것이 남았다 — 타자 중이거나 다음 글이 있다.</summary>
    private bool HasMoreText
    {
        get
        {
            if (_step == null) return false;
            if (_typed < _lineLength) return true;
            string[] keys = _step.LineKeys;
            return keys != null && _lineIndex + 1 < keys.Length;
        }
    }

    private void SetClickable(bool on)
    {
        if (_clickable == on || _clickTargets == null) return;
        _clickable = on;
        for (int i = 0; i < _clickTargets.Length; i++)
            if (_clickTargets[i] != null) _clickTargets[i].raycastTarget = on;
    }

    /// <summary>글만 넘긴다 — 타자 중이면 끝까지 보이고, 다 보였으면 다음 글(마지막 글이면 그대로).</summary>
    public void AdvanceText()
    {
        if (_step == null && !_showingRemark) return;

        if (_typed < _lineLength)
        {
            _typed = _lineLength;
            if (_line != null) _line.maxVisibleCharacters = _lineLength;
            return;
        }
        if (_showingRemark) { EndRemark(); return; }

        string[] keys = _step.LineKeys;
        if (keys == null || _lineIndex + 1 >= keys.Length)
        {
            // 마지막 글까지 봤다 — 정보만 주는 단계(Acknowledged 조건)는 이걸로 넘어간다. 다른 단계엔 영향 없음.
            TutorialDirector.Acknowledge();
            return;
        }
        _lineIndex++;
        _typed = 0f;
        _lineStartedAt = Time.unscaledTime;
        Redraw();
    }

    public void OnPointerClick(PointerEventData eventData) => AdvanceText();
}
