using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 테크트리 편집기 — <c>Tools/Tech Tree</c>. 노드(<see cref="TechNodeSO"/>)를 페이지별 캔버스에서 만들고·옮기고·잇는다. 값은 오른쪽 인스펙터.
///
/// | 조작 | |
/// |---|---|
/// | 빈 곳 우클릭 | 노드 생성(<c>Resources/Tech/{페이지}/</c>, Id = 가장 큰 것 + 1) |
/// | 노드 끌기 | 옮김. y는 줄(<see cref="RowHeight"/>)에 붙고(줄 = tier), x는 다른 노드 가운데에 가까우면 붙는다(보조선) — 아니면 10칸 |
/// | 자동 정렬 | 이 페이지 — 줄마다 선행 평균 x 순으로 겹치지 않게 늘어놓는다 |
/// | 노드 아래 점 → 다른 노드 | 선행 추가(아래 노드가 위 노드를 선행으로) |
/// | 노드 우클릭 | 삭제(다른 노드의 선행에서도 뺀다) |
/// | 선 우클릭 | 끊기 |
/// | 가운데 버튼·Alt+끌기 | 캔버스 이동, 휠 = 확대 |
/// | 검사 | Id 중복·순환·배리어 수·선행 줄·빈 효과·같은 것을 두 노드가 여는 것 |
///
/// 다른 페이지 선행은 인스펙터에서 고른다 — 캔버스에는 노드 위 꼬리표로 보인다.
/// </summary>
public class TechTreeWindow : EditorWindow
{
    private const string Root = "Assets/Resources/Tech";
    public const float RowHeight = 140f;
    // 연구 창 노드 견본(PanelResearch NodeTemplate)과 같은 크기 — 편집기에서 맞춘 간격이 게임에서도 같다.
    private static readonly Vector2 NodeSize = new(180f, 68f);
    private const float SnapDistance = 14f;
    private const float LayoutGap = 40f;
    private const float InspectorWidth = 380f;

    private TechPageType _page;
    private Vector2 _pan = new(40f, 40f);
    private float _zoom = 1f;

    private readonly List<TechNodeSO> _nodes = new();
    private TechNodeSO _selected;
    private TechNodeSO _dragging;
    private Vector2 _dragOffset;
    private TechNodeSO _linkFrom;
    private bool _panning;
    private float? _guideX; // 끄는 중 맞춘 가운데 x(캔버스 좌표)

    private Editor _inspector;
    private Vector2 _inspectorScroll;
    private string _report;
    private Vector2 _reportScroll;

    private GUIStyle _nodeStyle;
    private GUIStyle _tagStyle;

    [MenuItem("Tools/Tech Tree")]
    public static void Open() => GetWindow<TechTreeWindow>("Tech Tree").Show();

    private void OnEnable()
    {
        Reload();
        Undo.undoRedoPerformed += Repaint;
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= Repaint;
        if (_inspector != null) DestroyImmediate(_inspector);
    }

    private void OnProjectChange() => Reload();

    private void Reload()
    {
        _nodes.Clear();
        foreach (string guid in AssetDatabase.FindAssets("t:TechNodeSO", new[] { "Assets" }))
        {
            TechNodeSO node = AssetDatabase.LoadAssetAtPath<TechNodeSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (node != null) _nodes.Add(node);
        }

        _nodes.Sort((a, b) => a.Id.CompareTo(b.Id));
        TechNodeSO.EditorInvalidate();
        TechEffects.InvalidateAssets();
        Repaint();
    }

    private void OnGUI()
    {
        EnsureStyles();

        DrawToolbar();

        Rect canvas = new(0f, EditorGUIUtility.singleLineHeight + 6f, position.width - InspectorWidth, position.height - EditorGUIUtility.singleLineHeight - 6f);
        Rect side = new(position.width - InspectorWidth, canvas.y, InspectorWidth, canvas.height);

        DrawCanvas(canvas);
        DrawSide(side);
    }

    private void EnsureStyles()
    {
        if (_nodeStyle != null) return;

        _nodeStyle = new GUIStyle(EditorStyles.helpBox) { alignment = TextAnchor.MiddleCenter, fontSize = 11, richText = true, wordWrap = true };
        _tagStyle = new GUIStyle(EditorStyles.miniLabel) { richText = true, alignment = TextAnchor.LowerLeft };
    }

