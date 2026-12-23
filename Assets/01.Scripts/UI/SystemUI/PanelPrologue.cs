using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 새 게임 프롤로그 — 카드 6장(그림 + 두세 줄 글). <see cref="PanelTitle"/>의 새 게임이 <see cref="Play"/>로 띄운다.
///
/// | 입력 | 하는 일 |
/// |---|---|
/// | 클릭(화면 어디든) · Space · Enter | 다음 카드. 마지막 다음 = 끝 |
/// | Esc · "건너뛰기" | 바로 끝 |
///
/// 그림 = 아트 슬롯 <c>Prologue_01..06</c>(<see cref="ArtSlotTableSO.GetArt"/>). 없으면 카드마다 어두운 색 판 + 비네트.
/// 글 = <c>prologue.card1..6</c>. 끝나면 화면을 검게 덮은 채 콜백(→ <see cref="SaveSystem.NewGame"/>).
/// 이어 하기 길에는 없다 — 다시 볼 일이 없어 저장할 것도 없다.
/// </summary>
public class PanelPrologue : MonoBehaviour
{
    private struct Card
    {
        public string Slot;
        public string Key;
        public string Fallback;
        public Color Tint; // 그림이 없을 때 판 색

        public Card(string slot, string key, string fallback, Color tint)
        {
            Slot = slot; Key = key; Fallback = fallback; Tint = tint;
        }
    }

    private static readonly Card[] Cards =
    {
        new("Prologue_01", "prologue.card1", "40년 전. 성간 항로를 쥔 컨소시엄과\n행성 자원을 쥔 프론티어가 전면전을 시작했다.", new Color(0.10f, 0.12f, 0.17f)),
        new("Prologue_02", "prologue.card2", "열세에 몰린 프론티어는 최전방 광산 요새 행성에서\n자가증식 무인 병기의 통제 코어를 몰래 만들었다.", new Color(0.13f, 0.11f, 0.09f)),
        new("Prologue_03", "prologue.card3", "컨소시엄은 그 행성에 궤도 폭격을 퍼부었다.\n지표는 불탔고, 행성은 봉쇄되어 잊혔다.", new Color(0.17f, 0.08f, 0.06f)),
        new("Prologue_04", "prologue.card4", "40년 뒤, 평화 협정을 앞둔 밤.\n봉쇄 구역 지하에서 고출력 연산 신호가 잡혔다.\n통제 코어 — 네스트가 살아 있었다.", new Color(0.07f, 0.09f, 0.12f)),
        new("Prologue_05", "prologue.card5", "양쪽 급진파 모두 네스트를 원한다. 그것이면 협정을 엎을 수 있다.\n정규군은 움직일 수 없다. 그래서 용병을 쓴다.", new Color(0.11f, 0.10f, 0.13f)),
        new("Prologue_06", "prologue.card6", "당신은 용병 파일럿이다.\n막 세운 주둔지와 기체 한 대로, 그 행성에 내려간다.", new Color(0.09f, 0.12f, 0.11f)),
    };

    private const float FadeOut = 0.2f;
    private const float FadeIn = 0.3f;
    private const float EndFade = 0.35f;

#pragma warning disable CS0649
    [Header("틀")]
    [Tooltip("판 전체(검은 바탕). 끝날 때 이걸 검게 덮는다.")]
    [SerializeField] private CanvasGroup _root;
    [Tooltip("카드 내용(그림·글). 카드 사이에 이것만 흐려진다.")]
    [SerializeField] private CanvasGroup _content;
    [Tooltip("화면 전체 클릭 = 다음.")]
    [SerializeField] private UnityEngine.UI.Button _buttonNext;
    [SerializeField] private UnityEngine.UI.Button _buttonSkip;

    [Header("카드")]
    [Tooltip("그림이 없을 때 보이는 판(카드 색).")]
    [SerializeField] private Image _pictureBase;
    [Tooltip("슬롯 그림(없으면 꺼짐). preserveAspect.")]
    [SerializeField] private Image _picture;
    [Tooltip("그림 위 비네트(코드로 만든 원형 그라데이션).")]
    [SerializeField] private RawImage _vignette;
    [SerializeField] private TextMeshProUGUI _text;
    [Tooltip("01 / 06")]
    [SerializeField] private TextMeshProUGUI _counter;
#pragma warning restore CS0649

    private Action _onDone;
    private int _index;
    private int _startFrame = -1;
    private bool _fadingOut;
    private bool _finished;
    private Coroutine _routine;
    private Texture2D _vignetteTexture;

