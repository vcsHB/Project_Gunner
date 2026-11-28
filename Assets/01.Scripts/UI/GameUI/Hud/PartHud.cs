using UnityEngine;

/// <summary>
/// 게임 중 상시 떠 있는 HUD. 플레이어를 찾아 조각들에게 나눠준다.
///
/// 무장 표시이 <b>둘</b>인 이유는 좌우 무장이 동시에 활성이기 때문이다.
/// 각 표시이 어느 팔을 보는지는 표시 자신(<see cref="WeaponPartBase"/>)이 들고 간다 —
/// 여기서 짝지어주면 인스펙터의 슬롯 설정과 배열 순서가 어긋날 수 있다.
/// </summary>
public class PartHud : MonoBehaviour
{
    [SerializeField] private PartPlayerStatus _partPlayerStatus;

    [Tooltip("팔마다 하나씩. 보는 팔은 각 표시의 Slot이 정한다.")]
    [SerializeField] private PartEquipmentStatus[] _armStatus;

    public Player Player { get; private set; }

    private CanvasGroup _group;

    // Awake가 아니라 Start에서 붙인다. Agent의 컴포넌트 초기화가 Awake에서 끝나기 때문이다.
    private void Start()
    {
        if (Player == null)
            Bind(PlayerPilot.LocalMecha);

        // 갈아타면 다시 붙는다. 내렸으면(null) 조각들도 떨어진다.
        PlayerPilot.OnLocalMechaChangedEvent += Bind;
    }

    private void OnDestroy() => PlayerPilot.OnLocalMechaChangedEvent -= Bind;

    public void Bind(Player player)
    {
        Player = player;

        // 탄 기체가 없으면(조립 전) HUD를 숨긴다 — 빈 게이지가 기본값을 보여 준다.
        if (_group == null) _group = GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        _group.alpha = player != null ? 1f : 0f;

        if (_partPlayerStatus != null)
            _partPlayerStatus.Bind(player);

        if (_armStatus == null) return;

        for (int i = 0; i < _armStatus.Length; i++)
        {
            if (_armStatus[i] != null)
                _armStatus[i].Bind(player);
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// 두 표시이 같은 팔을 보고 있으면 한쪽 무기가 HUD에 아예 안 나타난다.
    /// 실행해 보기 전에는 "표시이 둘인데 똑같다"로만 보여서 원인을 찾기 어렵다.
    /// </summary>
    private void OnValidate()
    {
        if (_armStatus == null || _armStatus.Length < 2) return;

        for (int i = 0; i < _armStatus.Length; i++)
        {
            for (int j = i + 1; j < _armStatus.Length; j++)
            {
                if (_armStatus[i] == null || _armStatus[j] == null) continue;

                if (_armStatus[i].EditorSlot == _armStatus[j].EditorSlot)
                    Debug.LogWarning($"[HUD] 무장 표시 두 개가 같은 팔({_armStatus[i].EditorSlot})을 봅니다.", this);
            }
        }
    }
#endif
}