    #region 위

    private void DrawToolbar()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            foreach (TechPageType page in System.Enum.GetValues(typeof(TechPageType)))
            {
                bool on = GUILayout.Toggle(_page == page, $"{page} ({CountOn(page)})", EditorStyles.toolbarButton, GUILayout.Width(130f));
                if (on && _page != page) { _page = page; _selected = null; }
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("자동 정렬", EditorStyles.toolbarButton, GUILayout.Width(70f))) AutoLayout();
            if (GUILayout.Button("검사", EditorStyles.toolbarButton, GUILayout.Width(60f))) Validate();
            if (GUILayout.Button("새로고침", EditorStyles.toolbarButton, GUILayout.Width(70f))) Reload();
            if (GUILayout.Button("가운데로", EditorStyles.toolbarButton, GUILayout.Width(70f))) { _pan = new Vector2(40f, 40f); _zoom = 1f; }
        }
    }

    private int CountOn(TechPageType page)
    {
        int n = 0;
        for (int i = 0; i < _nodes.Count; i++) if (_nodes[i] != null && _nodes[i].Page == page) n++;
        return n;
    }

    #endregion

    #region 캔버스

    private Vector2 ToScreen(Vector2 p, Rect canvas) => canvas.position + _pan + p * _zoom;
    private Vector2 ToCanvas(Vector2 s, Rect canvas) => (s - canvas.position - _pan) / _zoom;

    private Rect NodeRect(TechNodeSO node, Rect canvas) => new(ToScreen(node.Position, canvas), NodeSize * _zoom);

    private Vector2 PortOf(TechNodeSO node, Rect canvas)
    {
        Rect r = NodeRect(node, canvas);
        return new Vector2(r.center.x, r.yMax);
    }

    private void DrawCanvas(Rect canvas)
    {
        EditorGUI.DrawRect(canvas, new Color(0.16f, 0.16f, 0.17f));

        GUI.BeginClip(canvas);
        Rect local = new(0f, 0f, canvas.width, canvas.height);

        // 줄 띠.
        int maxTier = 0;
        for (int i = 0; i < _nodes.Count; i++) if (_nodes[i] != null && _nodes[i].Page == _page) maxTier = Mathf.Max(maxTier, _nodes[i].Tier);
        for (int t = 0; t <= maxTier + 1; t++)
        {
            float y = _pan.y + (t * RowHeight - 20f) * _zoom;
            Rect band = new(0f, y, local.width, RowHeight * _zoom);
            if (t % 2 == 0) EditorGUI.DrawRect(band, new Color(1f, 1f, 1f, 0.025f));
            GUI.Label(new Rect(4f, y + 2f, 80f, 16f), $"줄 {t}", EditorStyles.miniLabel);
        }

        // 보조선 — 끄는 노드의 가운데가 다른 노드 가운데에 붙었을 때.
        if (_dragging != null && _guideX.HasValue)
        {
            float gx = ToScreen(new Vector2(_guideX.Value, 0f), local).x;
            EditorGUI.DrawRect(new Rect(gx - 0.5f, 0f, 1f, local.height), new Color(0.4f, 0.9f, 1f, 0.7f));
        }

        // 선 — 게임 연구 창과 같은 꺾인 선(아래 가운데 → 가운데 높이 → 위 가운데).
        Handles.BeginGUI();
        for (int i = 0; i < _nodes.Count; i++)
        {
            TechNodeSO node = _nodes[i];
            if (node == null || node.Page != _page) continue;

            foreach (TechPrereq p in node.Prereqs)
            {
                if (p.node == null || p.node.Page != _page) continue;
                Vector3[] path = EdgePath(p.node, node, local);
                bool related = _selected != null && (node == _selected || p.node == _selected);
                Handles.color = related ? new Color(1f, 0.85f, 0.4f)
                    : p.level > 1 ? new Color(1f, 0.6f, 0.3f) : new Color(0.7f, 0.75f, 0.8f, _selected != null ? 0.45f : 1f);
                Handles.DrawAAPolyLine(related ? 4f : 3f, path);
                Vector3 tip = path[path.Length - 1];
                Handles.DrawAAConvexPolygon(tip, tip + new Vector3(-5f, -8f), tip + new Vector3(5f, -8f));
                if (p.level > 1) GUI.Label(new Rect((Vector2)path[2] + new Vector2(4f, -16f), new Vector2(30f, 16f)), $"≥{p.level}", EditorStyles.miniBoldLabel);
            }
        }

        if (_linkFrom != null)
        {
            Handles.color = Color.yellow;
            Handles.DrawAAPolyLine(3f, PortOf(_linkFrom, local), Event.current.mousePosition);
            Repaint();
        }
        Handles.EndGUI();

        // 노드.
        for (int i = 0; i < _nodes.Count; i++)
        {
            TechNodeSO node = _nodes[i];
            if (node == null || node.Page != _page) continue;
            DrawNode(node, local);
        }

        HandleCanvasEvents(local);
        GUI.EndClip();
    }

    private Vector3[] EdgePath(TechNodeSO from, TechNodeSO to, Rect canvas)
    {
        Vector2 a = PortOf(from, canvas);
        Rect r = NodeRect(to, canvas);
        Vector2 b = new(r.center.x, r.yMin);
        float midY = (a.y + b.y) * 0.5f;
        return new Vector3[] { a, new Vector2(a.x, midY), new Vector2(b.x, midY), b };
    }

    private void DrawNode(TechNodeSO node, Rect canvas)
    {
        Rect r = NodeRect(node, canvas);

        Color bg = node.IsBarrier ? new Color(0.45f, 0.25f, 0.25f) : new Color(0.25f, 0.3f, 0.4f);
        if (node == _selected) bg = Color.Lerp(bg, new Color(1f, 0.8f, 0.3f), 0.45f);
        EditorGUI.DrawRect(r, bg);
        EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 2f), new Color(0f, 0f, 0f, 0.4f));

        string barrier = node.IsBarrier ? $"  ◆앞 줄 {node.BarrierCount}" : "";
        GUI.Label(r, $"<b>{node.DisplayName}</b>\n<size=9>#{node.Id} · {node.MaxLevel}단계{barrier}</size>", _nodeStyle);

        // 다른 페이지 선행 꼬리표.
        float y = r.y - 14f;
        foreach (TechPrereq p in node.Prereqs)
        {
            if (p.node == null || p.node.Page == _page) continue;
            GUI.Label(new Rect(r.x, y, 260f, 14f), $"<color=#9fd0ff>← {p.node.Page}: {p.node.DisplayName}{(p.level > 1 ? $" ≥{p.level}" : "")}</color>", _tagStyle);
            y -= 13f;
        }

        // 잇기 점.
        Vector2 port = PortOf(node, canvas);
        EditorGUI.DrawRect(new Rect(port.x - 5f, port.y - 5f, 10f, 10f), new Color(1f, 0.85f, 0.4f));
    }

    private TechNodeSO NodeAt(Vector2 mouse, Rect canvas)
    {
        for (int i = _nodes.Count - 1; i >= 0; i--)
        {
            TechNodeSO node = _nodes[i];
            if (node != null && node.Page == _page && NodeRect(node, canvas).Contains(mouse)) return node;
        }
        return null;
    }

    private TechNodeSO PortAt(Vector2 mouse, Rect canvas)
    {
        for (int i = _nodes.Count - 1; i >= 0; i--)
        {
            TechNodeSO node = _nodes[i];
            if (node != null && node.Page == _page && (PortOf(node, canvas) - mouse).sqrMagnitude < 64f) return node;
        }
        return null;
    }

    private void HandleCanvasEvents(Rect canvas)
    {
        Event e = Event.current;
        if (!canvas.Contains(e.mousePosition) && e.type != EventType.MouseUp && e.type != EventType.MouseDrag) return;

        switch (e.type)
        {
            case EventType.ScrollWheel:
            {
                Vector2 before = ToCanvas(e.mousePosition, canvas);
                _zoom = Mathf.Clamp(_zoom - e.delta.y * 0.03f, 0.4f, 1.6f);
                _pan += (ToScreen(before, canvas) - e.mousePosition) * -1f;
                e.Use();
                break;
            }

            case EventType.MouseDown:
                if (e.button == 2 || (e.button == 0 && e.alt)) { _panning = true; e.Use(); break; }

                if (e.button == 0)
                {
                    TechNodeSO port = PortAt(e.mousePosition, canvas);
                    if (port != null) { _linkFrom = port; e.Use(); break; }

                    TechNodeSO hit = NodeAt(e.mousePosition, canvas);
                    Select(hit);
                    if (hit != null)
                    {
                        _dragging = hit;
                        _dragOffset = hit.Position - ToCanvas(e.mousePosition, canvas);
                        Undo.RecordObject(hit, "Move Tech Node");
                    }
                    e.Use();
                }
                else if (e.button == 1)
                {
                    TechNodeSO hit = NodeAt(e.mousePosition, canvas);
                    if (hit != null) NodeMenu(hit);
                    else if (!EdgeMenu(e.mousePosition, canvas)) CanvasMenu(ToCanvas(e.mousePosition, canvas));
                    e.Use();
                }
                break;

            case EventType.MouseDrag:
                if (_panning) { _pan += e.delta; e.Use(); Repaint(); break; }
                if (_dragging != null)
                {
                    _dragging.EditorSetPosition(Snap(_dragging, ToCanvas(e.mousePosition, canvas) + _dragOffset));
                    e.Use();
                    Repaint();
                }
                break;

            case EventType.MouseUp:
                if (_panning) { _panning = false; e.Use(); break; }

                if (_dragging != null)
                {
                    SetTier(_dragging, Mathf.Max(0, Mathf.RoundToInt(_dragging.Position.y / RowHeight)));
                    EditorUtility.SetDirty(_dragging);
                    _dragging = null;
                    _guideX = null;
                    e.Use();
                    Repaint();
                }

                if (_linkFrom != null)
                {
                    TechNodeSO to = NodeAt(e.mousePosition, canvas);
                    if (to != null && to != _linkFrom) AddPrereq(to, _linkFrom);
                    _linkFrom = null;
                    e.Use();
                    Repaint();
                }
                break;
        }
    }

    // y = 줄에 붙인다. x = 다른 노드 가운데에 SnapDistance 안이면 그 가운데, 아니면 10칸.
    private Vector2 Snap(TechNodeSO node, Vector2 p)
    {
        float y = Mathf.Max(0, Mathf.RoundToInt(p.y / RowHeight)) * RowHeight;
        float center = p.x + NodeSize.x * 0.5f;

        _guideX = null;
        float best = SnapDistance;
        for (int i = 0; i < _nodes.Count; i++)
        {
            TechNodeSO other = _nodes[i];
            if (other == null || other == node || other.Page != _page) continue;
            float c = other.Position.x + NodeSize.x * 0.5f;
            if (Mathf.Abs(c - center) < best) { best = Mathf.Abs(c - center); _guideX = c; }
        }

        float x = _guideX.HasValue ? _guideX.Value - NodeSize.x * 0.5f : Mathf.Round(p.x / 10f) * 10f;
        return new Vector2(Mathf.Max(0f, x), y);
    }

    /// <summary>
    /// 이 페이지만. 줄(tier)마다 — 0줄은 지금 x 순, 그 뒤 줄은 같은 페이지 선행 가운데의 평균(없으면 지금 x) 순.
    /// 원하는 x에 놓되 앞 노드와 <see cref="LayoutGap"/>만큼 띄운다. 끝에 왼쪽 끝을 0에 맞춘다.
    /// </summary>
    private void AutoLayout()
    {
        List<TechNodeSO> page = new();
        int maxTier = 0;
        for (int i = 0; i < _nodes.Count; i++)
        {
            if (_nodes[i] == null || _nodes[i].Page != _page) continue;
            page.Add(_nodes[i]);
            maxTier = Mathf.Max(maxTier, _nodes[i].Tier);
        }
        if (page.Count == 0) return;

        Undo.RecordObjects(page.ToArray(), "Auto Layout Tech Tree");

        float step = NodeSize.x + LayoutGap;
        Dictionary<TechNodeSO, float> x = new();
        for (int t = 0; t <= maxTier; t++)
        {
            List<(TechNodeSO node, float want)> row = new();
            foreach (TechNodeSO node in page)
            {
                if (node.Tier != t) continue;

                float sum = 0f; int n = 0;
                foreach (TechPrereq p in node.Prereqs)
                    if (p.node != null && x.TryGetValue(p.node, out float px)) { sum += px; n++; }
                row.Add((node, n > 0 ? sum / n : node.Position.x));
            }

            row.Sort((a, b) => a.want != b.want ? a.want.CompareTo(b.want) : a.node.Id.CompareTo(b.node.Id));

            // 겹치지 않게 밀고, 민 만큼 줄 전체를 되돌려 원하는 자리 평균에 맞춘다.
            float[] placed = new float[row.Count];
            float drift = 0f;
            for (int i = 0; i < row.Count; i++)
            {
                placed[i] = i == 0 ? row[i].want : Mathf.Max(row[i].want, placed[i - 1] + step);
                drift += placed[i] - row[i].want;
            }
            drift /= Mathf.Max(1, row.Count);
            for (int i = 0; i < row.Count; i++) x[row[i].node] = Mathf.Round((placed[i] - drift) / 10f) * 10f;
        }

        float min = float.MaxValue;
        foreach (float v in x.Values) min = Mathf.Min(min, v);
        foreach (TechNodeSO node in page)
        {
            node.EditorSetPosition(new Vector2(x[node] - min, node.Tier * RowHeight));
            EditorUtility.SetDirty(node);
        }

        AssetDatabase.SaveAssets();
        Repaint();
    }

    private static void SetTier(TechNodeSO node, int tier)
    {
        SerializedObject so = new(node);
        so.FindProperty("_tier").intValue = tier;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private void AddPrereq(TechNodeSO node, TechNodeSO from)
    {
        foreach (TechPrereq p in node.Prereqs) if (p.node == from) return;
        if (DependsOn(from, node)) { ShowNotification(new GUIContent("순환이 생깁니다")); return; }

        Undo.RecordObject(node, "Link Tech Node");
        node.EditorPrereqs.Add(new TechPrereq { node = from, level = 1 });
        EditorUtility.SetDirty(node);
        TechEffects.InvalidateAssets();
    }

    // a가 (선행을 거슬러) b에 닿는가.
    private static bool DependsOn(TechNodeSO a, TechNodeSO b)
    {
        Stack<TechNodeSO> stack = new();
        HashSet<TechNodeSO> seen = new();
        stack.Push(a);
        while (stack.Count > 0)
        {
            TechNodeSO n = stack.Pop();
            if (n == b) return true;
            if (n == null || !seen.Add(n)) continue;
            foreach (TechPrereq p in n.Prereqs) stack.Push(p.node);
        }
        return false;
    }

    private void NodeMenu(TechNodeSO node)
    {
        GenericMenu menu = new();
        menu.AddItem(new GUIContent("삭제"), false, () => Delete(node));
        menu.AddItem(new GUIContent("에셋 위치 보기"), false, () => EditorGUIUtility.PingObject(node));
        menu.ShowAsContext();
    }

    private bool EdgeMenu(Vector2 mouse, Rect canvas)
    {
        for (int i = 0; i < _nodes.Count; i++)
        {
            TechNodeSO node = _nodes[i];
            if (node == null || node.Page != _page) continue;

            for (int k = 0; k < node.Prereqs.Count; k++)
            {
                TechNodeSO from = node.Prereqs[k].node;
                if (from == null || from.Page != _page) continue;

                Vector3[] path = EdgePath(from, node, canvas);
                bool near = false;
                for (int s = 0; s < path.Length - 1; s++) near |= HandleUtility.DistancePointLine(mouse, path[s], path[s + 1]) <= 6f;
                if (!near) continue;

                int index = k;
                GenericMenu menu = new();
                menu.AddItem(new GUIContent($"끊기: {from.DisplayName} → {node.DisplayName}"), false, () =>
                {
                    Undo.RecordObject(node, "Unlink Tech Node");
                    node.EditorPrereqs.RemoveAt(index);
                    EditorUtility.SetDirty(node);
                    TechEffects.InvalidateAssets();
                });
                menu.ShowAsContext();
                return true;
            }
        }

        return false;
    }

    private void CanvasMenu(Vector2 at)
    {
        GenericMenu menu = new();
        menu.AddItem(new GUIContent("노드 생성"), false, () => Create(at, barrier: false));
        menu.AddItem(new GUIContent("배리어 노드 생성"), false, () => Create(at, barrier: true));
        menu.ShowAsContext();
    }

    private void Create(Vector2 at, bool barrier)
    {
        int id = 1;
        for (int i = 0; i < _nodes.Count; i++) if (_nodes[i] != null) id = Mathf.Max(id, _nodes[i].Id + 1);

        string folder = $"{Root}/{_page}";
        if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets/Resources", "Tech");
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Root, _page.ToString());

        TechNodeSO node = CreateInstance<TechNodeSO>();
        node.EditorSetId(id);
        Vector2 p = new(Mathf.Round(at.x / 10f) * 10f, Mathf.Max(0, Mathf.RoundToInt(at.y / RowHeight)) * RowHeight);
        node.EditorSetPosition(p);

        string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/Tech_{id:000}.asset");
        AssetDatabase.CreateAsset(node, path);

        SerializedObject so = new(node);
        so.FindProperty("_page").enumValueIndex = (int)_page;
        so.FindProperty("_tier").intValue = Mathf.Max(0, Mathf.RoundToInt(p.y / RowHeight));
        so.FindProperty("_displayName").stringValue = barrier ? "새 배리어" : "새 노드";
        if (barrier) so.FindProperty("_barrierCount").intValue = 2;
        so.ApplyModifiedPropertiesWithoutUndo();

        AssetDatabase.SaveAssets();
        Reload();
        Select(node);
    }

    private void Delete(TechNodeSO node)
    {
        if (!EditorUtility.DisplayDialog("노드 삭제", $"{node.DisplayName} (#{node.Id})를 지웁니다. 다른 노드의 선행에서도 빠집니다. Id는 다시 쓰지 않습니다.", "삭제", "취소")) return;

        for (int i = 0; i < _nodes.Count; i++)
        {
            TechNodeSO other = _nodes[i];
            if (other == null || other == node) continue;
            if (other.EditorPrereqs.RemoveAll(p => p.node == node) > 0) EditorUtility.SetDirty(other);
        }

        if (_selected == node) Select(null);
        AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(node));
        AssetDatabase.SaveAssets();
        Reload();
    }

    #endregion

    #region 오른쪽

    private void Select(TechNodeSO node)
    {
        _selected = node;
        if (_inspector != null) DestroyImmediate(_inspector);
        _inspector = node != null ? Editor.CreateEditor(node) : null;
        Repaint();
    }

    private void DrawSide(Rect side)
    {
        GUILayout.BeginArea(side, EditorStyles.helpBox);

        if (_selected != null && _inspector != null)
        {
            _inspectorScroll = EditorGUILayout.BeginScrollView(_inspectorScroll, GUILayout.ExpandHeight(true));
            EditorGUI.BeginChangeCheck();
            _inspector.OnInspectorGUI();
            if (EditorGUI.EndChangeCheck()) TechEffects.InvalidateAssets();
            EditorGUILayout.EndScrollView();
        }
        else
        {
            EditorGUILayout.HelpBox("노드를 고르세요.\n빈 곳 우클릭 = 생성, 노드 아래 점을 끌어 다른 노드에 놓기 = 선행.", MessageType.Info);
            GUILayout.FlexibleSpace();
        }

        if (!string.IsNullOrEmpty(_report))
        {
            EditorGUILayout.LabelField("검사 결과", EditorStyles.boldLabel);
            _reportScroll = EditorGUILayout.BeginScrollView(_reportScroll, GUILayout.Height(160f));
            EditorGUILayout.HelpBox(_report, MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        GUILayout.EndArea();
    }

    #endregion

    #region 검사

    private void Validate()
    {
        List<string> problems = new();
        Dictionary<int, TechNodeSO> ids = new();
        Dictionary<Object, TechNodeSO> opens = new();

        foreach (TechNodeSO node in _nodes)
        {
            if (node == null) continue;
            string name = $"#{node.Id} {node.DisplayName}";

            if (ids.TryGetValue(node.Id, out TechNodeSO other)) problems.Add($"Id 중복: {name} / {other.name}");
            else ids[node.Id] = node;

            foreach (TechPrereq p in node.Prereqs)
            {
                if (p.node == null) { problems.Add($"{name}: 빈 선행"); continue; }
                if (p.node == node || DependsOn(p.node, node)) problems.Add($"{name}: 순환 ({p.node.DisplayName})");
                if (p.node.Page == node.Page && p.node.Tier >= node.Tier) problems.Add($"{name}: 선행 {p.node.DisplayName}이 같은 줄이나 뒤 줄");
                if (p.level > p.node.MaxLevel) problems.Add($"{name}: 선행 {p.node.DisplayName} 단계 {p.level} > 최대 {p.node.MaxLevel}");
            }

            if (node.IsBarrier)
            {
                int before = 0;
                foreach (TechNodeSO n in _nodes) if (n != null && n.Page == node.Page && n.Tier < node.Tier) before++;
                if (node.BarrierCount > before) problems.Add($"{name}: 배리어 {node.BarrierCount} > 앞 줄 노드 {before}개");
            }

            if (node.MaxLevel == 0) problems.Add($"{name}: 단계가 없다");

            for (int l = 1; l <= node.MaxLevel; l++)
            {
                TechLevel level = node.GetLevel(l);
                bool any = false;
                foreach (TechEffect fx in level.effects)
                {
                    if (fx.type == TechEffectType.None) continue;
                    any = true;

                    Object target = fx.type == TechEffectType.Recipe ? fx.recipe : fx.type == TechEffectType.Building ? fx.building : null;
                    if ((fx.type == TechEffectType.Recipe || fx.type == TechEffectType.Building) && target == null) problems.Add($"{name} {l}단계: 대상이 빈 효과");
                    if (target != null)
                    {
                        Object key = target;
                        if (fx.type == TechEffectType.Building && fx.buildingLevel > 1) key = null; // 레벨별은 아래에서
                        if (key != null && opens.TryGetValue(key, out TechNodeSO first) && first != node) problems.Add($"{name}: {target.name}을 {first.DisplayName}도 연다(먼저 것만 쓴다)");
                        else if (key != null) opens[key] = node;
                    }
                }

                if (!any) problems.Add($"{name} {l}단계: 효과 없음");
            }
        }

        _report = problems.Count == 0 ? $"문제 없음 — 노드 {_nodes.Count}개" : string.Join("\n", problems);
        if (problems.Count > 0) Debug.LogWarning("[TechTree] 검사\n" + _report);
        Repaint();
    }

    #endregion
}

/// <summary>효과 한 줄 — 종류에 맞는 칸만 보인다.</summary>
[CustomPropertyDrawer(typeof(TechEffect))]
public class TechEffectDrawer : PropertyDrawer
{
    private static float Line => EditorGUIUtility.singleLineHeight + 2f;

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        TechEffectType type = (TechEffectType)property.FindPropertyRelative("type").enumValueIndex;
        int lines = type switch
        {
            TechEffectType.Building => 3,
            TechEffectType.Upgrade => 3,
            TechEffectType.AgentStat or TechEffectType.WeaponStat => 4,
            TechEffectType.None => 1,
            _ => 2,
        };
        return lines * Line;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        Rect r = new(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        SerializedProperty typeProp = property.FindPropertyRelative("type");
        EditorGUI.PropertyField(r, typeProp, new GUIContent("효과"));
        TechEffectType type = (TechEffectType)typeProp.enumValueIndex;

        void Field(string name, string text)
        {
            r.y += Line;
            EditorGUI.PropertyField(r, property.FindPropertyRelative(name), new GUIContent(text), true);
        }

        switch (type)
        {
            case TechEffectType.Recipe: Field("recipe", "제작법"); break;
            case TechEffectType.Building: Field("building", "건물"); Field("buildingLevel", "레벨(1 = 짓기)"); break;
            case TechEffectType.Upgrade: Field("upgrade", "개량(비우면 전부)"); Field("upgradeLevel", "단계까지"); break;
            case TechEffectType.AgentStat:
                Field("agent.type", "기체 수치"); Field("agent.mode", "방식"); Field("agent.value", "값");
                break;
            case TechEffectType.WeaponStat:
                Field("weapon.type", "무기 수치"); Field("weapon.mode", "방식"); Field("weapon.value", "값");
                break;
            case TechEffectType.CraftTime: Field("permille", "천분율(50 = 5%)"); break;
        }
    }
}
