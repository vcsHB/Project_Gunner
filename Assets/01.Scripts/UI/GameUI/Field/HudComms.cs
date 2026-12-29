using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 기지 통신 창 — 필드 왼쪽 아래. C로 펴고 접는다(게임은 안 멈춘다). 편 동안 사격 입력만 막는다(이동은 된다 — 창을 누르다 쏘지 않게).
/// 줄 = 이번 출격에 실은 지원(<see cref="PlayerProfile.SupportLoaded"/>). 누르거나 숫자키 → <see cref="SupportCaller.Request"/>.
/// 포격은 부르면 창을 접고 조준으로 넘어간다. <see cref="GarrisonUILoader"/>가 필드에서 만든다.
/// 하이브 경계가 오르면 머리 줄 위에 기지 통신 한 줄을 잠깐 띄운다(<see cref="HiveAlert.OnStepRaisedEvent"/>).
/// </summary>
public class HudComms : MonoBehaviour
{
    [SerializeField] private GameObject _body;
    [SerializeField] private TextMeshProUGUI _header;
    [SerializeField] private RectTransform _rowRoot;
    [SerializeField] private UnityEngine.UI.Button _rowTemplate;

    private readonly List<UnityEngine.UI.Button> _rows = new();
    private readonly List<TextMeshProUGUI> _rowTexts = new();
    private bool _open;

    [Tooltip("하이브 경계 통신 줄을 띄워 두는 시간(초, unscaled).")]
    [SerializeField, Min(0f)] private float _noticeSeconds = 8f;

    private string _notice;
    private float _noticeUntil;

    /// <summary>지금 띄운 통신 줄(없으면 null, 확인용).</summary>
    public string Notice => Time.unscaledTime < _noticeUntil ? _notice : null;

    private void Awake()
    {
        if (_rowTemplate != null) _rowTemplate.gameObject.SetActive(false);
        SetOpen(false);
    }

    private void Start() => Refresh();

    private void OnEnable()
    {
        SupportCaller.OnChangedEvent += Refresh;
        HiveAlert.OnStepRaisedEvent += ShowAlert;
        HiveAlert.OnNoticeEvent += ShowNotice;
    }

    private void OnDisable()
    {
        SupportCaller.OnChangedEvent -= Refresh;
        HiveAlert.OnStepRaisedEvent -= ShowAlert;
        HiveAlert.OnNoticeEvent -= ShowNotice;
        if (_open) UIInputBlocker.Pop();
        _open = false;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (_notice != null && Time.unscaledTime >= _noticeUntil) { _notice = null; Refresh(); }
        if (UITyping.IsTyping) return; // 핑 글 등 — C·숫자를 단축키로 쓰지 않는다
        if (keyboard.cKey.wasPressedThisFrame) SetOpen(!_open);
        if (!_open) return;

        if (keyboard.escapeKey.wasPressedThisFrame) { SetOpen(false); return; }
        if (keyboard.digit1Key.wasPressedThisFrame) Call(0);
        else if (keyboard.digit2Key.wasPressedThisFrame) Call(1);
    }

    private void SetOpen(bool open)
    {
        if (open && SupportCaller.Current != null && SupportCaller.Current.Targeting >= 0) return;
        if (open != _open)
        {
            if (open) UIInputBlocker.Push();
            else UIInputBlocker.Pop();
        }

        _open = open;
        if (_body != null) _body.SetActive(open);
        Refresh();
    }

    private void ShowAlert(int step)
    {
        HiveAlert alert = HiveAlert.Current;
        bool threatRose = alert != null && alert.Threat > alert.ThreatBeforeStep; // 상한에 걸려 안 오른 단계는 위협을 말하지 않는다
        _notice = threatRose
            ? Localization.Format("ui.hive.commsThreat", "[기지] 하이브 경계 {0}단계 — 증원 접근, 위협 {1}", step, alert.Threat)
            : Localization.Format("ui.hive.comms", "[기지] 하이브 경계 {0}단계 — 증원 접근", step);
        _noticeUntil = Time.unscaledTime + _noticeSeconds;
        Refresh();
    }

    // 탈출구 닫힘·보스 투하·제한 시간 — 하이브 경계가 직접 만든 한 줄.
    private void ShowNotice(string line)
    {
        if (string.IsNullOrEmpty(line)) return;
        _notice = line;
        _noticeUntil = Time.unscaledTime + _noticeSeconds;
        Refresh();
    }

    private void Call(int index)
    {
        SupportCaller caller = SupportCaller.Current;
        if (caller == null) return;

        PlayerProfile profile = SupportCaller.Profile;
        bool targets = profile != null && index < profile.SupportLoaded.Count
            && SupportService.Find(profile.SupportLoaded[index].type) is SupportDataSO d && d.NeedsTarget;

        // 조준은 창을 닫은 뒤에 — 창의 입력 막기와 조준의 막기가 겹치지 않게 먼저 닫는다.
        if (targets && caller.BlockReason(index) == null) SetOpen(false);
        caller.Request(index);
        Refresh();
    }

    private void Refresh()
    {
        UIPaletteSO palette = UIPaletteSO.Current;
        PlayerProfile profile = SupportCaller.Profile;
        int count = profile != null ? profile.SupportLoaded.Count : 0;

        if (_header != null)
        {
            _header.text = _open
                ? Localization.Get("ui.comms.title", "기지 통신")
                : Localization.Format("ui.comms.closed", "[C] 기지 통신 · 지원 {0}", Remaining(profile));
            string notice = Notice;
            if (notice != null) _header.text = $"<color=#{ColorUtility.ToHtmlStringRGB(palette.bad)}>{notice}</color>\n{_header.text}";
        }

        if (!_open || _rowTemplate == null) return;

        while (_rows.Count < Mathf.Max(count, 1))
        {
            UnityEngine.UI.Button row = Instantiate(_rowTemplate, _rowRoot);
            int index = _rows.Count;
            row.onClick.AddListener(() => Call(index));
            _rows.Add(row);
            _rowTexts.Add(row.GetComponentInChildren<TextMeshProUGUI>(true));
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            bool show = i < Mathf.Max(count, 1);
            _rows[i].gameObject.SetActive(show);
            if (!show) continue;

            TextMeshProUGUI text = _rowTexts[i];
            if (count == 0)
            {
                _rows[i].interactable = false;
                text.text = Localization.Get("ui.comms.empty", "실은 지원 없음 — 행성 지도 \"지원\" 탭에서 담는다");
                text.color = palette.textDim;
                continue;
            }

            SupportCharge charge = profile.SupportLoaded[i];
            SupportDataSO data = SupportService.Find(charge.type);
            string name = data != null ? data.DisplayName : "?";
            _rows[i].interactable = !charge.used;
            text.text = charge.used
                ? $"{i + 1}. {name} — {Localization.Get("ui.comms.used", "사용함")}"
                : $"{i + 1}. {name}";
            text.color = charge.used ? palette.textDim : palette.text;
        }
    }

    private static int Remaining(PlayerProfile profile)
    {
        if (profile == null) return 0;
        int n = 0;
        for (int i = 0; i < profile.SupportLoaded.Count; i++)
            if (!profile.SupportLoaded[i].used) n++;
        return n;
    }
}
