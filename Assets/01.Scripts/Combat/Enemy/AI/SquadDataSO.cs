using System.Collections.Generic;
using UnityEngine;

/// <summary>엘리트(대장)가 쓰러진 뒤 호위가 하는 일. 소대 편성마다 고른다. 값은 저장되지 않지만 에셋에 박히므로 재사용 금지.</summary>
public enum SquadLeaderLostType
{
    /// <summary>대열을 풀고 각자 싸운다.</summary>
    Scatter = 0,

    /// <summary>각자 싸우며 쉼이 짧아진다(공격 속도↑).</summary>
    Berserk = 1,

    /// <summary>호위 번갈아 — 짝수 자리는 흩어짐, 홀수 자리는 광폭.</summary>
    Mixed = 2,
}

/// <summary>
/// 소대 편성 하나 — 엘리트(대장) + 호위 + 위협별 덧붙임. 맵 파일의 소대 표시가 안정 Id로 가리킨다(<see cref="MapRefCatalogSO"/>).
/// 찍어내는 일은 <see cref="EnemyManager.SpawnSquad"/>, 함께 움직이는 일은 <see cref="EnemySquad"/>.
///
/// | 위협 | 덧붙는 것 |
/// |---|---|
/// | 1 | 엘리트 1 + 호위 <see cref="EscortCount"/> |
/// | 2 | + 드론 편대(<see cref="Drones"/> × <see cref="DroneCount"/>, 따로 편대) |
/// | 3 | 엘리트 무기 등급 한 단계 더(엘리트만 위협 +1로 세운다) |
/// | 4 | 호위 +1 |
/// | 5 | 같은 소대가 하나 더 붙어 다닌다 |
///
/// 위협의 체급·무기 개량(<see cref="RegionThreat"/>)은 멤버마다 그대로 걸린다. 적 수 배율(<see cref="RegionThreat.EnemyCount"/>)은 <b>안 건다</b> — 규모는 위 표가 정한다.
/// </summary>
[CreateAssetMenu(fileName = "Squad_", menuName = "SO/Unit/Squad")]
public class SquadDataSO : ScriptableObject
{
    [Header("편성")]
    [Tooltip("대장. 순찰과 교전을 정한다. 보통 조립 메카(부위 파괴).")]
    [SerializeField] private UnitDataSO _leader;

    [SerializeField] private UnitDataSO _escort;
    [SerializeField, Min(0)] private int _escortCount = 2;

    [Header("움직임")]
    [Tooltip("대열 간격(유닛). 호위 프리팹의 편대 값 대신 이걸 쓴다.")]
    [SerializeField, Min(0.5f)] private float _formationSpacing = 2.4f;

    [Tooltip("대장이 도는 반경(유닛) — 소대 자리 둘레.")]
    [SerializeField, Min(0f)] private float _patrolRadius = 12f;

    [Tooltip("싸울 때 호위가 서는 곳 — 대장에서 대상 쪽으로 이만큼(유닛). 몸으로 막는다.")]
    [SerializeField, Min(0.5f)] private float _screenDistance = 3f;

    [Tooltip("막아서는 호위끼리 옆으로 벌리는 간격(유닛).")]
    [SerializeField, Min(0f)] private float _screenSpread = 2.2f;

    [Header("대장이 쓰러지면")]
    [SerializeField] private SquadLeaderLostType _onLeaderLost = SquadLeaderLostType.Scatter;

    [Tooltip("광폭 — 무기 쉼에 곱한다. 0.5 = 쉼이 절반.")]
    [SerializeField, Range(0.1f, 1f)] private float _berserkRestScale = 0.5f;

    [Header("위협 2 이상 — 드론 편대")]
    [SerializeField] private UnitDataSO _drones;
    [SerializeField, Min(0)] private int _droneCount = 3;

    [Tooltip("드론 편대가 소대 자리에서 떨어져 나오는 거리(유닛).")]
    [SerializeField, Min(0f)] private float _droneOffset = 4f;

    public UnitDataSO Leader => _leader;
    public UnitDataSO Escort => _escort;
    public float FormationSpacing => _formationSpacing;
    public float PatrolRadius => _patrolRadius;
    public float ScreenDistance => _screenDistance;
    public float ScreenSpread => _screenSpread;
    public SquadLeaderLostType OnLeaderLost => _onLeaderLost;
    public float BerserkRestScale => _berserkRestScale;
    public UnitDataSO Drones => _drones;
    public float DroneOffset => _droneOffset;

    /// <summary>호위 수. 위협 1은 하나 덜(최소 1) — 첫 출격의 보급 기체가 소대에 1분은 버티게(2-6). 4부터 하나 더.</summary>
    public int EscortsAt(int threat)
    {
        if (_escort == null) return 0;
        if (threat <= RegionThreat.Min) return Mathf.Min(_escortCount, Mathf.Max(1, _escortCount - 1));
        return _escortCount + (threat >= 4 ? 1 : 0);
    }
    public int DronesAt(int threat) => _drones == null || threat < 2 ? 0 : _droneCount;

    /// <summary>엘리트만 위협 3부터 한 등급 위로 세운다 — 무기 개량이 한 단계 더 붙는다.</summary>
    public int LeaderThreat(int threat) => threat >= 3 ? Mathf.Min(threat + 1, RegionThreat.Max) : threat;

    /// <summary>위협 5면 소대 둘.</summary>
    public int CopiesAt(int threat) => threat >= 5 ? 2 : 1;

    /// <summary>이 위협에서 나오는 기체 수(드론 포함) — 의뢰 처치 비율의 분모.</summary>
    public int CountAt(int threat) => CopiesAt(threat) * ((_leader != null ? 1 : 0) + EscortsAt(threat) + DronesAt(threat));

    /// <summary>이 호위 자리(0부터)가 대장을 잃으면 광폭해지나.</summary>
    public bool BerserksAt(int escortIndex) => _onLeaderLost switch
    {
        SquadLeaderLostType.Berserk => true,
        SquadLeaderLostType.Mixed => escortIndex % 2 == 1,
        _ => false,
    };

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (_leader == null) Debug.LogWarning($"[Squad] {name}에 대장이 없습니다.", this);
    }
#endif
}
