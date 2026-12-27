using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 협동: 다른 사람 기체를 이 컴퓨터에서 비춘다. 주둔지에서 <see cref="NetMechaTransport"/>가 <see cref="MechaSpawner.Spawn"/>으로 세운 기체에 붙인다.
///
/// | 무엇 | 어떻게 |
/// |---|---|
/// | 조립 | 주인이 보낸 조립(파츠·모듈 Id + 개체 상태)으로 — 혼자 때와 같은 길(<see cref="MechaPartController.BeginFromRecord"/>) |
/// | 자리 | 받은 자세를 <see cref="InterpDelay"/> 늦게 보간. 이동 컴포넌트는 끄고 몸은 Kinematic |
/// | 조준·차체·고도 | 주인 값 그대로(<see cref="PlayerAimController.ApplyRemote"/>·<see cref="PlayerMoveController.ApplyRemote"/>) |
/// | 체력 | 주인 값을 조용히(<see cref="Health.SetRange"/>). 맞는 판정: 호스트 = 주인에게 넘기고 여기는 안 깎음, 게스트 = 무시 |
/// | 상태이상 | 같은 규칙(<see cref="AgentConditionEffector.Ignores"/>) — 호스트 = 주인에게, 게스트 = 무시 |
/// | 줍기·상호작용·수리 | 끈다(<see cref="InventoryController"/>·<see cref="PlayerInteractor"/>·<see cref="MechaRepair"/>) — 바닥 물건은 주인 컴퓨터 몫 |
/// | 개체 | 이 컴퓨터 레지스트리에 새로 만든다 — 없어질 때 놓는다. 새 판 비우기에서 남긴다(<see cref="CollectInstanceIds"/>) |
///
/// 조종권은 없다(<see cref="Player.IsRemoteView"/>). 저장·세워 두기·고르기·탑승에서 빠진다.
/// </summary>
[DisallowMultipleComponent]
public class NetMechaView : MonoBehaviour
{
    /// <summary>보간 지연 — 자세 간격(<see cref="NetMechaTransport.PoseSeconds"/>)보다 조금 길게.</summary>
    public const float InterpDelay = 0.15f;

    /// <summary>마지막 자세 뒤로 내다보는 한도. 넘으면 멈춘다.</summary>
    private const float MaxExtrapolate = 0.25f;

    private struct Sample
    {
        public float time;
        public Vector2 position;
        public Vector2 velocity;
    }

    private static readonly List<NetMechaView> s_all = new();

    public static IReadOnlyList<NetMechaView> All => s_all;

    private readonly List<Sample> _samples = new();
    private readonly List<ItemInstance> _instances = new();

    private Player _mecha;
    private Rigidbody2D _rigidbody;
    private PlayerAimController _aim;
    private PlayerMoveController _move;
    private Health _health;

    /// <summary>주인 클라 번호.</summary>
    public ulong Owner { get; private set; }

    /// <summary>주인 쪽 기체 번호(그 컴퓨터 안에서만 뜻이 있다).</summary>
    public int Key { get; private set; }

    /// <summary>조립 판 — 바뀌면 다시 세운다.</summary>
    public int Rev { get; private set; }

    public Player Mecha => _mecha;

    /// <summary>팔 칸별 열(0~1). 표시용 — 열은 주인이 센다(호스트는 검사하지 않음).</summary>
    public IReadOnlyList<float> HeatRatios => _heat;
    private readonly List<float> _heat = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_all.Clear();

    /// <summary>세운 직후(<see cref="NetMechaTransport"/>). <paramref name="instances"/> = 이 기체를 위해 만든 개체.</summary>
    public void Begin(ulong owner, int key, int rev, List<ItemInstance> instances, bool forwardHits)
    {
        Owner = owner;
        Key = key;
        Rev = rev;
        _instances.Clear();
        if (instances != null) _instances.AddRange(instances);

        _mecha = GetComponent<Player>();
        _rigidbody = GetComponent<Rigidbody2D>();
        _mecha.IsRemoteView = true;
        _mecha.RemoteOwner = owner;
        _aim = _mecha.GetCompo<PlayerAimController>();
        _move = _mecha.GetCompo<PlayerMoveController>();
        _health = _mecha.GetCompo<Health>();

        if (_move != null) _move.enabled = false;
        MechaBoardable boardable = GetComponent<MechaBoardable>();
        if (boardable != null) boardable.enabled = false;

        // 이 컴퓨터에서 스스로 도는 것 — 줍기 훑기, 상호작용 찾기, 수리 진행. 무기·도구는 입력이 없어(조종권 없음) 안 쓴다.
        InventoryController inventory = _mecha.GetCompo<InventoryController>();
        if (inventory != null) inventory.enabled = false;
        PlayerInteractor interactor = _mecha.GetCompo<PlayerInteractor>();
        if (interactor != null) interactor.enabled = false;
        MechaRepair repair = _mecha.GetCompo<MechaRepair>();
        if (repair != null) repair.enabled = false;

        if (_rigidbody != null)
        {
            _rigidbody.bodyType = RigidbodyType2D.Kinematic;
            _rigidbody.linearVelocity = Vector2.zero;
            _rigidbody.interpolation = RigidbodyInterpolation2D.Interpolate;
        }

        // 피해는 호스트가 정하고 주인이 깎는다. 여기 체력은 주인 값을 받기만.
        if (_health != null)
        {
            ulong ownerId = owner;
            int mechaKey = key;
            _health.Ignores = forwardHits
                ? data => { NetMechaTransport.ForwardHit(ownerId, mechaKey, data, transform.position); return true; }
                : _ => true;
        }

        AgentConditionEffector conditions = _mecha.GetCompo<AgentConditionEffector>();
        if (conditions != null)
        {
            ulong ownerId = owner;
            int mechaKey = key;
            conditions.Ignores = forwardHits
                ? (type, level, duration) => { NetMechaTransport.ForwardCondition(ownerId, mechaKey, type, level, duration); return true; }
                : (_, _, _) => true;
        }

        if (!s_all.Contains(this)) s_all.Add(this);
    }

