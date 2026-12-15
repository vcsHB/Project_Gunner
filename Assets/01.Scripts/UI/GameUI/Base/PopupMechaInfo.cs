using UnityEngine;

/// <summary>
/// 지휘 모드에서 맵의 기체를 눌렀을 때 뜨는 창(2026-12-14). 본문·버튼은 <see cref="MechaDetailView"/>(코어 창과 같은 부품, 2026-12-16).
/// 정보 창 자리(<see cref="UIWindowSlot.Info"/>, 오른쪽)에 뜬다. 기체가 사라지거나 누가 타면 닫힌다.
/// 처음 쓸 때 만들어진다(<see cref="GarrisonUILoader"/>) — 구독은 Awake에서.
/// </summary>
public class PopupMechaInfo : UIPanelBase
{
    [SerializeField] private UIWindowFrame _frame;
    [SerializeField] private MechaDetailView _detail;

    private BuildPlacementController _controller;

    protected override void Awake()
    {
        base.Awake();

        _controller = BuildPlacementController.Current;
        if (_controller != null) _controller.OnMechaSelectedEvent += HandleSelected;
    }

    private void OnDestroy()
    {
        if (_controller != null) _controller.OnMechaSelectedEvent -= HandleSelected;
    }

    /// <summary>창이 처음 만들어질 때 이미 지나간 고르기를 넘겨받는다(<see cref="GarrisonUILoader"/>).</summary>
    public void HandleSelected(Player mecha)
    {
        if (mecha == null)
        {
            Hide();
            return;
        }

        Show();
        if (_detail != null) _detail.Bind(mecha);
        if (_frame != null && _detail != null) _frame.Title = _detail.Title;
    }

    protected override void OnHide()
    {
        if (_controller != null && _controller.SelectedMecha != null) _controller.SelectMecha(null);
    }

    private void Update()
    {
        if (!IsShown || _detail == null) return;

        if (!MechaDetailView.IsShowable(_detail.Mecha))
        {
            Hide();
            return;
        }

        _detail.Tick();
    }
}
