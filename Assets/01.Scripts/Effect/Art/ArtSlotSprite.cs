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

    public string Slot => _slot;

    private void Awake()
    {
        Sprite art = ArtSlotTableSO.GetArt(_slot);
        if (art == null) return;

        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        Sprite before = sr.sprite;
        sr.sprite = art;

        // Sliced/Tiled는 이미 size가 크기를 정한다.
        if (sr.drawMode != SpriteDrawMode.Simple || !_fitPlaceholderBox || before == null) return;

        // 임시 그림의 크기(로컬)로 늘린다 — Transform은 그대로. 그림은 Full Rect로 들여온다(ArtSlotImporter).
        Vector2 from = before.bounds.size;
        sr.drawMode = SpriteDrawMode.Sliced;
        sr.size = from;
    }
}
