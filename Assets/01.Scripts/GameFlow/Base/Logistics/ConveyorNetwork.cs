using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 기지 씬의 <b>벨트 줄 찾기 + 표현</b>(1차). 기지 오브젝트에 <see cref="BaseBuilder"/>와 같이 둔다.
///
/// | 하는 일 | |
/// |---|---|
/// | 줄 찾기 | <see cref="BeltTracer"/> — 다 지은 칸만, 칸은 앞을 뺀 세 변에서 받는다. 출고함 건물(채굴기·제작소)에 받는 변이 닿은 칸에서 시작해 센터타워까지. 마주 보는 칸·고리·막힘은 끊김 |
/// | 거두기 | <see cref="_settleInterval"/>마다 <see cref="BaseState.SettleBelts"/>. 줄이 바뀔 때는 거둔 다음 바꾼다 |
/// | 표현 | 실린 것을 떠난·닿을 시각 사이로 칸 위에 그린다(아이템 월드 그림). 위치는 계산일 뿐 상태가 아니다 |
///
/// 줄 모양은 씬에서만 찾는다(격자·데이터가 씬에 있어서). 씬 밖에서 칸이 다 지어지면 다음에 씬에 들어올 때 이어진다.
/// 계획·공사 중 칸은 줄에 안 든다(그 앞에서 막힌 줄). 헐리는 중·부서진 칸이 든 줄은 쉰다(기지 상태가 본다).
/// </summary>
[DefaultExecutionOrder(110)]
public class ConveyorNetwork : MonoBehaviour
{
    [SerializeField] private BaseBuilder _builder;

    [Tooltip("거두는 간격(초). 표현용 — 결과는 간격과 무관하다.")]
    [SerializeField, Min(0.05f)] private float _settleInterval = 0.25f;

    [Tooltip("실린 것의 크기(유닛).")]
    [SerializeField, Min(0.05f)] private float _cargoSize = 0.6f;

    [Tooltip("실린 것 뒤의 받침(벨트 위에서 눈에 띄게). 크기 배율·색.")]
    [SerializeField, Min(1f)] private float _backScale = 1.25f;
    [SerializeField] private Color _backColor = new(0.08f, 0.08f, 0.1f, 0.85f);

    [Tooltip("아이템 그림이 없을 때.")]
    [SerializeField] private Sprite _fallbackSprite;

    [SerializeField] private string _sortingLayer = "Effect_Front";
    [SerializeField] private int _sortingOrder = 5;

    private readonly List<SpriteRenderer> _pool = new();
    private readonly List<SpriteRenderer> _backs = new();
    private bool _dirty = true;
    private float _nextSettle;

    private static BaseState State => BaseState.Current;

    private void Awake()
    {
        if (_builder == null) _builder = GetComponent<BaseBuilder>();
        if (_builder == null) _builder = FindAnyObjectByType<BaseBuilder>();
    }

    private void OnEnable()
    {
        BaseState.OnBuildingChangedEvent += MarkDirty;
        BaseState.OnBuildingRemovedEvent += MarkDirty;
        if (_builder != null) _builder.OnDirectionChangedEvent += MarkDirty;
    }

    private void OnDisable()
    {
        BaseState.OnBuildingChangedEvent -= MarkDirty;
        BaseState.OnBuildingRemovedEvent -= MarkDirty;
        if (_builder != null) _builder.OnDirectionChangedEvent -= MarkDirty;
    }

    private void MarkDirty(BuildingRecord _) => _dirty = true;

    private void Update()
    {
        if (_builder == null || _builder.Grid == null) return;

        if (_dirty)
        {
            _dirty = false;
            State.SettleBelts();
            Rebuild();
            _nextSettle = 0f;
        }

        if (Time.unscaledTime >= _nextSettle)
        {
            _nextSettle = Time.unscaledTime + _settleInterval;
            State.SettleBelts();
        }

        DrawCargo();
    }

    #region 줄 찾기

    private void Rebuild()
    {
        BuildGrid grid = _builder.Grid;
        List<BeltLine> lines = BeltTracer.Trace(State.Buildings, cell => State.Find(grid[cell]), KindOf);

        // 줄의 수치는 첫 칸의 것.
        for (int i = 0; i < lines.Count; i++)
        {
            Conveyor conveyor = ConveyorOf(State.Find(lines[i].tileIds[0]));
            if (conveyor == null) continue;
            lines[i].msPerTile = conveyor.MsPerTile;
            lines[i].periodMs = conveyor.PeriodMs;
        }

        State.SetBeltLines(lines);
    }

    private BeltNodeKind KindOf(BuildingRecord record)
    {
        Building prefab = PrefabOf(record);
        if (prefab == null) return BeltNodeKind.None;
        if (prefab.GetComponent<Conveyor>() != null) return BeltNodeKind.Belt;
        if (prefab.GetComponent<IBeltSource>() != null) return BeltNodeKind.Source;
        if (prefab.GetComponent<CenterTower>() != null) return BeltNodeKind.Sink;
        return BeltNodeKind.None;
    }

    private Conveyor ConveyorOf(BuildingRecord record)
    {
        Building prefab = PrefabOf(record);
        return prefab != null && prefab.TryGetComponent(out Conveyor c) ? c : null;
    }

    private Building PrefabOf(BuildingRecord record)
    {
        BuildingDataSO data = record != null ? _builder.FindData(record.dataId) : null;
        return data != null ? data.Prefab : null;
    }

