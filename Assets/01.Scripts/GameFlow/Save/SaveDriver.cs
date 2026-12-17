using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// <see cref="SaveSystem"/>의 시계 — 주둔지에 들어오고 1초 뒤 저장(+ 켤 때 모아 둔 알림), 그 뒤 1분마다.
/// 저장하면 화면 오른쪽 아래에 "저장됨"을 잠깐 띄운다(자체 오버레이 캔버스 — 씬 UI와 무관).
/// 씬에 두지 않는다 — 플레이가 시작되면 숨긴 오브젝트로 하나 만든다.
/// </summary>
internal sealed class SaveDriver : MonoBehaviour
{
    private const float FirstDelay = 1f;
    private const float MarkSeconds = 1.6f;

    private float _nextSave = -1f;
    private TextMeshProUGUI _mark;
    private float _markUntil;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        GameObject go = new("[SaveDriver]") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        go.AddComponent<SaveDriver>();
    }

    private void Awake()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        SaveSystem.OnSavedEvent += ShowMark;
        HandleSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SaveSystem.OnSavedEvent -= ShowMark;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;

        // 주둔지 = 1초 뒤 첫 저장(시작 구성·귀환 결과가 다 들어간 뒤). 필드 = 저장 안 함.
        _nextSave = scene.name == SceneFlow.GarrisonScene ? Time.unscaledTime + FirstDelay : -1f;
    }

    private void Update()
    {
        if (_nextSave > 0f && Time.unscaledTime >= _nextSave)
        {
            _nextSave = Time.unscaledTime + SaveSystem.AutosaveSeconds;
            SaveSystem.FlushNotices();
            SaveSystem.SaveGarrison();
        }

        if (_mark != null && _mark.gameObject.activeSelf)
        {
            float left = _markUntil - Time.unscaledTime;
            if (left <= 0f) _mark.gameObject.SetActive(false);
            else _mark.alpha = Mathf.Clamp01(left / 0.4f);
        }
    }

    private void ShowMark()
    {
        if (_mark == null) BuildMark();
        if (_mark == null) return;

        _mark.text = Localization.Get("ui.save.saved", "저장됨");
        _mark.alpha = 1f;
        _mark.gameObject.SetActive(true);
        _markUntil = Time.unscaledTime + MarkSeconds;
    }

    // 글꼴은 씬의 아무 글에서 빌린다(한글 글꼴). 없으면 TMP 기본.
    private void BuildMark()
    {
        GameObject canvasGo = new("SaveMark", typeof(Canvas));
        canvasGo.transform.SetParent(transform, false);
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        GameObject textGo = new("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(canvasGo.transform, false);

        RectTransform rt = (RectTransform)textGo.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-24f, 20f);
        rt.sizeDelta = new Vector2(240f, 32f);

        _mark = textGo.GetComponent<TextMeshProUGUI>();
        _mark.raycastTarget = false;
        _mark.alignment = TextAlignmentOptions.BottomRight;
        _mark.fontSize = 20f;
        _mark.color = new Color(0.75f, 0.85f, 0.95f, 1f);

        // 한글이 있는 글꼴을 고른다 — 아무 글이나 빌리면 영문 전용 글꼴이 걸려 □가 뜬다.
        foreach (TextMeshProUGUI text in FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (text == _mark || text.font == null || !text.font.HasCharacters("저장됨")) continue;
            _mark.font = text.font;
            break;
        }

        textGo.SetActive(false);
    }
}
