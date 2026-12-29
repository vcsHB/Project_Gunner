using System;
using UnityEngine;

/// <summary>
/// 씬에 선 건물 — 기록(<see cref="BuildingRecord"/>)의 <b>표현</b>. 상태는 기록에 있고 이건 보여 주기만 한다.
/// 기능 컴포넌트(수리 시설 등)는 같은 오브젝트에서 이걸 찾아 <see cref="IsOperational"/>·<see cref="Level"/>·<see cref="OnChangedEvent"/>를 본다.
///
/// | 비주얼 | 언제 |
/// |---|---|
/// | <see cref="_constructionVisual"/> | 아직 레벨 0(계획·처음 짓는 중) — 디졸브를 못 쓰는 그림(재질에 `_BuildRemaining` 없음)만 |
/// | <see cref="_builtVisual"/> | 다 지었다. 디졸브 그림이면 짓는 중에도(진행률만큼 픽셀이 채워진다, U-3) |
/// | <see cref="_planMark"/> | 공사가 계획돼 드론을 기다린다 |
///
/// 처음 짓는 중에는 기능이 꺼진다. 업그레이드·헐기 중에는 이전 레벨로 계속 돈다.
/// 드론이 빔을 쏠 자리는 <see cref="WorkPoint"/>.
/// </summary>
public class Building : MonoBehaviour
{
    /// <summary>레벨이 오르거나 공사가 바뀌었다.</summary>
    public event Action<Building> OnChangedEvent;

    [SerializeField] private GameObject _constructionVisual;
    [SerializeField] private GameObject _builtVisual;
    [SerializeField] private GameObject _planMark;

    [Tooltip("드론이 빔을 쏘는 곳. 비우면 이 오브젝트.")]
    [SerializeField] private Transform _workPoint;

    public BuildingDataSO Data { get; private set; }
    public BuildingRecord Record { get; private set; }

    public int Level => Record != null ? Record.level : 0;
    public bool IsBuilt => Record != null && Record.IsBuilt;
    public bool IsBroken => Record != null && Record.IsBroken;
    public bool IsOperational => Record != null && Record.IsOperational;

    /// <summary>맞는 몸. 다 지으면 생긴다. 밟고 다니는 것(벨트)은 없다.</summary>
    public BuildingBody Body { get; private set; }
    public bool IsWorking => Record != null && Record.IsWorking;
    public float Progress => Record != null ? Record.Progress : 0f;

    public Transform WorkPoint => _workPoint != null ? _workPoint : transform;

    /// <summary>
    /// 다 지은 몸의 대표 그림 — 슬롯 그림(<see cref="ArtSlotSprite"/>)이 있으면 그것(색 흰), 없으면 첫 SpriteRenderer의 임시 그림·색.
    /// 프리팹 에셋에서 부른다(Awake 전이라 슬롯을 직접 찾는다). 건설 창 칸·놓기 미리보기용.
    /// </summary>
    public Sprite PreviewSprite(out Color color)
    {
        color = Color.white;
        if (_builtVisual == null) return null;

        foreach (ArtSlotSprite slot in _builtVisual.GetComponentsInChildren<ArtSlotSprite>(true))
        {
            Sprite art = ArtSlotTableSO.GetArt(slot.Slot);
            if (art != null) return art;
        }

        SpriteRenderer sr = _builtVisual.GetComponentInChildren<SpriteRenderer>(true);
        if (sr == null) return null;
        color = sr.color;
        return sr.sprite;
    }

    internal void Bind(BuildingDataSO data, BuildingRecord record)
    {
        Data = data;
        Record = record;
        Refresh();
    }

    internal void Refresh()
    {
        bool dissolve = UsesDissolve;
        if (_constructionVisual != null) _constructionVisual.SetActive(!IsBuilt && !dissolve);
        // 디졸브 그림은 계획 때부터 켜진다 — 그 아래 동작물(빛·파티클·소리·포탑)은 IsBuilt/IsOperational을 스스로 봐야 한다. 지금은 BuildingWorkAnim뿐(IsOperational 봄). OnValidate가 경고.
        if (_builtVisual != null) _builtVisual.SetActive(IsBuilt || dissolve);
        SetDissolving(dissolve && Record != null && (!IsBuilt || Record.job == BuildJobType.Demolish && Record.IsWorking));
        TintBroken(IsBroken);

        if (IsBuilt && Data != null && !Data.IsWalkable && Body == null) Body = BuildingBody.Create(this);
        if (Body != null) Body.Sync();

        if (_planMark != null) _planMark.SetActive(Record != null && Record.IsWaiting);

        OnChangedEvent?.Invoke(this);
    }

    // 부서진 건물은 어둡게 남는다. 원래 색은 처음 어두워질 때 적어 둔다.
    private const float BrokenDim = 0.35f;
    private SpriteRenderer[] _tinted;
    private Color[] _originalColors;
    private bool _dimmed;

    private void TintBroken(bool broken)
    {
        if (_dimmed == broken || _builtVisual == null) return;
        _dimmed = broken;

        if (_tinted == null)
        {
            _tinted = _builtVisual.GetComponentsInChildren<SpriteRenderer>(true);
            _originalColors = new Color[_tinted.Length];
            for (int i = 0; i < _tinted.Length; i++) _originalColors[i] = _tinted[i].color;
        }

        for (int i = 0; i < _tinted.Length; i++)
        {
            Color c = _originalColors[i];
            if (_tinted[i] != null) _tinted[i].color = broken ? new Color(c.r * BrokenDim, c.g * BrokenDim, c.b * BrokenDim, c.a) : c;
        }
    }