    #endregion

    #region 표현

    private void DrawCargo()
    {
        BuildGrid grid = _builder.Grid;
        long now = WorldClock.NowMs;
        int used = 0;

        List<BeltLine> lines = State.BeltLines;
        for (int l = 0; l < lines.Count; l++)
        {
            BeltLine line = lines[l];
            for (int c = 0; c < line.cargo.Count; c++)
            {
                BeltCargo cargo = line.cargo[c];
                float t = Mathf.Clamp01((float)(now - cargo.departMs) / Mathf.Max(1f, cargo.arriveMs - cargo.departMs));

                // 막힌 줄 — 앞(먼저 실은 것)부터 끝 칸, 그 뒤 칸 … 가운데에 멈춰 선다.
                if (line.IsDeadEnd) t = Mathf.Min(t, (line.tileIds.Count - c - 0.5f) / Mathf.Max(1, line.tileIds.Count));
                if (!TryPointOn(grid, line, t, out Vector2 point)) continue;

                SpriteRenderer r = Get(used++);
                ItemDataSO data = cargo.stack.Resolve();
                Sprite sprite = data != null && data.WorldSprite != null ? data.WorldSprite : _fallbackSprite;

                // 그림이 없는 아이템도 보이게 — 흰 네모에 아이템마다 다른 색.
                r.sprite = sprite != null ? sprite : WhiteSprite();
                r.color = sprite != null ? Color.white : Color.HSVToRGB((cargo.stack.itemId * 0.137f) % 1f, 0.6f, 1f);
                r.transform.position = point;

                // 벨트 칸이 돈 방향과 무관하게 화면에 똑바로 — 카메라를 따라 돈다.
                Camera cam = Camera.main;
                r.transform.rotation = cam != null ? cam.transform.rotation : Quaternion.identity;

                float spriteSize = Mathf.Max(r.sprite.bounds.size.x, r.sprite.bounds.size.y);
                r.transform.localScale = Vector3.one * (_cargoSize / Mathf.Max(0.01f, spriteSize));
                r.enabled = true;

                SpriteRenderer back = _backs[used - 1];
                back.transform.position = point;
                back.transform.rotation = r.transform.rotation;
                back.transform.localScale = Vector3.one * (_cargoSize * _backScale);
                back.color = _backColor;
                back.enabled = true;
            }
        }

        for (int i = used; i < _pool.Count; i++)
        {
            _pool[i].enabled = false;
            _backs[i].enabled = false;
        }
    }

    // 칸마다 들어오는 변 → 가운데 → 나가는 변. 첫 칸은 등 뒤 변에서 들어온다.
    private bool TryPointOn(BuildGrid grid, BeltLine line, float t, out Vector2 point)
    {
        point = default;
        int count = line.tileIds.Count;
        if (count == 0) return false;

        float s = t * count;
        int index = Mathf.Min(count - 1, Mathf.FloorToInt(s));
        float frac = s - index;

        BuildingRecord tile = State.Find(line.tileIds[index]);
        if (tile == null) return false;

        BuildingRecord prev = index > 0 ? State.Find(line.tileIds[index - 1]) : null;
        Vector2 inStep = BuildingRecord.DirStep(prev != null ? prev.dir : EntryDir(grid, tile, line.sourceId));
        Vector2 outStep = BuildingRecord.DirStep(tile.dir);

        Vector2 center = grid.FootprintCenter(tile.cell, 1);
        float half = grid.CellSize * 0.5f;

        point = frac < 0.5f
            ? Vector2.Lerp(center - inStep * half, center, frac * 2f)
            : Vector2.Lerp(center, center + outStep * half, (frac - 0.5f) * 2f);
        return true;
    }

    // 첫 칸에 들어오는 방향 — 출발 건물이 닿은 변(등·왼쪽·오른쪽)의 반대쪽으로. 못 찾으면 칸 방향.
    private static int EntryDir(BuildGrid grid, BuildingRecord tile, int sourceId)
    {
        for (int k = 0; k < 3; k++)
        {
            int side = BeltTracer.InputSide(tile.dir, k);
            if (grid[tile.cell + BuildingRecord.DirStep(side)] == sourceId) return (side + 2) & 3;
        }

        return tile.dir;
    }

    private SpriteRenderer Get(int index)
    {
        while (_pool.Count <= index)
        {
            GameObject go = new($"BeltCargo_{_pool.Count}");
            go.transform.SetParent(transform, false);

            SpriteRenderer r = go.AddComponent<SpriteRenderer>();
            r.sortingLayerName = _sortingLayer;
            r.sortingOrder = _sortingOrder + 1;
            r.enabled = false;
            _pool.Add(r);

            GameObject backGo = new($"BeltCargoBack_{_backs.Count}");
            backGo.transform.SetParent(transform, false);

            SpriteRenderer back = backGo.AddComponent<SpriteRenderer>();
            back.sprite = WhiteSprite();
            back.sortingLayerName = _sortingLayer;
            back.sortingOrder = _sortingOrder;
            back.enabled = false;
            _backs.Add(back);
        }

        return _pool[index];
    }

    private static Sprite s_white;

    private static Sprite WhiteSprite()
    {
        if (s_white != null) return s_white;

        Texture2D tex = new(1, 1) { filterMode = FilterMode.Point };
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        s_white = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        return s_white;
    }

    #endregion
}
