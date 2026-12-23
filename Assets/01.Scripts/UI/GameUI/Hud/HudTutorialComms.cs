using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// 안내 통신 상자 — 왼쪽 아래. 중개인 초상(아트 슬롯 <c>Portrait_Broker</c>) + 이름 + 타자 글 + 목표 줄.
/// 막지 않는다(멈춤·입력 막기 없음). 상자를 누르거나 Enter → <b>글만</b> 넘긴다(타자 끝내기 → 다음 글). 단계는 상태로만 넘어간다(<see cref="TutorialDirector"/>).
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

    [Tooltip("주둔지에서 오른쪽으로 비키는 거리 — 왼쪽 아래는 건설 창(PanelBuild, 폭 560) 자리.")]
    [SerializeField] private float _garrisonOffsetX = 552f;

    private TutorialStepSO _step;
    private int _lineIndex;
    private float _typed;     // 보인 글자 수(소수)
    private int _lineLength;

    private void Awake()
    {
        if (SceneFlow.IsInGarrison) ((RectTransform)transform).anchoredPosition += new Vector2(_garrisonOffsetX, 0f);
        if (_skip != null) _skip.onClick.AddListener(TutorialDirector.Skip);
        Sprite art = ArtSlotTableSO.GetArt(PortraitSlot);
        if (_portrait != null && art != null)
        {
            _portrait.sprite = art;
            _portrait.color = Color.white;
            _portrait.preserveAspect = true;
        }
    }

    private void OnEnable()
    {
        TutorialDirector.OnStepChangedEvent += OnStepChanged;
        Localization.OnChangedEvent += Redraw;
        OnStepChanged();
    }

    private void OnDisable()
    {
        TutorialDirector.OnStepChangedEvent -= OnStepChanged;
        Localization.OnChangedEvent -= Redraw;
    }

    private void OnStepChanged()
    {
        TutorialDirector director = TutorialDirector.Current;
        TutorialStepSO step = director != null ? director.Step : null;
        if (step == _step && step != null) return;

        _step = step;
        _lineIndex = 0;
        _typed = 0f;
        if (_body != null) _body.SetActive(step != null);
        Redraw();
    }

    private void Redraw()
    {
        if (_step == null) return;

        if (_speaker != null) _speaker.text = Localization.Get("tut.speaker", "중개인");

        string[] keys = _step.LineKeys;
        string line = keys != null && _lineIndex < keys.Length ? Localization.Get(keys[_lineIndex], keys[_lineIndex]) : "";
        if (_line != null)
        {
            _line.text = line;
            _line.ForceMeshUpdate();
            _lineLength = _line.textInfo.characterCount;
            _line.maxVisibleCharacters = Mathf.FloorToInt(_typed);
        }

        if (_objective != null)
        {
            bool has = !string.IsNullOrEmpty(_step.ObjectiveKey);
            _objective.gameObject.SetActive(has);
            if (has) _objective.text = "▸ " + Localization.Get(_step.ObjectiveKey, _step.ObjectiveKey);
        }

        if (_skip != null)
        {
            TutorialDirector director = TutorialDirector.Current;
            _skip.gameObject.SetActive(director != null && director.StepIndex == 0);
        }
        if (_skipLabel != null) _skipLabel.text = Localization.Get("tut.skip", "건너뛰기");
    }

    private void Update()
    {
        if (_step == null || _line == null) return;

        if (_typed < _lineLength)
        {
            _typed = Mathf.Min(_lineLength, _typed + CharsPerSecond * Time.unscaledDeltaTime);
            _line.maxVisibleCharacters = Mathf.FloorToInt(_typed);
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)) AdvanceText();
    }

    /// <summary>글만 넘긴다 — 타자 중이면 끝까지 보이고, 다 보였으면 다음 글(마지막 글이면 그대로).</summary>
    public void AdvanceText()
    {
        if (_step == null) return;

        if (_typed < _lineLength)
        {
            _typed = _lineLength;
            if (_line != null) _line.maxVisibleCharacters = _lineLength;
            return;
        }

        string[] keys = _step.LineKeys;
        if (keys == null || _lineIndex + 1 >= keys.Length) return;
        _lineIndex++;
        _typed = 0f;
        Redraw();
    }

    public void OnPointerClick(PointerEventData eventData) => AdvanceText();
}
