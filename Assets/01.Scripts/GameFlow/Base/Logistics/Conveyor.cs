using UnityEngine;

/// <summary>
/// <b>벨트 칸</b>의 표시 — 건물 프리팹(1×1, 돌릴 수 있는 건물)에 <see cref="Building"/>과 같이 붙는다(2026-12-08).
/// 칸은 방향(<see cref="BuildingRecord.dir"/>)으로 한 칸 앞을 가리킨다. 줄 찾기·운반은 <see cref="ConveyorNetwork"/>와 기지 상태가 한다 — 이건 수치만 든다.
/// 줄의 수치는 <b>첫 칸</b>의 것을 쓴다(나중에 벨트 등급이 생기면 줄에서 가장 느린 칸으로).
/// </summary>
[RequireComponent(typeof(Building))]
public class Conveyor : MonoBehaviour
{
    [Tooltip("한 칸을 지나는 실제 시간(초).")]
    [SerializeField, Min(0.05f)] private float _secondsPerTile = 0.5f;

    [Tooltip("하나를 싣는 간격(초) — 처리량.")]
    [SerializeField, Min(0.05f)] private float _secondsPerItem = 1f;

    public long MsPerTile => WorldClock.SecondsToMs(_secondsPerTile);
    public long PeriodMs => WorldClock.SecondsToMs(_secondsPerItem);
}

/// <summary>출고함을 가진 건물(벨트 출발점) 표시. 옆에 벨트 칸이 닿으면 줄이 시작된다(2026-12-16). 채굴기·제작소·가공소.</summary>
public interface IBeltSource { }
