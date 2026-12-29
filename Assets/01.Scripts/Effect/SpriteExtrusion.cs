using UnityEngine;

/// <summary>
/// 두께 셰이더(<c>Gunner/CommonUnit</c>)에 <b>스프라이트의 UV 영역</b>을 알려 준다. 시트에서 잘라 쓴 스프라이트(Multiple)에만 필요하다.
/// 영역 밖은 시트의 이웃 그림이라, 셰이더가 두께를 만들며 거슬러 읽다가 남의 그림을 옆면으로 칠한다.
/// 텍스처 하나 = 스프라이트 하나면 셰이더 기본값(0,0,1,1)으로 맞아서 이 컴포넌트가 없어도 된다 — 그쪽은 배칭도 깨지지 않는다.
///
/// 값은 MaterialPropertyBlock으로 넣는다 → 이 렌더러는 동적 배칭에서 빠진다. 유닛 파츠 정도의 수에서만 쓸 것(블록·건물처럼 많은 것은 단독 텍스처로).
/// 스프라이트가 바뀌면(애니메이션·교체) 다음 LateUpdate에 다시 넣는다 — 참조 비교 한 번.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
[ExecuteAlways]
public class SpriteExtrusion : MonoBehaviour
{
    private static readonly int SpriteRectId = Shader.PropertyToID("_SpriteRect");
    private static readonly int PixelsPerUnitId = Shader.PropertyToID("_PixelsPerUnit");
    private static readonly int ThicknessId = Shader.PropertyToID("_Thickness");
    private static readonly int BuildRemainingId = Shader.PropertyToID("_BuildRemaining");
    private static readonly int BuildRectId = Shader.PropertyToID("_BuildRect");

    [Tooltip("0 이상이면 머티리얼의 두께 대신 이 값(월드 유닛). 음수 = 머티리얼 값.")]
    [SerializeField] private float _thicknessOverride = -1f;

    private SpriteRenderer _renderer;
    private MaterialPropertyBlock _block;
    private Sprite _applied;
    private float _appliedThickness = float.NaN;

    private void OnEnable()
    {
        _renderer = GetComponent<SpriteRenderer>();
        _applied = null;
        Apply();
    }

    private void OnDisable()
    {
        _applied = null;
        if (_renderer == null) return;

        // 건설 디졸브(Building)는 남긴다 — Apply와 같은 까닭.
        _block ??= new MaterialPropertyBlock();
        _renderer.GetPropertyBlock(_block);
        if (!_block.HasFloat(BuildRemainingId))
        {
            _renderer.SetPropertyBlock(null);
            return;
        }

        float remaining = _block.GetFloat(BuildRemainingId);
        Vector4 buildRect = _block.GetVector(BuildRectId);
        _block.Clear();
        _block.SetFloat(BuildRemainingId, remaining);
        _block.SetVector(BuildRectId, buildRect);
        _renderer.SetPropertyBlock(_block);
    }

    private void OnValidate() => _applied = null;

    private void LateUpdate()
    {
        if (_renderer != null && (_renderer.sprite != _applied || !Mathf.Approximately(_appliedThickness, _thicknessOverride)))
            Apply();
    }

    private void Apply()
    {
        if (_renderer == null) return;

        Sprite sprite = _renderer.sprite;
        _applied = sprite;
        _appliedThickness = _thicknessOverride;

        if (sprite == null || sprite.texture == null) return;

        _block ??= new MaterialPropertyBlock();
        // 비우고 다시 — 덮어쓰기를 끈 뒤에도 이전 두께가 남지 않게. 머티리얼 값은 블록에 복사하지 않는다(머티리얼을 고치면 바로 보이게).
        // 남이 넣은 건설 디졸브(Building)는 살린다 — 지우면 짓는 중 그림이 한 순간 다 보인다.
        _renderer.GetPropertyBlock(_block);
        bool dissolving = _block.HasFloat(BuildRemainingId);
        float remaining = dissolving ? _block.GetFloat(BuildRemainingId) : 0f;
        Vector4 buildRect = dissolving ? _block.GetVector(BuildRectId) : Vector4.zero;
        _block.Clear();
        if (dissolving)
        {
            _block.SetFloat(BuildRemainingId, remaining);
            _block.SetVector(BuildRectId, buildRect);
        }

        Rect r = sprite.textureRect;
        float w = sprite.texture.width, h = sprite.texture.height;
        _block.SetVector(SpriteRectId, new Vector4(r.xMin / w, r.yMin / h, r.xMax / w, r.yMax / h));
        _block.SetFloat(PixelsPerUnitId, sprite.pixelsPerUnit);

        if (_thicknessOverride >= 0f) _block.SetFloat(ThicknessId, _thicknessOverride);

        _renderer.SetPropertyBlock(_block);
    }
}
