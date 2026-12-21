using UnityEngine;

/// <summary>
/// 적에게 대상과 갈 길을 정해 주는 쪽 — 습격(<see cref="RaidDirector"/>)·전초기지(<see cref="OutpostSite"/>).
/// 움직임·사격은 그대로 <see cref="EnemyAIController"/>가 한다. 없으면 "플레이어를 본 만큼 쫓는" 기본 규칙.
/// </summary>
public interface IEnemyDirector
{
    /// <summary>지금 노릴 대상. 없으면 null — 가던 길을 간다.</summary>
    TargetBase PickTarget(EnemyAIController ai);

    /// <summary>쏠 것이 사정권에 없을 때 갈 방향. 0이면 선다.</summary>
    Vector2 MarchDirection(EnemyAIController ai);
}