    /// <summary>자세 하나. 받은 시각으로 쌓는다.</summary>
    public void Push(NetMechaTransport.PoseWire pose, float receivedAt)
    {
        if (pose == null) return;

        Sample sample = new() { time = receivedAt, position = new Vector2(pose.x, pose.y), velocity = new Vector2(pose.vx, pose.vy) };
        if (_samples.Count == 0) Snap(sample.position);
        _samples.Add(sample);
        while (_samples.Count > 8) _samples.RemoveAt(0);

        _mecha.RemotePiloted = pose.p;
        if (_move != null) _move.ApplyRemote(pose.m == 1 ? MechaMoveMode.Gliding : MechaMoveMode.Landed, pose.l);
        if (_aim != null) _aim.ApplyRemote(new Vector2(pose.ax, pose.ay), pose.vw, pose.hy);
        if (_health != null && pose.hm > 0f) _health.SetRange(pose.hm, Mathf.Max(1f, pose.hp)); // 주둔지 기체는 안 죽는다(대파 = 1)

        _heat.Clear();
        if (pose.ht != null) _heat.AddRange(pose.ht);
    }

    private void Snap(Vector2 position)
    {
        transform.position = position;
        if (_rigidbody != null) _rigidbody.position = position;
    }

    private void FixedUpdate()
    {
        if (_samples.Count == 0 || _rigidbody == null) return;
        _rigidbody.MovePosition(Sampled(Time.unscaledTime - InterpDelay));
    }

    private Vector2 Sampled(float at)
    {
        Sample first = _samples[0];
        if (at <= first.time) return first.position;

        for (int i = 0; i < _samples.Count - 1; i++)
        {
            Sample a = _samples[i];
            Sample b = _samples[i + 1];
            if (at > b.time) continue;

            float span = b.time - a.time;
            float t = span > 0.0001f ? (at - a.time) / span : 1f;
            return Vector2.Lerp(a.position, b.position, t);
        }

        Sample last = _samples[_samples.Count - 1];
        return last.position + last.velocity * Mathf.Min(at - last.time, MaxExtrapolate);
    }

    private void OnDestroy()
    {
        s_all.Remove(this);

        // 이 기체를 위해 만든 개체 — 같은 번호에 아직 그 개체가 있을 때만(새 판 비우기가 번호를 다시 썼을 수 있다).
        for (int i = 0; i < _instances.Count; i++)
        {
            ItemInstance inst = _instances[i];
            if (inst != null && ItemInstanceRegistry.TryGet(inst.InstanceId, out ItemInstance now) && ReferenceEquals(now, inst))
                ItemInstanceRegistry.Release(inst.InstanceId);
        }
        _instances.Clear();
        _samples.Clear();
    }

    /// <summary>비추는 기체들이 붙잡은 개체 — 새 판에 레지스트리를 비울 때 남긴다(<see cref="PlayerPilot.CollectPersistentInstances"/>).</summary>
    public static void CollectInstanceIds(ICollection<uint> into)
    {
        for (int v = 0; v < s_all.Count; v++)
        {
            NetMechaView view = s_all[v];
            if (view == null) continue;
            for (int i = 0; i < view._instances.Count; i++)
                if (view._instances[i] != null) into.Add(view._instances[i].InstanceId);
        }
    }

    /// <summary>목록에서 바로 빼고 없앤다 — 같은 프레임에 다시 찾히지 않게.</summary>
    public void Discard()
    {
        s_all.Remove(this);
        Destroy(gameObject);
    }

    /// <summary>다 없앤다(세션 끝·주둔지 밖). <paramref name="owner"/>를 주면 그 사람 것만.</summary>
    public static void DestroyAll(ulong? owner = null)
    {
        for (int i = s_all.Count - 1; i >= 0; i--)
        {
            NetMechaView view = s_all[i];
            if (view == null) { s_all.RemoveAt(i); continue; }
            if (owner.HasValue && view.Owner != owner.Value) continue;
            s_all.RemoveAt(i);
            Destroy(view.gameObject);
        }
    }

    public static NetMechaView Find(ulong owner, int key)
    {
        for (int i = 0; i < s_all.Count; i++)
            if (s_all[i] != null && s_all[i].Owner == owner && s_all[i].Key == key) return s_all[i];
        return null;
    }
}
