using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// UI 애니메이션 재생기 — <b>레거시 <see cref="Animation"/> 컴포넌트</b> 위에서 클립을 튼다(2026-11-30).
/// Animator(상태 머신)를 UI마다 만들지 않으려고 — 클립 하나 끼우면 끝이다.
///
/// | 칸 | 언제 |
/// |---|---|
/// | <see cref="_showClip"/> | 패널이 열릴 때(<see cref="UIPanelBase.Show"/>) |
/// | <see cref="_hideClip"/> | 패널이 닫힐 때 — <b>끝난 뒤에</b> 숨긴다 |
/// | <see cref="_clips"/> | 이름으로 부르는 나머지(강조·흔들기 등) — <see cref="Play(string, Action)"/> |
///
/// <b>멈춤에도 돈다</b>(<see cref="_unscaledTime"/>) — 일시정지 메뉴는 timeScale 0에서 뜬다. 그래서 시간을 직접 민다: 상태의 속도를 0으로 두고
/// 프레임마다 <see cref="AnimationState.time"/>을 옮긴다. 레거시 Animation은 켜진 상태를 매 프레임 평가하므로 값은 그대로 들어간다.
///
/// 클립은 <b>레거시여야</b> 한다(<see cref="AnimationClip.legacy"/>). 아니면 에러를 내고 건너뛴다 —
/// 인스펙터의 "Legacy로 바꾸기" 버튼, 프로젝트 창 우클릭 <c>Create/Animation (Legacy)</c>, <c>04.Animations/UI</c> 폴더 자동 변환이 있다.
/// Animation 컴포넌트의 클립 목록은 비워 둬도 된다 — 처음 틀 때 여기서 넣는다.
/// </summary>
[RequireComponent(typeof(Animation))]
[DisallowMultipleComponent]
public class UIAnimationPlayer : MonoBehaviour
{
    [Serializable]
    public class Entry
    {
        public string key;
        public AnimationClip clip;
    }

    [SerializeField] private AnimationClip _showClip;
    [SerializeField] private AnimationClip _hideClip;
    [SerializeField] private List<Entry> _clips = new();

    [Tooltip("멈춤(timeScale 0)에도 돈다. UI는 켜 둔다.")]
    [SerializeField] private bool _unscaledTime = true;

    [SerializeField, Min(0.01f)] private float _speed = 1f;

    private readonly Dictionary<AnimationClip, string> _names = new();

    private Animation _animation;
    private AnimationState _state;
    private AnimationClip _current;
    private Action _onComplete;
    private float _time;

    public AnimationClip ShowClip => _showClip;
    public AnimationClip HideClip => _hideClip;
    public bool HasShow => _showClip != null;
    public bool HasHide => _hideClip != null;

    public bool IsPlaying => _state != null;
    public AnimationClip Current => _current;

    private void Awake() => EnsureAnimation();

    private void OnDisable() => Stop();

    private bool EnsureAnimation()
    {
        if (_animation != null) return true;

        _animation = GetComponent<Animation>();
        if (_animation == null) return false;

        // 우리가 튼다. 켜질 때 저절로 돌거나 기본 클립이 끼어들지 않게.
        _animation.playAutomatically = false;
        return true;
    }

    #region 재생

    public bool PlayShow(Action onComplete = null) => Play(_showClip, onComplete);
    public bool PlayHide(Action onComplete = null) => Play(_hideClip, onComplete);

    public bool Play(string key, Action onComplete = null)
    {
        for (int i = 0; i < _clips.Count; i++)
            if (_clips[i] != null && _clips[i].key == key) return Play(_clips[i].clip, onComplete);

        Debug.LogWarning($"[UIAnimationPlayer] '{key}' 클립이 없다.", this);
        return false;
    }

    /// <summary>처음부터 튼다. 돌던 것은 끊는다(그쪽 완료 콜백은 부르지 않는다). 못 틀면 false — 콜백도 부르지 않는다.</summary>
    public bool Play(AnimationClip clip, Action onComplete = null)
    {
        Stop();

        string name = Prepare(clip);
        if (name == null) return false;

        _animation.Play(name);
        _state = _animation[name];
        _state.speed = 0f;
        _state.time = 0f;

        _current = clip;
        _onComplete = onComplete;
        _time = 0f;

        // 첫 프레임이 원래 값으로 한 번 그려지지 않게 바로 맞춘다(열리는 패널이 번쩍이는 것).
        _animation.Sample();
        return true;
    }

    /// <summary>끊는다. 값은 지금 자리에 남는다. 완료 콜백은 부르지 않는다.</summary>
    public void Stop()
    {
        _onComplete = null;
        _current = null;

        if (_state == null) return;

        _state = null;
        if (_animation != null) _animation.Stop();
    }

    /// <summary>끝으로 건너뛰고 완료 콜백을 부른다.</summary>
    public void Complete()
    {
        if (_state == null) return;

        _time = _state.length;
        Finish();
    }

    /// <summary>클립의 한 지점(0~1)으로 값을 맞추고 멈춘다 — 닫힌 패널을 원래 모양으로 돌려놓을 때.</summary>
    public void SampleAt(AnimationClip clip, float normalized)
    {
        Stop();

        string name = Prepare(clip);
        if (name == null) return;

        AnimationState state = _animation[name];
        state.enabled = true;
        state.weight = 1f;
        state.time = Mathf.Clamp01(normalized) * state.length;
        _animation.Sample();
        state.enabled = false;
    }

    private void Update()
    {
        if (_state == null) return;

        _time += (_unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime) * _speed;

        float length = _state.length;
        if (IsLooping(_current) || _time < length)
        {
            _state.time = _time;
            return;
        }

        Finish();
    }

    private void Finish()
    {
        _state.time = _state.length;
        _animation.Sample();

        Action done = _onComplete;
        Stop();
        done?.Invoke();
    }

    #endregion

    private string Prepare(AnimationClip clip)
    {
        if (clip == null || !EnsureAnimation()) return null;

        if (!clip.legacy)
        {
            Debug.LogError($"[UIAnimationPlayer] '{clip.name}'은 레거시 클립이 아니다. 인스펙터의 \"Legacy로 바꾸기\"를 누를 것.", this);
            return null;
        }

        if (_names.TryGetValue(clip, out string name) && _animation.GetClip(name) != null) return name;

        // 다른 클립이 같은 이름일 수 있다 — Animation 안의 이름은 겹치면 안 된다.
        name = $"{clip.name}#{clip.GetInstanceID()}";
        if (_animation.GetClip(name) == null) _animation.AddClip(clip, name);

        _names[clip] = name;
        return name;
    }

    private static bool IsLooping(AnimationClip clip) =>
        clip != null && (clip.wrapMode == WrapMode.Loop || clip.wrapMode == WrapMode.PingPong || clip.isLooping);

    /// <summary>에디터 — 끼운 클립 전부(레거시 검사용).</summary>
    public IEnumerable<AnimationClip> EnumerateClips()
    {
        if (_showClip != null) yield return _showClip;
        if (_hideClip != null) yield return _hideClip;

        for (int i = 0; i < _clips.Count; i++)
            if (_clips[i]?.clip != null) yield return _clips[i].clip;
    }
}
