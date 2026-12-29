using TMPro;
using UnityEngine;

/// <summary>
/// 탈출 진행 표시. 탈출 지점 안에 있거나 진행도가 조금이라도 찼으면 화면 위쪽에 한 줄 띄운다.
/// 진행도는 <see cref="ExtractionZone"/>이 들고, 여기는 읽기만 한다. 씬에 지점이 여럿이면 진행도가 가장 높은 것.
/// </summary>
public class PartExtractionStatus : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _text;

    [SerializeField] private string _insideKey = "ui.extract.inside";
    [Tooltip("{0} = 퍼센트, {1} = 남은 초(올림).")]
    [SerializeField] private string _insideFallback = "탈출 중 {0}% — {1}초";

    [SerializeField] private string _pausedKey = "ui.extract.paused";
    [SerializeField] private string _pausedFallback = "탈출 중단 {0}% — 탈출 지점으로 돌아가세요";

    [SerializeField] private string _closedKey = "ui.extract.closed";
    [SerializeField] private string _closedFallback = "탈출구 닫힘 — 보스를 잡아 비상 신호기를 들고 오면 다시 열린다";

    private int _lastPercent = -1;
    private bool _lastInside;
    private bool _lastOpen = true;
    private int _lastSeconds = -1;

    private void Awake()
    {
        if (_text == null) _text = GetComponentInChildren<TextMeshProUGUI>(true);
        SetVisible(false);
    }

    private void Update()
    {
        ExtractionZone zone = PickZone();
        bool show = zone != null && (zone.IsInside || zone.Progress > 0f);

        SetVisible(show);
        if (!show) return;

        int percent = Mathf.FloorToInt(zone.Progress * 100f);
        int seconds = Mathf.CeilToInt(zone.Remaining);
        if (percent == _lastPercent && seconds == _lastSeconds && zone.IsInside == _lastInside && zone.IsOpen == _lastOpen) return;

        _lastPercent = percent;
        _lastSeconds = seconds;
        _lastInside = zone.IsInside;
        _lastOpen = zone.IsOpen;

        _text.text = !zone.IsOpen ? Localization.Get(_closedKey, _closedFallback)
            : zone.IsInside
            ? Localization.Format(_insideKey, _insideFallback, percent, seconds)
            : Localization.Format(_pausedKey, _pausedFallback, percent);
    }

    private static ExtractionZone PickZone()
    {
        ExtractionZone best = null;

        for (int i = 0; i < ExtractionZone.All.Count; i++)
        {
            ExtractionZone zone = ExtractionZone.All[i];
            if (best == null || zone.IsInside && !best.IsInside || zone.Progress > best.Progress) best = zone;
        }

        return best;
    }

    // 글자만이 아니라 자식 전부(배경 그라데이션 포함) — 캔버스가 프리팹이 된 뒤 주둔지에서도 배경만 떠 있었다.
    private void SetVisible(bool visible)
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            GameObject child = transform.GetChild(i).gameObject;
            if (child.activeSelf != visible) child.SetActive(visible);
        }
    }
}
