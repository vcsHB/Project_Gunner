using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 보스 싸움터 — 입구 닫기(<see cref="BossController"/>의 보스별 선택). 로컬 기체가 반경 안쪽 깊이 들어오면 닫히고,
/// 보스가 죽거나 기체가 없어지면(부서짐·탈출) 열린다. 닫힌 동안 기체는 원 밖으로 못 나간다(<see cref="ClampVelocity"/> — 걷기·활공 모두).
/// 벽 타일을 찍지 않는다 — 맵(<see cref="MapGrid"/>)은 판마다 복사본이지만 길 지도·저장과 엮이지 않게 둔다.
/// 멀티: 지금은 로컬 기체 하나. 닫힐 때 안에 있던 기체 전원으로 바꿀 것.
/// </summary>
public class BossArena : MonoBehaviour
{
    private static readonly List<BossArena> s_closed = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_closed.Clear();

    private const float CloseInset = 2.5f;   // 반경에서 이만큼 안쪽에 들어와야 닫힌다(가장자리 스침으로 갇히지 않게)
    private const float EngagedInset = 1f;   // 보스가 대상을 잡았으면 원 안 1 이내만 들어와도 닫힌다(몸이 고리에 걸치지 않게)
    private const int Segments = 72;

    private BossController _boss;
    private Vector2 _center;
    private float _radius;
    private bool _closed;
    private bool _released;
    private LineRenderer _ring;

    public bool IsClosed => _closed;
    public Vector2 Center => _center;
    public float Radius => _radius;

    public void Setup(BossController boss, Vector2 center, float radius)
    {
        _boss = boss;
        _center = center;
        _radius = radius;
        transform.position = center;
    }

    /// <summary>보스가 죽었다 — 열고 다시 닫지 않는다.</summary>
    public void Release()
    {
        _released = true;
        Open();
    }

    private void Update()
    {
        if (_released) return;

        Player mecha = PlayerPilot.LocalMecha;
        bool bossAlive = _boss != null && _boss.Health != null && !_boss.Health.IsDead;

        if (_closed)
        {
            if (!bossAlive || mecha == null || mecha.IsDead) Open();
            return;
        }

        if (!bossAlive || mecha == null || mecha.IsDead) return;

        // 깊이 들어왔거나, 보스가 이미 잡은 채(순간이동·옆으로 스쳐 들어옴) 원 안이면 닫는다(다듬기 1 — 싸우는데 안 닫히던 것).
        float distance = Vector2.Distance(mecha.transform.position, _center);
        float limit = _boss.IsTargeting(mecha) ? _radius - EngagedInset : _radius - CloseInset;
        if (distance <= limit) Close();
    }

    private void Close()
    {
        _closed = true;
        if (!s_closed.Contains(this)) s_closed.Add(this);
        ShowRing(true);
    }

    private void Open()
    {
        _closed = false;
        s_closed.Remove(this);
        ShowRing(false);
    }

    private void OnDestroy() => s_closed.Remove(this);

    /// <summary>
    /// 닫힌 싸움터 안에 있는 몸이 원 밖으로 나가지 않게 속도를 깎는다. 밖에 있던 몸(닫힐 때 밖)은 건드리지 않는다.
    /// <see cref="PlayerMoveController.SetVelocity"/>가 부른다.
    /// </summary>
    public static Vector2 ClampVelocity(Vector2 position, Vector2 velocity, float deltaTime, float bodyRadius)
    {
        for (int i = 0; i < s_closed.Count; i++)
        {
            BossArena arena = s_closed[i];
            float limit = arena._radius - bodyRadius;
            Vector2 offset = position - arena._center;
            if (offset.magnitude > arena._radius + 1f) continue; // 이 싸움터 밖의 몸

            Vector2 next = offset + velocity * deltaTime;
            if (next.magnitude <= limit) continue;

            // 바깥쪽 성분만 없앤다 — 원을 따라 미끄러진다.
            Vector2 normal = offset.sqrMagnitude > 1e-6f ? offset.normalized : Vector2.up;
            float outward = Vector2.Dot(velocity, normal);
            if (outward > 0f) velocity -= normal * outward;
        }

        return velocity;
    }

    private void ShowRing(bool on)
    {
        if (on && _ring == null)
        {
            _ring = gameObject.AddComponent<LineRenderer>();
            _ring.loop = true;
            _ring.useWorldSpace = false;
            _ring.positionCount = Segments;
            _ring.widthMultiplier = 0.25f;
            _ring.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
            _ring.startColor = _ring.endColor = new Color(1f, 0.25f, 0.2f, 0.85f);
            _ring.sortingOrder = 50;
            for (int i = 0; i < Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                _ring.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * _radius);
            }
        }

        if (_ring != null) _ring.enabled = on;
    }
}
