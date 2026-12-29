#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// [개발] UI 확인 씬(<c>00.Scenes/Dev/UICheckScene</c>) — 창을 목록에서 하나씩 켜 보고, UI 클립을 <see cref="UIAnimationPlayer"/>로 틀어 본다.
/// 창은 게임과 같은 길로 연다: 캔버스 안 창 = 그 인스턴스 <see cref="UIPanelBase.Show"/>, 주둔지 창 = <see cref="GarrisonUILoader.Get{T}"/>.
/// 가짜 데이터 = 이 실행의 새 <see cref="BaseState"/>(저장을 안 읽는다)에 재료만 채운다. 저장은 <see cref="SaveSystem.DisableForDevScene"/>로 끈다.
/// 에디터 전용 — 빌드에 안 들어가고, 게임 씬에는 이 컴포넌트가 없다. 목록은 IMGUI(프리팹·그림 없이).
/// </summary>
public class UICheckController : MonoBehaviour
{
    private enum EntryKind { CanvasPanel, LoaderPanel, Codex, Hud }

    private sealed class Entry
    {
        public string name;
        public EntryKind kind;
        public UIPanelBase panel;   // CanvasPanel
        public Type type;           // LoaderPanel
        public GameObject prefab;   // Hud
        public int errors = -1;     // 열 때 새로 찍힌 에러 수(-1 = 아직 안 엶)
        public int visible = -1;    // 1초 뒤 보였나(1/0) — 대상이 없으면 스스로 숨는 창이 있다
    }

    private const string ClipFolder = "Assets/04.Animations/UI"; // LegacyClipTools.AutoLegacyFolder
    private const float ListWidth = 300f;

    [Tooltip("UI 클립 틀어보기 대상(RectTransform·CanvasGroup·Image + UIAnimationPlayer). 클립은 뿌리 경로(\"\")를 건드리는 것이 맞는다.")]
    [SerializeField] private UIAnimationPlayer _sample;

    [Tooltip("가짜 재료 — 기지 창고에 재료마다 넣을 개수.")]
    [SerializeField] private int _fakeMaterialCount = 200;

    private readonly List<Entry> _entries = new();
    private readonly List<AnimationClip> _clips = new();
    private AnimationClip _samplePulse;
    private Entry _open;
    private GameObject _openHud;
    private Vector2 _scroll;
    private string _status = "";
    private int _errorCount;
    private bool _showList = true;

    private void Awake()
    {
        SaveSystem.DisableForDevScene();
        Application.logMessageReceived += HandleLog;
    }

    private void Start()
    {
        FillFakeData();
        CollectEntries();
        CollectClips();
        if (_sample != null) _sample.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        Application.logMessageReceived -= HandleLog;
        if (_samplePulse != null) Destroy(_samplePulse); // 런타임에 만든 클립 — 에셋이 아니라 직접 없앤다
    }

