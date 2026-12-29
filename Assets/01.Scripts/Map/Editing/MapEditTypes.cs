using System;

/// <summary>맵 문서의 층. 값 재사용 금지, 뒤에만 추가.</summary>
public enum MapLayerType : byte
{
    /// <summary>바닥 Id(<see cref="FloorDatabaseSO"/>) — 그림만.</summary>
    Floor = 0,

    /// <summary>지형(<see cref="TerrainType"/>) — 판정. Block은 칠할 수 없다.</summary>
    Terrain = 1,

    /// <summary>광석 자리 — 재료 아이템 Id, 0 = 없음.</summary>
    Ore = 2,

    /// <summary>표시 — 칸마다 하나(<see cref="MapMarkerType"/>).</summary>
    Marker = 3,
}

/// <summary>표시 층 한 칸의 종류. 값 재사용 금지, 뒤에만 추가.</summary>
public enum MapMarkerType : byte
{
    None = 0,
    Spawn = 1,
    Extraction = 2,
    Stronghold = 3,
    Interact = 4,
    Enemy = 5,
    Crate = 6,

    /// <summary>거점 핵심 자리 — 확보 의뢰(<see cref="ContractObjectiveType.Capture"/>)에서 핵심을 세우는 곳. 없으면 첫 거점 자리.</summary>
    CoreSite = 7,
}

/// <summary>편집 한 번의 결과 — 화면이 토스트를 고른다.</summary>
public enum MapEditResult : byte
{
    /// <summary>바뀌었다(기록 하나).</summary>
    Done = 0,

    /// <summary>바뀐 칸 없음 — 기록 안 남김.</summary>
    NoChange = 1,

    /// <summary>이 층·값에 이 도구는 안 된다(표시 찍기는 붓만, 채우기는 바닥·지형만, Block 칠하기, 크기·원점 범위 밖).</summary>
    NotSupported = 2,

    /// <summary>채우기·채운 사각형 영역이 <see cref="MapDocument.AreaLimit"/>보다 크다 — 아무것도 안 바뀜. 맵 전체는 새 맵·크기 바꾸기의 기본 칸으로.</summary>
    TooLarge = 3,

    /// <summary>자리 상한(<see cref="MapFile.MaxSpots"/>)에 걸려 일부만 — 바뀐 것은 기록됨.</summary>
    LimitReached = 4,
}

/// <summary>표시 한 칸. 적이면 유닛 Id 또는 소대 키, 상자면 카탈로그 키.</summary>
public struct MapMarker : IEquatable<MapMarker>
{
    public MapMarkerType Kind;
    public uint Unit;
    public int Count;
    public string Squad;
    public bool Boss;
    public string Crate;

    public static MapMarker Of(MapMarkerType kind) => new() { Kind = kind };

    public static MapMarker Enemy(uint unit, int count = 1, bool boss = false) =>
        new() { Kind = MapMarkerType.Enemy, Unit = unit, Count = count, Boss = boss };

    public static MapMarker SquadOf(string squad, bool boss = false) =>
        new() { Kind = MapMarkerType.Enemy, Squad = squad, Count = 1, Boss = boss };

    public static MapMarker CrateOf(string crate) => new() { Kind = MapMarkerType.Crate, Crate = crate };

    public bool Equals(MapMarker o) =>
        Kind == o.Kind && Unit == o.Unit && Count == o.Count && Boss == o.Boss
        && (Squad ?? string.Empty) == (o.Squad ?? string.Empty) && (Crate ?? string.Empty) == (o.Crate ?? string.Empty);

    public override bool Equals(object obj) => obj is MapMarker m && Equals(m);

    public override int GetHashCode() => ((int)Kind * 397) ^ (int)Unit ^ (Count << 8);
}

/// <summary>칠할 값 — 층 하나와 그 층의 값. 지우개 = <see cref="Erase"/>.</summary>
public struct MapPaint
{
    public MapLayerType Layer;

    /// <summary>바닥 Id 또는 <see cref="TerrainType"/>.</summary>
    public byte Value;
    /// <summary>지형 층 — 벽 모양 Id(<see cref="WallDatabaseSO"/>). 외벽·약한 벽만 뜻 있음, 나머지 0.</summary>
    public byte Wall;

    /// <summary>광석 재료 아이템 Id, 0 = 지움.</summary>
    public uint Ore;

    public MapMarker Marker;

    public static MapPaint Floor(byte floorId) => new() { Layer = MapLayerType.Floor, Value = floorId };
    /// <summary>지형 + 벽 모양. wall 생략 = 판정 기본 모양. 벽 아닌 판정이면 모양 0.</summary>
    public static MapPaint Terrain(TerrainType terrain, int wall = -1) => new()
    {
        Layer = MapLayerType.Terrain,
        Value = (byte)terrain,
        Wall = !WallDatabaseSO.IsStyled(terrain) ? (byte)0 : wall < 0 ? WallDatabaseSO.DefaultIdFor(terrain) : (byte)wall,
    };
    public static MapPaint OreOf(uint ore) => new() { Layer = MapLayerType.Ore, Ore = ore };
    public static MapPaint MarkerOf(MapMarker marker) => new() { Layer = MapLayerType.Marker, Marker = marker };

    /// <summary>층의 지운 값 — 바닥 0(기본), 지형 Floor(벽 걷기), 광석·표시 없음.</summary>
    public static MapPaint Erase(MapLayerType layer) => layer switch
    {
        MapLayerType.Floor => Floor(0),
        MapLayerType.Terrain => Terrain(TerrainType.Floor),
        MapLayerType.Ore => OreOf(0),
        _ => MarkerOf(MapMarker.Of(MapMarkerType.None)),
    };

    /// <summary>표시를 놓는 값(지우기 아님) — 칸 하나씩만 찍는다.</summary>
    public bool PlacesMarker => Layer == MapLayerType.Marker && Marker.Kind != MapMarkerType.None;
}

/// <summary>맵 에디터 화면의 도구(저장 안 함 — 화면 상태). 값 재사용 금지, 뒤에만 추가.</summary>
public enum MapToolType : byte
{
    /// <summary>붓 1~7 — 끌면 한 획.</summary>
    Brush = 0,

    /// <summary>채우기 — 바닥·지형만.</summary>
    Fill = 1,

    /// <summary>선 — 누른 칸에서 뗀 칸까지, 붓 크기.</summary>
    Line = 2,

    /// <summary>사각형 테두리 한 칸.</summary>
    Rect = 3,

    /// <summary>채운 사각형.</summary>
    FilledRect = 4,

    /// <summary>스포이트 — 칸 값을 칠 값으로 고른다.</summary>
    Picker = 5,

    /// <summary>지우개 — 붓 크기로 그 층의 지운 값.</summary>
    Eraser = 6,
}
