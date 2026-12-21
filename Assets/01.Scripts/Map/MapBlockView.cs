using System.Collections.Generic;
using UnityEngine;

/// <summary>설치 블록의 내구도 막대. 깎인 블록만 보인다. <see cref="FieldMap"/>이 붙인다 — 판정은 <see cref="MapBlocks"/>.</summary>
public class MapBlockView : MonoBehaviour
{
    private readonly Dictionary<Vector2Int, DurabilityBar> _bars = new();
    private MapBlocks _blocks;

    public void Bind(MapBlocks blocks)
    {
        if (_blocks != null) _blocks.OnBlockHealthChangedEvent -= HandleChanged;
        foreach (DurabilityBar bar in _bars.Values)
            if (bar != null) Destroy(bar.transform.parent.gameObject);
        _bars.Clear();

        _blocks = blocks;
        if (_blocks != null) _blocks.OnBlockHealthChangedEvent += HandleChanged;
    }

    private void OnDestroy() => Bind(null);

    private void HandleChanged(Vector2Int cell, int health, int max)
    {
        if (health <= 0)
        {
            if (_bars.Remove(cell, out DurabilityBar gone) && gone != null) Destroy(gone.transform.parent.gameObject);
            EffectPlayer.Play(PoolType.FX_DefaultHit, _blocks.Grid.CellCenter(cell), Vector2.up);
            return;
        }

        if (!_bars.TryGetValue(cell, out DurabilityBar bar) || bar == null)
        {
            GameObject anchor = new($"Block_{cell.x}_{cell.y}");
            anchor.transform.SetParent(transform, false);
            anchor.transform.position = _blocks.Grid.CellCenter(cell);
            bar = DurabilityBar.Create(anchor.transform, 1f);
            _bars[cell] = bar;
        }

        bar.Set(health, max);
    }
}
