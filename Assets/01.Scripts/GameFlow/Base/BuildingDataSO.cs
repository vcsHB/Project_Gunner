using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 건물 종류 하나 — 크기·레벨별 비용·짓는 시간·프리팹. 기능(수리·생산·방어)은 프리팹에 붙은 컴포넌트가 <see cref="Building"/>을 보고 한다.
///
/// <b>Id는 재사용 금지</b>(RULES 식별자) — 저장된 기지(<see cref="BuildingRecord.dataId"/>)가 이 값으로 찾는다. 아이템 Id와는 따로 센다.
/// 크기는 정사각형 한 변(칸). 레벨 1 = 처음 짓기, 2부터 업그레이드.
/// </summary>
/// <summary>건설 창의 탭. 값은 저장되지 않지만 에셋에 박히니 재사용 금지·뒤에만 추가.</summary>
public enum BuildingCategoryType
{
    Etc = 0,
    Production = 1,   // 생산 — 채굴기·제작소
    Logistics = 2,    // 운반 — 벨트
    Facility = 3,     // 시설 — 조립기·수리·센터타워
    Defense = 4,      // 방어 — 디펜스·습격에서
}

[CreateAssetMenu(menuName = "SO/Base/BuildingData")]
public class BuildingDataSO : ScriptableObject
{
    [Serializable]
    public class Level
    {
        public List<ItemAmount> cost = new();

        [Tooltip("짓는 데 드는 실제 시간(초). 게임을 꺼도 흐른다.")]
        [Min(0f)] public float buildSeconds = 10f;

        [Tooltip("이 레벨의 최대 내구도(정수). 습격·방어(단계 3)에서 깎인다.")]
        [Min(1)] public int maxHealth = 500;

        [Tooltip("이 레벨이 주는 건설 드론 수(센터타워). 기지 드론 수 = 다 지은 건물의 합.")]
        [Min(0)] public int drones;
    }

    [Tooltip("재사용 금지. 1부터.")]
    [SerializeField, Min(1)] private int _id = 1;

    [Tooltip("건설 창 칸의 순서(작은 것부터, 같으면 목록 순서).")]
    [SerializeField] private int _order;

    [Tooltip("건설 창 칸 그림. 비우면 다 지은 몸의 그림(Building.PreviewSprite).")]
    [SerializeField] private Sprite _icon;

    [SerializeField] private string _displayName;

    [Tooltip("건설 창의 탭.")]
    [SerializeField] private BuildingCategoryType _category;

    [Tooltip("정사각형 한 변(칸).")]
    [SerializeField, Range(1, 8)] private int _size = 2;

    [SerializeField] private Building _prefab;

    [Tooltip("[0] = 레벨 1(처음 짓기). 다음 칸이 업그레이드.")]
    [SerializeField] private List<Level> _levels = new() { new Level() };

    [Tooltip("헐기에 드는 실제 시간(초). 드론이 한다.")]
    [SerializeField, Min(0f)] private float _demolishSeconds = 5f;

    [Tooltip("돌려 놓을 수 있다(벨트). 건설 모드에서 R, 끌어서 놓으면 끈 방향으로.")]
    [SerializeField] private bool _rotatable;

    [Tooltip("비워 둘 자리(출격구·도착 지점 둘레) 위에도 놓을 수 있다 — 지나다닐 수 있는 것(벨트). 센터타워가 그 안에 있어서.")]
    [SerializeField] private bool _overReserved;

    [Tooltip("1×1 건물을 끌어서 이어 놓는다(방벽). 벨트는 돌릴 수 있어서 저절로 된다.")]
    [SerializeField] private bool _dragPlace;

    [Tooltip("헐 수 있는가. 조립기처럼 없으면 갇히는 건물은 끈다.")]
    [SerializeField] private bool _removable = true;

    [Header("지을 조건")]
    [Tooltip("이 건물이 있어야 지을 수 있다(예: 수리 시설 ← 조립기 Lv2). 비우면 조건 없음.")]
    [SerializeField] private BuildingDataSO _requires;

    [SerializeField, Min(1)] private int _requiresLevel = 1;

    [Tooltip("기지에 하나만.")]
    [SerializeField] private bool _unique;

    [Tooltip("플레이어마다 하나(지금 쓰는 건물 없음 — 출격 코어 건물이 센터타워로 바뀌며 빠졌다, 2026-12-14). 기록에 주인이 적힌다. 1인 플레이에서는 처음부터 서 있다(BaseBuilder 미리 세울 건물).")]
    [SerializeField] private bool _perPlayer;

    [Tooltip("안내가 이 건물을 가리킬 때 쓰는 자리 — 건설 창의 이 줄·그 분류 탭에 고리(PanelBuild). 없으면 None.")]
    [SerializeField] private TutorialTargetType _tutorialTarget;

    public int Id => _id;
    public int Order => _order;

    // 대표 그림 캐시 — 슬롯 그림은 플레이 중 안 바뀐다(창 Tools/Art Slots에서 바꾸면 다음 플레이).
    [NonSerialized] private bool _previewCached;
    [NonSerialized] private Sprite _previewSprite;
    [NonSerialized] private Color _previewColor;

    /// <summary>놓기 미리보기 그림 — 다 지은 몸의 그림. 없으면 null.</summary>
    public Sprite PreviewSprite(out Color color)
    {
        if (!_previewCached)
        {
            _previewSprite = _prefab != null ? _prefab.PreviewSprite(out _previewColor) : null;
            if (_previewSprite == null) _previewColor = Color.white;
            _previewCached = true;
        }

        color = _previewColor;
        return _previewSprite;
    }

    /// <summary>건설 창 칸 그림 — <see cref="_icon"/>, 없으면 미리보기 그림.</summary>
    public Sprite IconSprite(out Color color)
    {
        if (_icon != null) { color = Color.white; return _icon; }
        return PreviewSprite(out color);
    }
    public int Size => _size;
    public BuildingCategoryType Category => _category;
    public Building Prefab => _prefab;
    public int MaxLevel => _levels.Count;
    public float DemolishSeconds => _demolishSeconds;
    public bool Removable => _removable;
    public bool Rotatable => _rotatable;
    public bool OverReserved => _overReserved;
    public bool DragPlace => _size == 1 && (_rotatable || _dragPlace);

    /// <summary>밟고 지나다닌다(벨트) — 몸이 없어 막지도 맞지도 않는다.</summary>
    public bool IsWalkable => _overReserved;

    /// <summary>방벽 — 길만 막는다. 기지 규모 점수에 안 든다.</summary>
    public bool IsWall => _dragPlace && !_overReserved;
    public BuildingDataSO Requires => _requires;
    public int RequiresLevel => _requiresLevel;
    public bool Unique => _unique;
    public bool PerPlayer => _perPlayer;
    public TutorialTargetType TutorialTarget => _tutorialTarget;

    public string NameKey => $"building.{_id}.name";
    public string DisplayName => Localization.Get(NameKey, string.IsNullOrEmpty(_displayName) ? name : _displayName);

    /// <summary>그 레벨을 짓는 값(1부터). 없으면 null.</summary>
    public Level GetLevel(int level) => level >= 1 && level <= _levels.Count ? _levels[level - 1] : null;
}