    private void HandleLog(string condition, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) _errorCount++;
    }

    #region 가짜 데이터

    // 이 실행의 BaseState는 저장을 읽지 않은 새것이다(저장 꺼짐) — 채워도 진짜 판에 안 남는다.
    private void FillFakeData()
    {
        ItemDatabaseSO db = ItemDatabaseSO.Instance;
        if (db == null) return;

        Inventory storage = BaseState.Current.Storage;
        for (int i = 0; i < db.All.Count; i++)
            if (db.All[i] is MaterialDataSO material) storage.Add(material.Id, _fakeMaterialCount);
    }

    #endregion

    #region 목록

    private void CollectEntries()
    {
        _entries.Clear();

        // 캔버스에 처음부터 있는 창(인벤토리·일시정지·죽음 화면 등)
        MainCanvas canvas = FindAnyObjectByType<MainCanvas>();
        if (canvas != null)
            foreach (UIPanelBase panel in canvas.GetComponentsInChildren<UIPanelBase>(true))
                if (IsWindowName(panel.GetType().Name)) // Part*(팔 HUD 등)는 창이 아니다
                    _entries.Add(new Entry { name = panel.GetType().Name, kind = EntryKind.CanvasPanel, panel = panel });

        GameObject[] prefabs = Resources.LoadAll<GameObject>(GarrisonUILoader.Folder.TrimEnd('/'));

        // 주둔지 창 — 로더가 처음 쓸 때 만든다(같은 길). 프리팹 이름 = 타입 이름(로더 규칙) — 한 뿌리에 창이 둘이어도(센터타워) 이름으로 고른다
        foreach (GameObject prefab in prefabs)
            foreach (UIPanelBase panel in prefab.GetComponents<UIPanelBase>())
                if (panel.GetType().Name == prefab.name)
                    _entries.Add(new Entry { name = prefab.name, kind = EntryKind.LoaderPanel, type = panel.GetType() });

        _entries.Add(new Entry { name = nameof(PopupItemCodex), kind = EntryKind.Codex });

        // HUD — 켤 때 만들고 끌 때 없앤다(로더 SpawnHud와 같은 층)
        foreach (GameObject prefab in prefabs)
            if (prefab.name.StartsWith("Hud", StringComparison.Ordinal) && prefab.GetComponent<UIPanelBase>() == null)
                _entries.Add(new Entry { name = prefab.name, kind = EntryKind.Hud, prefab = prefab });
    }

    private static bool IsWindowName(string name) =>
        name.StartsWith("Panel", StringComparison.Ordinal) || name.StartsWith("Popup", StringComparison.Ordinal);

    private void CollectClips()
    {
        _clips.Clear();
        if (_samplePulse == null) _samplePulse = MakeSamplePulse();
        _clips.Add(_samplePulse);

        if (AssetDatabase.IsValidFolder(ClipFolder))
            foreach (string guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { ClipFolder }))
            {
                AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(AssetDatabase.GUIDToAssetPath(guid));
                if (clip != null && !_clips.Contains(clip)) _clips.Add(clip);
            }

        // 창 프리팹에 끼운 클립
        foreach (UIAnimationPlayer player in Resources.LoadAll<UIAnimationPlayer>(GarrisonUILoader.Folder.TrimEnd('/')))
            foreach (AnimationClip clip in player.EnumerateClips())
                if (!_clips.Contains(clip)) _clips.Add(clip);
    }

    // 프로젝트에 UI 클립이 하나도 없어도 틀기 길(UIAnimationPlayer → 레거시 Animation)을 확인할 수 있게 — 크기 1 → 1.15 → 1, 0.4초.
    private static AnimationClip MakeSamplePulse()
    {
        AnimationClip clip = new() { name = "Sample_Pulse", legacy = true };
        AnimationCurve curve = new(new Keyframe(0f, 1f), new Keyframe(0.2f, 1.15f), new Keyframe(0.4f, 1f));
        clip.SetCurve("", typeof(RectTransform), "m_LocalScale.x", curve);
        clip.SetCurve("", typeof(RectTransform), "m_LocalScale.y", curve);
        return clip;
    }

    #endregion

    #region 열기

    private void Open(Entry entry)
    {
        CloseCurrent();
        if (_sample != null) _sample.gameObject.SetActive(false);
        int before = _errorCount;

        try
        {
            switch (entry.kind)
            {
                case EntryKind.CanvasPanel:
                    if (entry.panel != null) entry.panel.Show();
                    break;
                case EntryKind.LoaderPanel:
                    UIPanelBase panel = LoaderGet(entry.type);
                    if (panel != null) panel.Show();
                    break;
                case EntryKind.Codex:
                    ItemDatabaseSO db = ItemDatabaseSO.Instance;
                    if (db != null && db.All.Count > 0) PopupItemCodex.Open(db.All[0]);
                    break;
                case EntryKind.Hud:
                    _openHud = Instantiate(entry.prefab, HudParent(), false);
                    _openHud.name = entry.prefab.name;
                    break;
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }

        _open = entry;
        entry.errors = _errorCount - before;
        _status = $"{entry.name} 열림 — 에러 {entry.errors}";
    }

    // 로더 HudLayer → 로더 → MainCanvas HudLayer → 아무 캔버스 → 샘플의 캔버스. 캔버스 밖에 두면 "안 보임"이 거짓으로 뜬다.
    private Transform HudParent()
    {
        GarrisonUILoader loader = GarrisonUILoader.Current;
        if (loader != null)
        {
            Transform layer = loader.transform.Find("HudLayer");
            return layer != null ? layer : loader.transform;
        }

        MainCanvas main = FindAnyObjectByType<MainCanvas>();
        if (main != null)
        {
            Transform layer = main.transform.Find("HudLayer");
            return layer != null ? layer : main.transform;
        }

        Canvas canvas = _sample != null ? _sample.GetComponentInParent<Canvas>(true) : null;
        if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null) Debug.LogWarning("[UICheck] 캔버스가 없다 — HUD를 캔버스 밖에 둔다.");
        return canvas != null ? canvas.rootCanvas.transform : null;
    }

    private static readonly MethodInfo s_loaderGet = typeof(GarrisonUILoader).GetMethod(nameof(GarrisonUILoader.Get));

    private static UIPanelBase LoaderGet(Type type)
    {
        GarrisonUILoader loader = GarrisonUILoader.Current;
        if (loader == null) { Debug.LogWarning("[UICheck] GarrisonUILoader가 없다(MainCanvas 확인)."); return null; }

        return (UIPanelBase)s_loaderGet.MakeGenericMethod(type).Invoke(loader, null);
    }

    private void CloseCurrent()
    {
        if (_openHud != null) { Destroy(_openHud); _openHud = null; }

        if (_open != null)
        {
            if (_open.visible < 0) _open.visible = IsVisible(_open) ? 1 : 0;
            switch (_open.kind)
            {
                case EntryKind.CanvasPanel:
                    if (_open.panel != null && _open.panel.IsShown) _open.panel.Hide();
                    break;
                case EntryKind.LoaderPanel:
                    GarrisonUILoader loader = GarrisonUILoader.Current;
                    if (loader != null && IsLoaded(loader, _open.type))
                    {
                        UIPanelBase panel = LoaderGet(_open.type);
                        if (panel != null && panel.IsShown) panel.Hide();
                    }
                    break;
                case EntryKind.Codex:
                    PopupItemCodex codex = FindAnyObjectByType<PopupItemCodex>();
                    if (codex != null && codex.IsShown) codex.Hide();
                    break;
            }
        }
        _open = null;
    }

    private bool IsVisible(Entry entry)
    {
        UIPanelBase panel = entry.kind switch
        {
            EntryKind.CanvasPanel => entry.panel,
            EntryKind.LoaderPanel => GarrisonUILoader.Current != null && IsLoaded(GarrisonUILoader.Current, entry.type) ? LoaderGet(entry.type) : null,
            EntryKind.Codex => FindAnyObjectByType<PopupItemCodex>(),
            _ => null,
        };
        if (entry.kind != EntryKind.Hud)
            return panel != null && panel.IsShown && panel.gameObject.activeInHierarchy && (panel.canvasGroup == null || panel.canvasGroup.alpha > 0.01f);

        if (_openHud == null || !_openHud.activeInHierarchy) return false;
        CanvasGroup group = _openHud.GetComponent<CanvasGroup>();
        if (group != null && group.alpha <= 0.01f) return false;
        foreach (UnityEngine.UI.Graphic graphic in _openHud.GetComponentsInChildren<UnityEngine.UI.Graphic>())
            if (graphic.enabled && graphic.color.a > 0.01f) return true;
        return false;
    }

    private static readonly MethodInfo s_loaderIsLoaded = typeof(GarrisonUILoader).GetMethod(nameof(GarrisonUILoader.IsLoaded));

    private static bool IsLoaded(GarrisonUILoader loader, Type type) =>
        (bool)s_loaderIsLoaded.MakeGenericMethod(type).Invoke(loader, null);

    private void PlayClip(AnimationClip clip)
    {
        if (_sample == null) { _status = "샘플 대상이 없다"; return; }

        CloseCurrent();
        _sample.gameObject.SetActive(true);
        int before = _errorCount;
        bool ok = _sample.Play(clip, () => _status = $"{clip.name} 끝");
        _status = ok ? $"{clip.name} 트는 중" : $"{clip.name} 못 틂(에러 {_errorCount - before})";
    }

    private Coroutine _sweep;

    // 창마다 열고 1초 둔다(Start·Update 한 바퀴까지 에러를 센다). 끝나면 클립을 차례로.
    private System.Collections.IEnumerator Sweep()
    {
        WaitForSecondsRealtime wait = new(1f);
        for (int i = 0; i < _entries.Count; i++)
        {
            Open(_entries[i]);
            int before = _errorCount - _entries[i].errors;
            yield return wait;
            _entries[i].errors = _errorCount - before;
            _entries[i].visible = IsVisible(_entries[i]) ? 1 : 0;
        }
        CloseCurrent();

        for (int i = 0; i < _clips.Count; i++)
        {
            if (_clips[i] == null) continue;
            PlayClip(_clips[i]);
            yield return wait;
        }

        int failed = 0;
        for (int i = 0; i < _entries.Count; i++) if (_entries[i].errors > 0) failed++;
        _status = $"전부 끝 — 에러 난 창 {failed}개";
        Debug.Log($"[UICheck] {_status}");
        _sweep = null;
    }

    #endregion

    #region 화면

    private void OnGUI()
    {
        GUILayout.BeginArea(new Rect(8f, 8f, ListWidth, Screen.height - 16f), GUI.skin.box);
        _showList = GUILayout.Toggle(_showList, $"UI 확인 — 에러 누계 {_errorCount}");
        GUILayout.Label(_status);

        if (_showList)
        {
            if (_sweep == null && GUILayout.Button("전부 한 번씩 (창 1초씩 → 클립)")) _sweep = StartCoroutine(Sweep());
            if (GUILayout.Button("닫기")) { CloseCurrent(); if (_sample != null) _sample.gameObject.SetActive(false); _status = ""; }

            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label("창");
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                string mark = e.errors < 0 ? "" : e.errors > 0 ? $"  에러 {e.errors}" : e.visible == 0 ? "  안 보임" : "  ✓";
                if (GUILayout.Button($"{e.name}{mark}", _open == e ? GUI.skin.box : GUI.skin.button)) Open(e);
            }

            GUILayout.Space(8f);
            GUILayout.Label("클립 (UIAnimationPlayer)");
            for (int i = 0; i < _clips.Count; i++)
                if (_clips[i] != null && GUILayout.Button(_clips[i].name)) PlayClip(_clips[i]);

            GUILayout.EndScrollView();
        }
        GUILayout.EndArea();
    }

    #endregion
}
#endif
