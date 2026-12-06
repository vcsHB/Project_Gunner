using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>주둔지 시작 구성</b>(개발용, 2026-12-06) — 주둔지에서 바로 플레이를 켰을 때 빈 손이라 테스트가 불편해서.
/// 판 밖 상태가 처음 생긴 그 한 번만 입힌다(<see cref="GarrisonBootstrap"/>). 필드에서 돌아왔을 때는 건드리지 않는다.
///
/// | 칸 | 무엇 |
/// |---|---|
/// | <see cref="Storage"/> | 창고에 넣을 것(자원·파츠) |
/// | <see cref="Mecha"/> | 탄 채로 시작할 기체(출격 구성 재사용). 비우면 조립기에서 시작 |
/// | <see cref="Buildings"/> | 처음부터 서 있을 건물(다 지은 레벨). 조립기처럼 하나만인 것은 레벨만 올린다 |
/// | <see cref="DroneCount"/> | 건설 드론 수. 0이면 기본 |
///
/// 정식 시작(새 게임) 구성은 저장(M7)과 같이 정한다 — 이건 그 전까지의 시험대다.
/// </summary>
[CreateAssetMenu(menuName = "SO/Base/GarrisonLoadout")]
public class GarrisonLoadoutSO : ScriptableObject
{
    [Serializable]
    public struct ItemEntry
    {
        public ItemDataSO item;
        [Min(1)] public int count;

        public bool IsValid => item != null && count > 0;
    }

    [Serializable]
    public struct BuildingEntry
    {
        public BuildingDataSO data;
        [Min(1)] public int level;

        [Tooltip("이 월드 자리를 가운데로 하는 칸에 선다. 막혀 있으면 둘레로 비켜 찾는다.")]
        public Vector2 position;
    }

    [SerializeField] private List<ItemEntry> _storage = new();

    [Tooltip("탄 채로 시작할 기체. 비우면 조립기에서 시작.")]
    [SerializeField] private MechaLoadoutSO _mecha;

    [SerializeField] private List<BuildingEntry> _buildings = new();

    [SerializeField, Min(0)] private int _droneCount;

    public IReadOnlyList<ItemEntry> Storage => _storage;
    public MechaLoadoutSO Mecha => _mecha;
    public IReadOnlyList<BuildingEntry> Buildings => _buildings;
    public int DroneCount => _droneCount;
}
