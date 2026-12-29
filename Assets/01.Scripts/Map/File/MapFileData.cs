using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맵 파일(<see cref="MapFile"/>) 한 장을 메모리에 푼 것. 에셋 참조 없이 안정 Id만 든다 — 아이템 Id(유닛·광석), 이름 키(소대·상자·바닥·벽 모양).
/// 실행용 <see cref="MapDataSO"/>로 바꾸는 일은 <see cref="MapFileConvert"/>. 층은 행 우선 바이트, 칸 좌표는 0부터(왼쪽 아래).
/// </summary>
public class MapFileData
{
    public struct EnemySpot
    {
        public Vector2Int Cell;

        /// <summary>유닛 아이템 Id. 소대 자리면 0.</summary>
        public uint Unit;

        public int Count;

        /// <summary>소대 편성 키(<see cref="MapRefCatalogSO"/>). 아니면 빈 문자열.</summary>
        public string Squad;

        public bool Boss;
    }

    public struct OreSpot
    {
        public Vector2Int Cell;
        public uint Ore;
    }

    public struct CrateSpot
    {
        public Vector2Int Cell;
        public string Crate;
    }

    public string Name = string.Empty;
    public int Width;
    public int Height;
    public Vector2Int Origin;
    public PatrolShapeType SquadPatrolShape = PatrolShapeType.Ring;
    public int SquadPatrolRadius = 12;

    /// <summary><see cref="TerrainType"/> 바이트, 길이 = 칸 수.</summary>
    public byte[] Terrain = Array.Empty<byte>();

    /// <summary>바닥 Id, 길이 = 칸 수 또는 0(바닥 층 없음 = 전부 0).</summary>
    public byte[] Floor = Array.Empty<byte>();

    /// <summary>파일이 쓴 바닥 Id → 키. 다른 판의 표와 Id가 어긋나도 키로 다시 찾는다.</summary>
    public readonly Dictionary<byte, string> FloorKeys = new();

    /// <summary>벽 모양 Id(<see cref="WallDefSO"/>), 길이 = 칸 수 또는 0(벽 층 없음 = 판정별 기본). 벽 아닌 칸 값은 뜻 없음.</summary>
    public byte[] Wall = Array.Empty<byte>();

    /// <summary>파일이 쓴 벽 모양 Id → 키.</summary>
    public readonly Dictionary<byte, string> WallKeys = new();

    public readonly List<Vector2Int> Spawns = new();
    public readonly List<Vector2Int> Extractions = new();
    public readonly List<Vector2Int> Strongholds = new();
    public readonly List<Vector2Int> Interacts = new();
    public readonly List<Vector2Int> CoreSites = new();
    public readonly List<EnemySpot> Enemies = new();
    public readonly List<OreSpot> Ores = new();
    public readonly List<CrateSpot> Crates = new();

    public int CellCount => Width * Height;
    public bool Contains(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < Width && c.y < Height;
}
