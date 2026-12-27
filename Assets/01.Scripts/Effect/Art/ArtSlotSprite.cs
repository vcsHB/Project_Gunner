using UnityEngine;

/// <summary>
/// 이 SpriteRenderer를 아트 슬롯에 잇는다. 슬롯에 그린 그림이 있으면 Awake에서 바꾸고, 없으면 지금 임시 그림 그대로.
/// <see cref="_fitPlaceholderBox"/> — 임시 그림이 차지하던 크기(월드)에 맞춰 늘린다. 판정 콜라이더가 같은 Transform이라 크기를 지킨다.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class ArtSlotSprite : MonoBehaviour
{
    [Tooltip("ArtSlotTable의 슬롯 이름 = Art 폴더의 파일 이름.")]
    [SerializeField] private string _slot;

    [Tooltip("켜면 임시 그림의 크기에 맞춰 늘린다(Transform 그대로, 판정 유지). 끄면 그린 크기(px / PPU) 그대로.")]
    [SerializeField] private bool _fitPlaceholderBox = true;

    [Tooltip("켜면 그림으로 바꿀 때 색을 흰색으로 — 임시 그림의 구분 색이 그림을 물들이지 않게.")]
    [SerializeField] private bool _clearTint;

    [Tooltip("그림으로 바꾸면 끄는 임시 조각들(그림 한 장이 대신하는 것). 그림이 없으면 그대로 둔다.")]
    [SerializeField] private GameObject[] _hideWithArt;

    public string Slot => _slot;

    /// <summary>
    /// 그림 + 크기를 베낀다(파편·잔해·실드 잔상). 슬롯 그림은 Sliced + size로 임시 그림 크기에 맞춰져 있어 sprite만 베끼면 그린 크기로 나온다.
    /// </summary>
    public static void CopyShape(SpriteRenderer from, SpriteRenderer to)
    {
        to.sprite = from.sprite;
        to.drawMode = from.drawMode;
        if (from.drawMode != SpriteDrawMode.Simple)
        {
            to.tileMode = from.tileMode;
            to.size = from.size;
        }
    }

    private void Awake()
    {
        Sprite art = ArtSlotTableSO.GetArt(_slot);
        if (art == null) return;

        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        Sprite before = sr.sprite;
        sr.sprite = art;
        if (_clearTint) sr.color = Color.white;
        if (_hideWithArt != null)
            foreach (GameObject go in _hideWithArt)
                if (go != null) go.SetActive(false);

        // Sliced/Tiled는 이미 size가 크기를 정한다.
        if (sr.drawMode != SpriteDrawMode.Simple || !_fitPlaceholderBox || before == null) return;

        // 임시 그림의 크기(로컬)로 늘린다 — Transform은 그대로. 그림은 Full Rect로 들여온다(ArtSlotImporter).
        Vector2 from = before.bounds.size;
        sr.drawMode = SpriteDrawMode.Sliced;
        sr.size = from;
    }
}
