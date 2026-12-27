using UnityEngine;

/// <summary>
/// 떨어져 나간 부위 조각. 튕겨 나가며 돌다가 느려지고, 끝에 흐려져 사라진다.
/// 부위파괴는 드문 일이라 풀링하지 않는다 — 만들고 부순다. 잦아지면 풀로 옮길 것.
///
/// <b>잔해 적재함에 붙으면</b>(<see cref="AnchorTo"/>) 그 자리(게임 쪽이 정한 멈출 자리)로 끌려가 멈추고, 적재함이 사라질 때(<see cref="LootContainer.OnVanishingEvent"/>) 흐려진다.
/// 적재함의 자식이라 새 판에 적재함이 치워지면 같이 사라진다.
/// </summary>
public class PartDebris : MonoBehaviour
{
    private Vector2 _velocity;
    private float _spin;
    private float _lifetime;
    private float _age;
    private SpriteRenderer[] _renderers;
    private float[] _baseAlpha;

    private LootContainer _anchor;
    private Vector2 _offset; // 붙은 동안 적재함 자리에서 떨어진 정도. 끌림만큼 줄어든다

    // 마지막 이 비율 동안 흐려진다.
    private const float FadeRatio = 0.4f;
    // 초당 남는 속도 비율. 바닥에 끌리며 멈추는 느낌.
    private const float Drag = LootWreckSpawner.Drag;
    private const float WallRadius = LootWreckSpawner.WallRadius;

    public void Launch(Vector2 velocity, float spin, float lifetime)
    {
        _velocity = velocity;
        _spin = spin;
        _lifetime = lifetime;

        _renderers = GetComponentsInChildren<SpriteRenderer>();
        _baseAlpha = new float[_renderers.Length];
        for (int i = 0; i < _renderers.Length; i++)
            _baseAlpha[i] = _renderers[i].color.a;
    }

    /// <summary>지금부터 <paramref name="duration"/>초 동안 흐려지며 사라진다. 다 비운 잔해 적재함이 부른다.</summary>
    public void FadeOut(float duration)
    {
        // 흐려지는 구간이 수명의 마지막 FadeRatio이므로, 지금이 그 시작이 되도록 수명을 다시 잡는다.
        duration = Mathf.Max(0.01f, duration);
        float lifetime = duration / FadeRatio;
        _age = lifetime - duration;
        _lifetime = lifetime;
    }

    /// <summary>
    /// 잔해 적재함의 그림이 된다 — 그 자식으로 들어가 적재함 자리로 끌려가 멈추고(같은 끌림이라 튕겨 나가는 모양은 같다), 적재함이 사라질 때까지 남는다.
    /// <see cref="Launch"/> 뒤에 부른다. 속도는 버린다 — 자리는 게임 쪽이 정했다.
    /// </summary>
    public void AnchorTo(LootContainer container)
    {
        if (container == null) return;

        _anchor = container;
        _lifetime = float.PositiveInfinity;
        _velocity = Vector2.zero;
        transform.SetParent(container.transform, true);
        _offset = (Vector2)transform.position - (Vector2)container.transform.position;
        container.OnVanishingEvent += FadeOut;
    }

    private void OnDestroy()
    {
        if (_anchor != null) _anchor.OnVanishingEvent -= FadeOut;
    }

    private static Transform s_runRoot;

    /// <summary>
    /// 판 잔해 부모 — 적재함에 안 붙은 잔해(보스 다리 등)가 여기 들어가고, 새 판(<see cref="RunController"/>.ClearWorld)이 <see cref="ClearRun"/>으로 비운다.
    /// 씬이 바뀌면 같이 사라지고 다음에 다시 만든다.
    /// </summary>
    public static Transform RunRoot
    {
        get
        {
            if (s_runRoot == null) s_runRoot = new GameObject("RunDebris").transform;
            return s_runRoot;
        }
    }

    /// <summary>판 잔해 부모 밑에 새 잔해 그릇.</summary>
    public static GameObject Create(string name, Vector3 position, Quaternion rotation)
    {
        var go = new GameObject(name);
        go.transform.SetParent(RunRoot, false);
        go.transform.SetPositionAndRotation(position, rotation);
        return go;
    }

    /// <summary>
    /// 판 잔해를 다 지운다. 적재함에 붙은 것은 <see cref="AnchorTo"/>가 적재함 밑으로 옮겨 여기 없다 — 적재함과 같이 간다(거울 판이면 호스트가 치울 때).
    /// 혹시 남아 있어도 붙은 것은 건너뛴다.
    /// </summary>
    public static void ClearRun()
    {
        if (s_runRoot == null) return;
        for (int i = s_runRoot.childCount - 1; i >= 0; i--)
        {
            GameObject child = s_runRoot.GetChild(i).gameObject;
            if (child.TryGetComponent(out PartDebris debris) && debris._anchor != null) continue;
            Destroy(child);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_runRoot = null;

    private void Update()
    {
        float dt = Time.deltaTime;
        _age += dt;

        float damping = Mathf.Exp(-Drag * dt);
        _velocity *= damping;
        _spin *= damping;

        if (_anchor != null)
        {
            _offset *= damping;
            transform.position = (Vector2)_anchor.transform.position + _offset;
        }
        else
        {
            // 벽 속에 박힌 잔해는 뒤질 수 없다.
            _velocity = MapGrid.ClampVelocity(transform.position, _velocity, dt, WallRadius);
            transform.position += (Vector3)(_velocity * dt);
        }

        transform.Rotate(0f, 0f, _spin * dt);

        float fadeStart = _lifetime * (1f - FadeRatio);
        if (_age > fadeStart)
        {
            float alpha = 1f - Mathf.InverseLerp(fadeStart, _lifetime, _age);
            for (int i = 0; i < _renderers.Length; i++)
            {
                Color c = _renderers[i].color;
                c.a = _baseAlpha[i] * alpha;
                _renderers[i].color = c;
            }
        }

        if (_age >= _lifetime)
            Destroy(gameObject);
    }
}
