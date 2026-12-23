using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>습격 표 — 누가 얼마나 오나 + 시계·파도 수치. 수치는 전부 여기 한 곳.</summary>
[CreateAssetMenu(menuName = "SO/Base/Raid Table")]
public class RaidTableSO : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public UnitDataSO unit;

        [Tooltip("기지 규모 점수가 이 이상일 때부터 나온다.")]
        [Min(0)] public int minScore;

        [Min(0)] public int weight = 1;
    }

    [SerializeField] private List<Entry> _entries = new();

    [Header("시계 (주둔지에 있는 시간)")]
    [SerializeField, Min(1f)] private float _intervalMinutes = 20f;
    [SerializeField, Min(1f)] private float _warningSeconds = 60f;

    [Tooltip("규모 점수가 이 이상이어야 시계가 돈다.")]
    [SerializeField, Min(0)] private int _minScore = 6;

    [Header("파도")]
    [SerializeField, Min(1)] private int _waves = 2;
    [SerializeField, Min(1)] private int _wavesLarge = 3;

    [Tooltip("이 점수부터 파도가 '큰 기지' 수로.")]
    [SerializeField, Min(0)] private int _largeScore = 20;

    [SerializeField, Min(1)] private int _baseCount = 3;

    [Tooltip("파도당 적 = 기본 + 점수 ÷ 이 값.")]
    [SerializeField, Min(1)] private int _scorePerEnemy = 4;

    [Tooltip("앞 파도가 안 죽어도 이만큼 지나면 다음 파도(초).")]
    [SerializeField, Min(1f)] private float _waveTimeout = 90f;

    [Tooltip("마지막 파도가 나온 뒤 이만큼 지나면 남은 적이 물러난다(초). 어딘가 걸린 적 하나 때문에 끝나지 않는 일을 막는다.")]
    [SerializeField, Min(10f)] private float _lastWaveTimeout = 300f;

    [Header("실패")]
    [Tooltip("기지 창고 칸마다 잃는 비율(‰).")]
    [SerializeField, Range(0, 1000)] private int _lossPermille = 200;

    [Header("정해진 첫 습격 (새 게임 안내)")]
    [Tooltip("파도마다 적 수. 길이 = 파도 수. 적은 위 표에서 최소 점수 0인 것만.")]
    [SerializeField] private int[] _firstRaidCounts = { 2, 3 };

    [Tooltip("첫 습격 적의 피해 보정(-0.5 = 절반).")]
    [SerializeField, Range(-0.9f, 0f)] private float _firstRaidDamageBonus = -0.5f;

    [Tooltip("첫 습격 적의 체력 보정.")]
    [SerializeField, Range(-0.9f, 0f)] private float _firstRaidHealthBonus = -0.3f;

    [Tooltip("첫 습격에 오는 적(같은 확률). 비면 위 표에서 최소 점수 0인 것. 조립 적(무기 둘)은 첫 습격엔 너무 세다 — 드론만.")]
    [SerializeField] private List<UnitDataSO> _firstRaidUnits = new();

    [Tooltip("첫 습격 동안 우리 건물(센터타워 포함)이 받는 피해 배율. 0.5 = 지키지 않아도 센터타워가 4분 남짓 버틴다.")]
    [SerializeField, Range(0.1f, 1f)] private float _firstRaidStructureScale = 0.5f;

    public int FirstRaidWaves => Mathf.Max(1, _firstRaidCounts != null ? _firstRaidCounts.Length : 0);
    public int FirstRaidCount(int wave) => _firstRaidCounts != null && _firstRaidCounts.Length > 0 ? Mathf.Max(1, _firstRaidCounts[Mathf.Clamp(wave - 1, 0, _firstRaidCounts.Length - 1)]) : 2;
    public float FirstRaidDamageBonus => _firstRaidDamageBonus;
    public float FirstRaidHealthBonus => _firstRaidHealthBonus;
    public float FirstRaidStructureScale => _firstRaidStructureScale;

    public long IntervalMs => WorldClock.SecondsToMs(_intervalMinutes * 60.0);
    public long WarningMs => WorldClock.SecondsToMs(_warningSeconds);
    public int MinScore => _minScore;
    public float WaveTimeout => _waveTimeout;
    public float LastWaveTimeout => _lastWaveTimeout;
    public int LossPermille => _lossPermille;

    public int WavesFor(int score) => score >= _largeScore ? _wavesLarge : _waves;
    public int CountFor(int score) => _baseCount + score / _scorePerEnemy;

    /// <summary>첫 습격 적 하나. 목록이 비면 점수 0으로 <see cref="Pick"/>.</summary>
    public UnitDataSO PickFirstRaid(IRandomSource random)
    {
        int count = 0;
        for (int i = 0; i < _firstRaidUnits.Count; i++) if (_firstRaidUnits[i] != null) count++;
        if (count == 0) return Pick(0, random);

        int roll = random.Range(0, count);
        for (int i = 0; i < _firstRaidUnits.Count; i++)
        {
            if (_firstRaidUnits[i] == null) continue;
            if (roll-- == 0) return _firstRaidUnits[i];
        }
        return null;
    }

    /// <summary>점수에 맞는 적 하나를 가중치로 뽑는다. 없으면 null.</summary>
    public UnitDataSO Pick(int score, IRandomSource random)
    {
        int total = 0;
        for (int i = 0; i < _entries.Count; i++)
            if (_entries[i].unit != null && score >= _entries[i].minScore) total += _entries[i].weight;
        if (total <= 0) return null;

        int roll = random.Range(0, total);
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].unit == null || score < _entries[i].minScore) continue;
            roll -= _entries[i].weight;
            if (roll < 0) return _entries[i].unit;
        }

        return null;
    }
}