    public bool IsPlaying => gameObject.activeSelf && !_finished;

    private void Awake()
    {
        if (_buttonNext != null) _buttonNext.onClick.AddListener(Next);
        if (_buttonSkip != null) _buttonSkip.onClick.AddListener(Skip);
        if (_vignette != null) _vignette.texture = _vignetteTexture = BuildVignette(64);
    }

    private void OnDisable()
    {
        // 꺼지면 코루틴은 유니티가 멈춘다 — 손잡이·흐림 표시도 같이 비워야 다시 켤 때 넘김이 막히지 않는다
        if (_routine != null) StopCoroutine(_routine);
        _routine = null;
        _fadingOut = false;
    }

    private void OnDestroy()
    {
        if (_vignetteTexture != null) Destroy(_vignetteTexture);
    }

    /// <summary>첫 카드부터 보이고, 끝나거나 건너뛰면 <paramref name="onDone"/>.</summary>
    public void Play(Action onDone)
    {
        if (IsPlaying) return;

        _onDone = onDone;
        _finished = false;
        _fadingOut = false;
        _startFrame = Time.frameCount;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        // 타이틀 버튼에 남은 선택을 지운다 — Space·Enter가 뒤의 "새 게임"을 다시 누르지 않게
        if (UnityEngine.EventSystems.EventSystem.current != null) UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        if (_root != null) _root.alpha = 1f;

        _index = 0;
        ShowCard(_index);
        StartTransition(FadeInOnly());
    }

    private void Update()
    {
        if (_finished || Time.frameCount == _startFrame) return; // 띄운 프레임의 Enter(새 게임을 누른 키)는 넘김이 아니다

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.escapeKey.wasPressedThisFrame) Skip();
        else if (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) Next();
    }

    private void Next()
    {
        if (_finished || _fadingOut) return; // 흐려지는 중엔 한 장씩만 — 연타로 두 장을 넘기지 않는다

        if (_index >= Cards.Length - 1) { Finish(); return; }
        StartTransition(SwapTo(_index + 1));
    }

    private void Skip()
    {
        if (_finished) return;
        Finish();
    }

    private void Finish()
    {
        _finished = true;
        StartTransition(FadeToBlack());
    }

    private void StartTransition(IEnumerator routine)
    {
        if (_routine != null) StopCoroutine(_routine);
        _routine = StartCoroutine(routine);
    }

    private IEnumerator FadeInOnly()
    {
        yield return Fade(_content, 0f, 1f, FadeIn);
        _routine = null;
    }

    private IEnumerator SwapTo(int index)
    {
        _fadingOut = true;
        yield return Fade(_content, _content != null ? _content.alpha : 1f, 0f, FadeOut);
        _fadingOut = false;

        _index = index;
        ShowCard(_index);
        yield return Fade(_content, 0f, 1f, FadeIn);
        _routine = null;
    }

    private IEnumerator FadeToBlack()
    {
        // 바탕은 이미 검다 — 내용만 지우면 검은 화면. 씬이 바뀔 때까지 그대로 둔다.
        yield return Fade(_content, _content != null ? _content.alpha : 1f, 0f, EndFade);
        _routine = null;

        Action done = _onDone;
        _onDone = null;
        done?.Invoke();
    }

    private static IEnumerator Fade(CanvasGroup group, float from, float to, float duration)
    {
        if (group == null) yield break;

        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }
        group.alpha = to;
    }

    private void ShowCard(int index)
    {
        Card card = Cards[index];
        Sprite art = ArtSlotTableSO.GetArt(card.Slot);

        if (_pictureBase != null) _pictureBase.color = card.Tint;
        if (_picture != null)
        {
            _picture.sprite = art;
            _picture.enabled = art != null;
        }
        if (_text != null) _text.text = Localization.Get(card.Key, card.Fallback);
        if (_counter != null) _counter.text = $"{index + 1:00} / {Cards.Length:00}";
    }

    /// <summary>가운데 투명 → 가장자리 검게. 그림이 있든 없든 위에 얹는다.</summary>
    private static Texture2D BuildVignette(int size)
    {
        Texture2D tex = new(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave,
        };

        Color32[] pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x - half) / half;
            float dy = (y - half) / half;
            float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.41421356f; // 모서리 = 1
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, d)) * 0.85f;
            pixels[y * size + x] = new Color32(0, 0, 0, (byte)(a * 255f));
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }
}
