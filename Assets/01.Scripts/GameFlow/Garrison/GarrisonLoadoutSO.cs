using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>주둔지 시작 구성</b> — 새 게임의 기지·기체. 판 밖 상태가 처음 생긴 그 한 번만 입힌다(<see cref="GarrisonBootstrap"/>).
/// 정식 구성은 <see cref="NewGame"/>(<c>Resources/Base/GarrisonLoadout_NewGame</c>) 하나. 다른 에셋(<c>GarrisonLoadout_Test</c>)은 개발용 — 에디터 메뉴로만.
///
/// | 칸 | 무엇 |
/// |---|---|
/// | <see cref="Storage"/> | 창고에 넣을 것(자원·파츠) |
/// | <see cref="Mecha"/> | 탄 채로 시작할 기체(출격 구성 재사용). 비우면 조립기에서 시작 |
/// | <see cref="Buildings"/> | 처음부터 서 있을 건물(다 지은 레벨). 조립기처럼 하나만인 것은 레벨만 올린다 |
/// | <see cref="DroneCount"/> | 건설 드론 수. 0이면 기본 |
/// | <see cref="SupplyMecha"/> | 보급 기체 구성(<see cref="global::SupplyMecha"/>) — 새 게임 구성 것만 읽는다 |
/// </summary>
[CreateAssetMenu(menuName = "SO/Base/GarrisonLoadout")]
public class GarrisonLoadoutSO : ScriptableObject
{
    public const string NewGamePath = "Base/GarrisonLoadout_NewGame";

    private static GarrisonLoadoutSO s_newGame;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_newGame = null;

    /// <summary>새 게임 구성 — 타이틀의 새 게임과 에디터에서 주둔지를 바로 켠 첫 실행이 같이 쓴다.</summary>
    public static GarrisonLoadoutSO NewGame => s_newGame != null ? s_newGame : s_newGame = Resources.Load<GarrisonLoadoutSO>(NewGamePath);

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

    [Tooltip("출격할 기체가 없을 때 센터타워·조립기에서 무료로 받는 보급 기체(SupplyMecha). 새 게임 구성 것만 쓴다.")]
    [SerializeField] private MechaLoadoutSO _supplyMecha;

    [Tooltip("이 구성으로 시작하면 안내(TutorialDirector)를 처음부터 켠다. 새 게임 구성만 — 개발 구성은 끔.")]
    [SerializeField] private bool _startsTutorial;

    public IReadOnlyList<ItemEntry> Storage => _storage;
    public MechaLoadoutSO Mecha => _mecha;
    public IReadOnlyList<BuildingEntry> Buildings => _buildings;
    public int DroneCount => _droneCount;
    public MechaLoadoutSO SupplyMecha => _supplyMecha;
    public bool StartsTutorial => _startsTutorial;
}
