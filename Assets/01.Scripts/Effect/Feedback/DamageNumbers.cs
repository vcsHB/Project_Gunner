using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 피해 숫자 — 맞은 자리에서 떠오르며 사라진다. <see cref="Health.OnAnyDamagedEvent"/> 하나를 듣는다.
///
/// | 맞은 것 | 색 |
/// |---|---|
/// | 적 몸 | 흰색 · 치명 노랑 · 초치명 주황(크게) |
/// | 실드만 | 하늘색 |
/// | 내 기체 | 빨강 |
///
/// 씬에 놓지 않는다 — 플레이 시작 때 스스로 생긴다(<see cref="HitStopFeedback"/>와 같은 방식). 글자는 직접 모아 다시 쓴다(풀 타입 안 씀).
/// 같은 대상에 짧게 연달아 오는 숫자는 옆으로 번갈아 비킨다 — 연출이라 무작위를 쓰지 않는다.
/// </summary>
public class DamageNumbers : MonoBehaviour
{
    private const float Lifetime = 0.7f;
    private const float Rise = 0.9f;
    private const float FontSize = 4.5f;
    private const int Capacity = 48;

    private static readonly Color Normal = Color.white;
    private static readonly Color Critical = new(1f, 0.86f, 0.25f);
    private static readonly Color SuperCritical = new(1f, 0.55f, 0.15f);
    private static readonly Color ShieldOnly = new(0.45f, 0.85f, 1f);
    private static readonly Color Self = new(1f, 0.35f, 0.3f);

    private class Entry
    {
        public TextMeshPro text;
        public Vector2 origin;
        public float born;
        public Color color;
    }

    private readonly List<Entry> _active = new();
    private readonly Stack<Entry> _free = new();
    private int _sortingLayer;
    private int _sequence;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        GameObject go = new("[DamageNumbers]");
        DontDestroyOnLoad(go);
        go.AddComponent<DamageNumbers>();
    }

    private void Awake()
    {
        SortingLayer[] layers = SortingLayer.layers;
        _sortingLayer = layers.Length > 0 ? layers[^1].id : 0;
    }

    private void OnEnable() => Health.OnAnyDamagedEvent += HandleDamaged;

    private void OnDisable() => Health.OnAnyDamagedEvent -= HandleDamaged;

    private void HandleDamaged(Health health, DamageData data)
    {
        if (!data.hasHitPoint) return;

        float amount = data.armorDamage + data.shieldDamage;
        if (amount < 0.5f) return;

        bool self = health.Owner != null && health.Owner == PlayerPilot.LocalMecha;
        Color color = self ? Self
            : data.armorDamage <= 0f ? ShieldOnly
            : data.isSuperCritical ? SuperCritical
            : data.isCritical ? Critical
            : Normal;

        Vector2 point = data.hasArmorPoint ? data.armorPoint : data.hitPoint;
        int side = _sequence++ % 3 - 1; // -1, 0, 1
        Show(Mathf.RoundToInt(amount).ToString(), point + new Vector2(side * 0.35f, 0.3f), color, data.isSuperCritical ? 1.35f : data.isCritical ? 1.15f : 1f);
    }

    private void Show(string value, Vector2 at, Color color, float scale)
    {
        Entry entry;
        if (_free.Count > 0) entry = _free.Pop();
        else if (_active.Count >= Capacity)
        {
            entry = _active[0];
            _active.RemoveAt(0);
        }
        else entry = Make();

        entry.text.gameObject.SetActive(true);
        entry.text.text = value;
        entry.text.fontSize = FontSize * scale;
        entry.text.color = color;
        entry.color = color;
        entry.origin = at;
        entry.born = Time.time;
        entry.text.transform.position = at;
        _active.Add(entry);
    }

    private Entry Make()
    {
        GameObject go = new("DamageNumber");
        go.transform.SetParent(transform, false);

        TextMeshPro text = go.AddComponent<TextMeshPro>();
        text.alignment = TextAlignmentOptions.Center;
        text.fontStyle = FontStyles.Bold;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.outlineWidth = 0.25f;
        text.outlineColor = new Color32(0, 0, 0, 200);
        text.rectTransform.sizeDelta = new Vector2(4f, 1.5f);

        MeshRenderer renderer = text.GetComponent<MeshRenderer>();
        renderer.sortingLayerID = _sortingLayer;
        renderer.sortingOrder = 500;

        return new Entry { text = text };
    }

    private void LateUpdate()
    {
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            Entry entry = _active[i];
            float t = (Time.time - entry.born) / Lifetime;

            if (t >= 1f)
            {
                entry.text.gameObject.SetActive(false);
                _active.RemoveAt(i);
                _free.Push(entry);
                continue;
            }

            // 빨리 떠올라 멈칫하고, 뒤 절반에 사라진다.
            float rise = 1f - (1f - t) * (1f - t);
            entry.text.transform.position = entry.origin + Vector2.up * (Rise * rise);

            Color c = entry.color;
            c.a = t < 0.5f ? 1f : 1f - (t - 0.5f) * 2f;
            entry.text.color = c;
        }
    }
}
