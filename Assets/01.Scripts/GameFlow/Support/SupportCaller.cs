using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 필드에서 지원을 부르는 곳 — IngameScene에 하나(FieldMap 오브젝트). 실은 것은 로컬 조종권의 <see cref="PlayerProfile.SupportLoaded"/>.
///
/// | 종류 | 부르면 |
/// |---|---|
/// | 보급 투하 | 기체 곁에 <see cref="SupplyCrate"/> — 지연 뒤 착지, E로 열면 수리·연료·전력 |
/// | 지원 포격 | 조준 상태 — 좌클릭 = 지점(<see cref="SupportStrike"/>), 우클릭·Esc = 취소. 조준 중에는 사격 입력을 막는다 |
///
/// 창(<see cref="HudComms"/>)은 이걸 부르기만 한다.
/// </summary>
public class SupportCaller : MonoBehaviour
{
    public static SupportCaller Current { get; private set; }

    /// <summary>실은 것이 바뀌었다(썼다·조준 시작·끝).</summary>
    public static event Action OnChangedEvent;

    [SerializeField] private SupplyCrate _cratePrefab;
    [SerializeField] private SupportStrike _strikePrefab;

    [Tooltip("보급 상자가 기체에서 떨어지는 거리.")]
    [SerializeField, Min(0f)] private float _crateOffset = 2f;

    private int _targeting = -1;

    /// <summary>조준 중인 실은 칸. -1 = 아님.</summary>
    public int Targeting => _targeting;

    public static PlayerProfile Profile => PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Current = null;
        OnChangedEvent = null;
    }

    private void Awake() => Current = this;

    private void OnDestroy()
    {
        EndTargeting();
        if (Current == this) Current = null;
    }

    /// <summary>못 부르는 까닭. 부를 수 있으면 null.</summary>
    public string BlockReason(int index)
    {
        PlayerProfile profile = Profile;
        if (profile == null || index < 0 || index >= profile.SupportLoaded.Count) return Localization.Get("support.none", "실은 지원이 없습니다");
        if (profile.SupportLoaded[index].used) return Localization.Get("support.used", "이미 썼습니다");

        Player mecha = PlayerPilot.LocalMecha;
        if (mecha == null || mecha.IsDead) return Localization.Get("support.noMecha", "기체가 없습니다");
        if (_targeting >= 0) return Localization.Get("support.targeting", "지점을 고르는 중");
        return null;
    }

    public bool Request(int index)
    {
        string reason = BlockReason(index);
        if (reason != null)
        {
            Toast.Warn(reason);
            return false;
        }

        SupportCharge charge = Profile.SupportLoaded[index];
        SupportDataSO data = SupportService.Find(charge.type);
        if (data == null) return false;

        if (data.NeedsTarget)
        {
            _targeting = index;
            UIInputBlocker.Push();
            Toast.Show(Localization.Get("support.pick", "좌클릭: 포격 지점 · 우클릭: 취소"));
            OnChangedEvent?.Invoke();
            return true;
        }

        Vector2 at = (Vector2)PlayerPilot.LocalMecha.transform.position + Vector2.up * _crateOffset;
        Dispatch(index, data, at);
        return true;
    }

    private void Update()
    {
        if (_targeting < 0) return;

        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;
        bool cancel = (mouse != null && mouse.rightButton.wasPressedThisFrame) || (keyboard != null && keyboard.escapeKey.wasPressedThisFrame);
        if (cancel || PlayerPilot.LocalMecha == null || PlayerPilot.LocalMecha.IsDead)
        {
            EndTargeting();
            OnChangedEvent?.Invoke();
            return;
        }

        if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        Vector2 at = cam.ScreenToWorldPoint(mouse.position.ReadValue());
        int index = _targeting;
        EndTargeting();

        SupportDataSO data = SupportService.Find(Profile.SupportLoaded[index].type);
        if (data != null) Dispatch(index, data, at);
    }

    private void EndTargeting()
    {
        if (_targeting < 0) return;
        _targeting = -1;
        UIInputBlocker.Pop();
    }

    private void Dispatch(int index, SupportDataSO data, Vector2 at)
    {
        Profile.SupportLoaded[index].used = true;

        if (data.Type == SupportType.SupplyDrop && _cratePrefab != null)
            Instantiate(_cratePrefab, at, Quaternion.identity).Drop(data);
        else if (data.Type == SupportType.Artillery && _strikePrefab != null)
            Instantiate(_strikePrefab, at, Quaternion.identity).Run(data);

        Toast.Show(Localization.Format("support.called", "{0} — {1}초 뒤 도착", data.DisplayName, Mathf.CeilToInt(data.Delay)));
        OnChangedEvent?.Invoke();
    }
}
