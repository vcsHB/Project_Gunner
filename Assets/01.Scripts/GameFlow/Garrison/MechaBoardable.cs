using UnityEngine;

/// <summary>
/// 세워 둔 기체에 갈아탄다. 기체 프리팹에 붙는다. 다른 기체를 타고 다가가 E — 지금 기체는 그 자리에 남는다.
/// 주둔지에서만 된다. 필드에서는 기체를 버리고 다른 기체로 옮겨 탈 수 없다.
/// </summary>
[RequireComponent(typeof(Player))]
public class MechaBoardable : MonoBehaviour, IInteractable
{
    private Player _mecha;

    public Vector2 InteractPosition => transform.position;

    public string InteractLabel => Localization.Get("ui.interact.board", "탑승");

    private void Awake() => _mecha = GetComponent<Player>();

    private void OnEnable() => InteractableRegistry.Register(this);

    private void OnDisable() => InteractableRegistry.Unregister(this);

    public bool CanInteract(Agent who)
        => SceneFlow.IsInGarrison
           && who is Player rider && rider != _mecha && rider.Pilot != null
           && _mecha != null && !_mecha.IsPiloted && !_mecha.IsDead && !_mecha.IsRemoteView;

    public void Interact(Agent who)
    {
        if (!CanInteract(who)) return;

        ((Player)who).Pilot.Board(_mecha);
    }
}
