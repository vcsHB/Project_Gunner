using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// <see cref="SaveSystem"/>의 시계 — 주둔지에 들어오고 1초 뒤 저장(+ 켤 때 모아 둔 알림), 그 뒤 1분마다.
/// 저장하면 화면 오른쪽 위(미니맵 아래)에 "저장됨"을 잠깐 띄운다(자체 오버레이 캔버스 — 씬 UI와 무관).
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

        // 주둔지 = 1초 뒤 첫 저장(시작 구성·귀환 결과가 다 들어간 뒤). 필드 = 시계만 돌고 확보 지역일 때만 쓴다(SaveGarrison이 IsInBase를 본다 — 판 도중 확보 포함).
        _nextSave = scene.name == SceneFlow.GarrisonScene || scene.name == SceneFlow.FieldScene ? Time.unscaledTime + FirstDelay : -1f;
    }

    private void Update()
    {
        if (_nextSave > 0f && Time.unscaledTime >= _nextSave)
        {
            _nextSave = Time.unscaledTime + SaveSystem.AutosaveSeconds;
            if (!SceneFlow.IsInGarrison) SaveSystem.SaveGarrison(); // 필드 — 확보 지역만 쓴다
            else
            {
                SaveSystem.FlushNotices();
                if (SaveSystem.ReloadPending) SaveSystem.ResumeAfterGuest(); // 필드에서 협동을 나온 게스트 — 들고 온 것을 끼우고 자기 주둔지를 읽는다
                else SaveSystem.SaveGarrison();
            }
        }

        SaveSystem.FlushGuest(); // 게스트 끼우기는 모아서 몇 초에 한 번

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

        // 화면 UI(MainCanvas)와 같은 기준 해상도 — 자리를 미니맵에 맞춰 둔다.
        UnityEngine.UI.CanvasScaler scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(2304f, 1296f);
        scaler.matchWidthOrHeight = 0f;

        GameObject textGo = new("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(canvasGo.transform, false);

        // 오른쪽 위, 주둔지 미니맵(HudMinimap — 위에서 12 + 높이 152) 바로 아래. 오른쪽 아래는 정보 창(출고함 받기 버튼) 자리.
        RectTransform rt = (RectTransform)textGo.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-16f, -172f);
        rt.sizeDelta = new Vector2(240f, 32f);

        _mark = textGo.GetComponent<TextMeshProUGUI>();
        _mark.raycastTarget = false;
        _mark.alignment = TextAlignmentOptions.TopRight;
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
