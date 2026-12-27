using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 건물 작동 시트(<c>Building_*_Work</c>, 가로 정사각 칸 N개)를 외피 위에 겹쳐 돌린다.
/// 쉼 = 0번 칸, 일하는 중(<see cref="IBuildingActivity.IsBusy"/> + <see cref="Building.IsOperational"/>) = 1..N-1 반복.
/// 칸은 슬롯 그림(ArtSlotTable)의 텍스처에서 잘라 만든다 — 테이블은 시트의 한 칸만 들고 있어서. 표현 전용이라 deltaTime.
/// 루트 Animator 금지(RULES 조립) — 코드로 sprite만 넘긴다.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class BuildingWorkAnim : MonoBehaviour
{
    [Tooltip("ArtSlotTable의 작동 시트 슬롯.")]
    [SerializeField] private string _slot;

    [SerializeField, Min(1f)] private float _fps = 8f;

    // 슬롯별 잘라 둔 칸 — 런타임 Sprite라 플레이가 끝나면 지운다(INCIDENTS 런타임 DontSave 재질).
    private static readonly Dictionary<string, Sprite[]> s_frames = new();

    private SpriteRenderer _renderer;
    private Building _building;
    private IBuildingActivity _activity;
    private Sprite[] _sheet;
    private float _time;
    private int _shown = -1;

    private void Awake()
    {
        _renderer = GetComponent<SpriteRenderer>();
        _building = GetComponentInParent<Building>(true);
        _activity = GetComponentInParent<IBuildingActivity>(true);
        _sheet = FramesOf(_slot);
        _renderer.enabled = _sheet != null;
        Show(0);
    }

    private void OnDisable()
    {
        _time = 0f;
        Show(0);
    }

    private void Update()
    {
        if (_sheet == null) return;

        bool busy = _sheet.Length > 1 && _activity != null && _activity.IsBusy && (_building == null || _building.IsOperational);
        if (!busy)
        {
            _time = 0f;
            Show(0);
            return;
        }

        _time += Time.deltaTime;
        Show(1 + (int)(_time * _fps) % (_sheet.Length - 1));
    }

    private void Show(int index)
    {
        if (_sheet == null || index == _shown) return;
        _shown = index;
        _renderer.sprite = _sheet[index];
    }

    /// <summary>슬롯 시트의 칸들. 그림이 없으면 null.</summary>
    public static Sprite[] FramesOf(string slot)
    {
        if (string.IsNullOrEmpty(slot)) return null;
        if (s_frames.TryGetValue(slot, out Sprite[] cached)) return cached;

        Sprite art = ArtSlotTableSO.GetArt(slot);
        Sprite[] frames = null;
        if (art != null && art.texture != null)
        {
            // 가정: 시트 = 텍스처 한 장 전체(가로 한 줄, Art 폴더는 아틀라스에 안 넣음 — ArtSlotImporter). 칸은 텍스처 왼쪽 끝부터.
            // 아틀라스에 넣으면 texture가 아틀라스가 되어 깨진다 — 그때는 표에 칸 전부를 담을 것.
            Texture2D tex = art.texture;
            int cell = Mathf.RoundToInt(art.rect.height);
            int count = cell > 0 ? tex.width / cell : 0;
            if (cell > 0 && (tex.width % cell != 0 || tex.height != cell))
                Debug.LogWarning($"[BuildingWorkAnim] {slot} 시트가 가로 정사각 칸 한 줄이 아니다({tex.width}x{tex.height}, 칸 {cell}).");
            if (count > 0)
            {
                frames = new Sprite[count];
                for (int i = 0; i < count; i++)
                {
                    frames[i] = Sprite.Create(tex, new Rect(i * cell, art.rect.y, cell, cell), new Vector2(0.5f, 0.5f),
                        ArtSlotTableSO.PixelsPerUnit, 0, SpriteMeshType.FullRect);
                    frames[i].name = slot + "_" + i;
                    frames[i].hideFlags = HideFlags.DontSave;
                }
            }
        }

        s_frames[slot] = frames;
        return frames;
    }

    private static void ClearFrames()
    {
        foreach (Sprite[] frames in s_frames.Values)
        {
            if (frames == null) continue;
            foreach (Sprite s in frames)
                if (s != null) DestroyImmediate(s);
        }
        s_frames.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => ClearFrames();

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
    private static void HookPlayMode()
    {
        UnityEditor.EditorApplication.playModeStateChanged += state =>
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode) ClearFrames();
        };
    }
#endif
}
