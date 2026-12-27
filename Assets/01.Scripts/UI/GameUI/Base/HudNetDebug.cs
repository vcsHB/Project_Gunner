using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// [개발] 주둔지 협동 시험 판 — 호스트(참가 코드 표시·복사) / 코드 넣고 참가 / 끊기 / 상태 줄.
/// 개발 빌드·에디터에서만 <see cref="GarrisonUILoader"/>가 만든다. F8로 보이기·숨기기(처음엔 숨김).
/// </summary>
public class HudNetDebug : MonoBehaviour
{
    [SerializeField] private GameObject _body;
    [SerializeField] private TextMeshProUGUI _status;
    [SerializeField] private TextMeshProUGUI _code;
    [SerializeField] private TMP_InputField _codeInput;
    [SerializeField] private UnityEngine.UI.Button _hostButton;
    [SerializeField] private UnityEngine.UI.Button _joinButton;
    [SerializeField] private UnityEngine.UI.Button _leaveButton;
    [SerializeField] private UnityEngine.UI.Button _copyButton;

    private bool _blocking;
    private LanguageType _shownLanguage;

    private void Awake()
    {
        if (_hostButton != null) _hostButton.onClick.AddListener(() => _ = NetSession.HostAsync());
        if (_joinButton != null) _joinButton.onClick.AddListener(() => _ = NetSession.JoinAsync(_codeInput != null ? _codeInput.text : null));
        if (_leaveButton != null) _leaveButton.onClick.AddListener(NetSession.Leave);
        if (_copyButton != null) _copyButton.onClick.AddListener(CopyCode);
        if (_codeInput != null)
        {
            // 코드 치는 동안 게임 단축키가 먹지 않게
            _codeInput.onSelect.AddListener(_ => SetBlocking(true));
            _codeInput.onDeselect.AddListener(_ => SetBlocking(false));
        }
        if (_body != null) _body.SetActive(false);
    }

    private void OnEnable()
    {
        NetSession.OnStateChangedEvent += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        NetSession.OnStateChangedEvent -= Refresh;
        SetBlocking(false);
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.f8Key.wasPressedThisFrame && _body != null)
        {
            _body.SetActive(!_body.activeSelf);
            if (!_body.activeSelf) SetBlocking(false);
            Refresh();
        }
        if (Localization.Language != _shownLanguage) Refresh();
    }

    private void Refresh()
    {
        _shownLanguage = Localization.Language;
        NetSessionState state = NetSession.State;

        if (_status != null)
        {
            string head = state switch
            {
                NetSessionState.Host => Localization.Format("net.debug.host", "호스트 · {0}/{1}명", NetSession.PlayerCount, NetSession.MaxPlayers),
                NetSessionState.Client => Localization.Get("net.debug.client", "참가 중"),
                NetSessionState.Connecting => Localization.Get("net.debug.connecting", "연결 중"),
                _ => Localization.Get("net.debug.offline", "혼자 하기"),
            };
            _status.text = string.IsNullOrEmpty(NetSession.Status) || state == NetSessionState.Host ? head : $"{head}\n{NetSession.Status}";
        }

        bool hasCode = !string.IsNullOrEmpty(NetSession.JoinCode);
        if (_code != null)
        {
            _code.text = hasCode ? NetSession.JoinCode : "";
            _code.transform.parent.gameObject.SetActive(hasCode); // 코드 줄(코드 + 복사)
        }

        bool offline = state == NetSessionState.Offline;
        if (_hostButton != null) _hostButton.interactable = offline;
        if (_joinButton != null) _joinButton.interactable = offline;
        if (_codeInput != null) _codeInput.interactable = offline;
        if (_leaveButton != null) _leaveButton.interactable = !offline;
    }

    private void CopyCode()
    {
        if (string.IsNullOrEmpty(NetSession.JoinCode)) return;
        GUIUtility.systemCopyBuffer = NetSession.JoinCode;
        Toast.Show(Localization.Get("net.debug.copied", "참가 코드 복사함"));
    }

    private void SetBlocking(bool on)
    {
        if (on == _blocking) return;
        _blocking = on;
        if (on) UIInputBlocker.Push();
        else UIInputBlocker.Pop();
    }
}
