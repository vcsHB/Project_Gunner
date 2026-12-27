using UnityEngine;

/// <summary>
/// 잔해 적재함(<see cref="LootWreckSpawner"/>)에 그림이 붙었는지 한 번 본다. 안 붙었으면 경고 — 안 보이는 적재함은 못 찾는 전리품이다.
/// 연출(<see cref="PartBreakFeedback"/>)이 없는 유닛에 <see cref="PartWreckLoot"/>·<see cref="WreckLoot"/>를 붙였을 때 걸린다. 확인 뒤 스스로 빠진다.
/// </summary>
public class LootWreckVisualCheck : MonoBehaviour
{
    private void Start()
    {
        if (GetComponentInChildren<SpriteRenderer>(true) == null)
            Debug.LogWarning($"[Loot] {name} 잔해 적재함에 그림이 없습니다 — 그 유닛에 PartBreakFeedback이 있는지 볼 것.", this);

        Destroy(this);
    }
}