    // 건설 디졸브(U-3) — 다 지은 그림을 셰이더(Gunner/CommonUnit `_BuildRemaining` = 1 - 진행률)로 채운다.
    // 처음 짓기 = 0 → 1(기다리는 동안 0 = 청사진), 헐기 = 1 → 0(가운데부터 흩어짐). 업그레이드는 다 지은 그림 그대로(드론 광선만).
    // 렌더러별 MaterialPropertyBlock — 재질 복제 없음. 끝나면 블록을 비워 배처로 돌려보낸다. 도는 동안만 enabled(Update).
    private static readonly int BuildRemainingId = Shader.PropertyToID("_BuildRemaining");
    private static readonly int BuildRectId = Shader.PropertyToID("_BuildRect");
    private static MaterialPropertyBlock s_block;

    private SpriteRenderer[] _dissolveRenderers;
    private bool _dissolveChecked;
    private bool _dissolving;

    /// <summary>다 지은 그림이 모두 디졸브 셰이더다(포탑 등 Sprite-Lit-Default면 옛 짓는 중 그림).</summary>
    private bool UsesDissolve
    {
        get
        {
            if (_dissolveChecked) return _dissolveRenderers != null;
            _dissolveChecked = true;
            if (_builtVisual == null) return false;

            SpriteRenderer[] all = _builtVisual.GetComponentsInChildren<SpriteRenderer>(true);
            if (all.Length == 0) return false;
            foreach (SpriteRenderer sr in all)
                if (sr.sharedMaterial == null || !sr.sharedMaterial.HasProperty(BuildRemainingId)) return false;
            _dissolveRenderers = all;
            return true;
        }
    }

#if UNITY_EDITOR
    // 디졸브 그림(계획 때부터 켜짐) 아래에 그림 말고 도는 것이 있으면 경고 — 짓기 전에 빛·소리·포탑이 돈다.
    private void OnValidate()
    {
        if (_builtVisual == null || Application.isPlaying) return;

        SpriteRenderer[] all = _builtVisual.GetComponentsInChildren<SpriteRenderer>(true);
        if (all.Length == 0) return;
        foreach (SpriteRenderer sr in all)
            if (sr.sharedMaterial == null || !sr.sharedMaterial.HasProperty(BuildRemainingId)) return;

        foreach (Component c in _builtVisual.GetComponentsInChildren<Component>(true))
        {
            if (c == null || c is Transform || c is SpriteRenderer || c is SpriteExtrusion || c is ArtSlotSprite || c is BuildingWorkAnim) continue;
            Debug.LogWarning($"[Building] {name}: 디졸브 BuiltVisual 아래 {c.GetType().Name}({c.gameObject.name}) — 계획 단계부터 켜진다. IsBuilt를 직접 보게 하거나 밖으로 뺄 것.", this);
        }
    }
#endif

    /// <summary>지금 디졸브 진행률(0~1, 1 = 다 보임). 확인용.</summary>
    public float BuildDissolve => !_dissolving || Record == null ? 1f
        : Record.job == BuildJobType.Demolish ? 1f - Record.Progress : Record.IsBuilt ? 1f : Record.Progress;

    private void SetDissolving(bool on)
    {
        if (on) enabled = true;
        if (_dissolving == on) return;
        _dissolving = on;
        if (on) { ApplyDissolve(); return; }

        foreach (SpriteRenderer sr in _dissolveRenderers)
        {
            if (sr == null) continue;
            if (sr.TryGetComponent(out SpriteExtrusion extrusion) && extrusion.isActiveAndEnabled) SetBlock(sr, 1f, Vector4.zero);
            else sr.SetPropertyBlock(null);
        }
    }

    private void Update()
    {
        if (!_dissolving) { enabled = false; return; }
        ApplyDissolve();
    }

    private void ApplyDissolve()
    {
        float p = BuildDissolve;
        Vector3 center = transform.position;
        float half = Record != null ? Record.size * 0.5f : 0.5f;

        foreach (SpriteRenderer sr in _dissolveRenderers)
        {
            if (sr == null) continue;
            // 칸 자리 = 건물 발자국(가운데·반 크기)을 렌더러의 오브젝트 공간으로.
            Transform t = sr.transform;
            Vector3 c = t.InverseTransformPoint(center);
            Vector3 s = t.lossyScale;
            SetBlock(sr, p, new Vector4(c.x, c.y, half / Mathf.Max(0.001f, Mathf.Abs(s.x)), half / Mathf.Max(0.001f, Mathf.Abs(s.y))));
        }
    }

    private static void SetBlock(SpriteRenderer sr, float progress, Vector4 rect)
    {
        s_block ??= new MaterialPropertyBlock();
        sr.GetPropertyBlock(s_block);
        s_block.SetFloat(BuildRemainingId, 1f - progress);
        s_block.SetVector(BuildRectId, rect);
        sr.SetPropertyBlock(s_block);
    }
}
