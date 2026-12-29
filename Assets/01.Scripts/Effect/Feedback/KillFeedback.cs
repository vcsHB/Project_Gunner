using System;
using UnityEngine;

/// <summary>
/// 처치 손맛(R-2) — 적이 죽는 순간 <b>터짐</b>(<see cref="PoolType.FX_Explosion_Small"/>) · <b>멈칫</b>(<see cref="HitStopFeedback.Request"/>) · <b>잔해 튐</b>(몸 그림을 작게 어둡게 복사한 <see cref="PartDebris"/>),
/// 그리고 로컬 기체의 <b>연속 처치</b> 수(<see cref="OnStreakEvent"/> → <see cref="HudKillStreak"/>).
///
/// 연출은 <see cref="Enemy.OnAnyDeadEvent"/>(누가 잡았든), 연속 처치는 로컬 기체의 <see cref="Agent.OnKillEvent"/>만. 카메라에서 <see cref="Range"/> 밖은 연출 안 함.
/// 씬에 놓지 않는다 — <see cref="HitStopFeedback"/>처럼 플레이 시작 때 스스로 생긴다. 난수는 연출이라 <c>UnityEngine.Random</c>(feedback 규칙).
/// </summary>
public class KillFeedback : MonoBehaviour
{
    public const float Range = 26f;

    /// <summary>앞 처치에서 이 시간(초) 안에 또 잡으면 연속.</summary>
    public const float StreakWindow = 3f;

    /// <summary>몰이 적 멈칫(초, 실시간). 체력 <see cref="HeavyHealth"/> 이상은 <see cref="HitStopFeedback.WreckDuration"/>.</summary>
    public const float SwarmStop = 0.03f;
    public const float HeavyHealth = 100f;

    private const int ShardCount = 4;
    private const float ShardScale = 0.32f;

    /// <summary>로컬 기체의 연속 처치 수가 바뀜(1부터). 창이 끝나 0이 되면 0.</summary>
    public static event Action<int> OnStreakEvent;

    public static int Streak { get; private set; }

    private Player _bound;
    private float _lastKill = -100f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        OnStreakEvent = null;
        Streak = 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        GameObject go = new("[KillFeedback]") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        go.AddComponent<KillFeedback>();
    }

    private void OnEnable() => Enemy.OnAnyDeadEvent += HandleEnemyDead;

    private void OnDisable()
    {
        Enemy.OnAnyDeadEvent -= HandleEnemyDead;
        Bind(null);
    }

    private void Update()
    {
        Player local = PlayerPilot.LocalMecha;
        if (local != _bound) Bind(local);

        if (Streak > 0 && Time.time - _lastKill > StreakWindow)
        {
            Streak = 0;
            OnStreakEvent?.Invoke(0);
        }
    }

    private void Bind(Player mecha)
    {
        if (_bound != null) _bound.OnKillEvent -= HandleKill;
        _bound = mecha;
        if (_bound != null) _bound.OnKillEvent += HandleKill;
    }

    private void HandleKill(Health victim)
    {
        if (victim == null || !(victim.Owner is Enemy)) return;

        Streak = Time.time - _lastKill <= StreakWindow ? Streak + 1 : 1;
        _lastKill = Time.time;
        OnStreakEvent?.Invoke(Streak);
    }

    private void HandleEnemyDead(Enemy enemy)
    {
        if (enemy == null) return;

        Vector2 at = enemy.transform.position;
        Camera cam = Camera.main;
        if (cam != null && ((Vector2)cam.transform.position - at).sqrMagnitude > Range * Range) return;

        bool heavy = enemy.AgentHealth != null && enemy.AgentHealth.MaxHealth >= HeavyHealth;
        EffectPlayer.Play(PoolType.FX_Explosion_Small, at, Vector2.up);
        HitStopFeedback.Request(at, heavy ? HitStopFeedback.WreckDuration : SwarmStop);
        SpawnShards(enemy, at, heavy ? ShardCount + 2 : ShardCount);
    }

    private static void SpawnShards(Enemy enemy, Vector2 at, int count)
    {
        SpriteRenderer body = BodyRenderer(enemy);
        if (body == null) return;

        for (int i = 0; i < count; i++)
        {
            GameObject go = PartDebris.Create("KillShard", at, Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f)));
            go.transform.localScale = body.transform.lossyScale * ShardScale;

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = body.sprite;
            sr.color = new Color(0.28f, 0.24f, 0.24f, 1f);
            sr.sortingLayerID = body.sortingLayerID;
            sr.sortingOrder = body.sortingOrder + 1;

            float angle = (i + UnityEngine.Random.Range(0.1f, 0.9f)) * Mathf.PI * 2f / count;
            Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
            go.AddComponent<PartDebris>().Launch(dir * UnityEngine.Random.Range(5f, 9f), UnityEngine.Random.Range(-540f, 540f), UnityEngine.Random.Range(0.55f, 0.85f));
        }
    }

    /// <summary>몸 그림 — 켜진 SpriteRenderer 중 가장 큰 것. 그림자(<see cref="Shadow"/>) 밑은 뺀다 — 적 테두리(<see cref="HostileLook"/>)도 그 밑. 사거리 고리는 MeshRenderer라 안 걸린다.</summary>
    private static SpriteRenderer BodyRenderer(Enemy enemy)
    {
        SpriteRenderer best = null;
        float bestArea = 0f;
        foreach (SpriteRenderer sr in enemy.GetComponentsInChildren<SpriteRenderer>())
        {
            if (sr.sprite == null || !sr.enabled) continue;
            if (sr.GetComponentInParent<Shadow>(true) != null) continue;

            Vector3 size = sr.bounds.size;
            float area = size.x * size.y;
            if (area > bestArea) { bestArea = area; best = sr; }
        }
        return best;
    }
}
