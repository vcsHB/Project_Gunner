using UnityEngine;

/// <summary>
/// 의뢰의 통신 지점. E로 연결을 시작하고 <see cref="_holdSeconds"/> 동안 곁에 머물면 연결된다 — 멀어지면 처음부터.
/// "E 길게"를 입력에 새로 넣지 않고 곁에 머무는 것으로 대신한다(입력 차단·조준과 안 엮인다).
/// <see cref="ContractTracker"/>가 받은 의뢰의 자리마다 놓는다.
/// </summary>
public class ContractUplink : MonoBehaviour, IInteractable
{
    [SerializeField, Min(0.1f)] private float _holdSeconds = 2.5f;
    [SerializeField, Min(0.5f)] private float _reach = 3f;
    [SerializeField] private SpriteRenderer _renderer;
    [SerializeField] private Color _idleColor = new(0.4f, 0.8f, 1f, 1f);
    [SerializeField] private Color _linkedColor = new(0.45f, 1f, 0.5f, 0.6f);

    private Agent _linker;
    private float _elapsed;

    public bool Linked { get; private set; }

    public Vector2 InteractPosition => transform.position;

    public string InteractLabel => _linker != null
        ? Localization.Format("contract.uplink.linking", "연결 중 {0}%", Mathf.FloorToInt(100f * _elapsed / _holdSeconds))
        : Localization.Get("contract.uplink", "통신 연결");

    public bool CanInteract(Agent who) => !Linked && _linker == null;

    public void Interact(Agent who)
    {
        if (!CanInteract(who)) return;
        _linker = who;
        _elapsed = 0f;
    }

    private void OnEnable()
    {
        if (!Linked) InteractableRegistry.Register(this);
        Paint();
    }

    private void OnDisable() => InteractableRegistry.Unregister(this);

    // 땅에 선 물체 — 벽 윗면·건물과 같은 정렬(1칸, V-2 리뷰).
    private void Start() => StructureSort.ApplyFootprint(gameObject, transform.position, 1f);

    private void Update()
    {
        if (_linker == null) return;

        if (_linker.IsDead || Vector2.Distance(_linker.transform.position, transform.position) > _reach)
        {
            _linker = null;
            Toast.Warn(Localization.Get("contract.uplink.lost", "통신이 끊겼습니다"));
            return;
        }

        _elapsed += Time.deltaTime;
        if (_elapsed < _holdSeconds) return;

        _linker = null;
        Linked = true;
        InteractableRegistry.Unregister(this);
        Paint();
        Toast.Show(Localization.Get("contract.uplink.done", "통신 지점 연결"));
    }

    private void Paint()
    {
        if (_renderer != null) _renderer.color = Linked ? _linkedColor : _idleColor;
    }
}
