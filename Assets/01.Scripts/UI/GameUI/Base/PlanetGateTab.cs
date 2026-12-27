using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 행성 지도의 "게이트" 탭 — 대형 프로젝트 전진 게이트(<see cref="ProjectService"/>). 줄 = 단계, 다음 단계만 착공.
/// 값은 착공할 때 기지 창고에서 낸다. 짓는 동안 남은 시간을 보인다(<see cref="PanelPlanetMap"/>가 1초마다 다시 그린다).
/// </summary>
public class PlanetGateTab : MonoBehaviour
{
    [SerializeField] private UIListRow _rowTemplate;
    [SerializeField] private RectTransform _rowRoot;
    [SerializeField] private TextMeshProUGUI _text;
    [SerializeField] private UnityEngine.UI.Button _buttonBuild;
    [SerializeField] private TextMeshProUGUI _textBuild;

    private readonly List<UIListRow> _rows = new();
    private int _picked = -1;
    private int _lastDone = -1;

    private static ProjectDataSO Gate => ProjectService.Find(ProjectService.ForwardGateId);
    private static PlayerProfile Profile => PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null;

    private void Awake()
    {
        if (_buttonBuild != null) _buttonBuild.onClick.AddListener(() => { BeginGate(); Render(); });
    }

    private static void BeginGate()
    {
        ProjectDataSO gate = Gate;
        if (gate != null && !BaseCommands.Run(BaseCommands.Global(BaseCommandType.ProjectBegin, gate.Id), out string reason)) Toast.Warn(reason);
    }

    public void Render()
    {
        ProjectDataSO gate = Gate;
        ProjectState state = ProjectService.State;
        if (gate == null || state == null) return;

        ProjectService.Settle();
        ProjectRecord record = state.Find(gate.Id);
        int done = record != null ? record.stage : 0;
        bool building = record != null && record.building;
        UIPaletteSO palette = UIPaletteSO.Current;
        CostWallet wallet = StorageRoute.WalletOf(Profile);

        // 단계가 끝나면 다음 단계로 옮긴다 — 끝난 단계에 머물면 착공 버튼이 꺼진 채로 보인다.
        if (_picked < 0 || _picked >= gate.StageCount || done != _lastDone) _picked = Mathf.Min(done, gate.StageCount - 1);
        _lastDone = done;

        UIListRow.EnsureRows(_rows, _rowTemplate, _rowRoot, gate.StageCount, row => { _picked = (int)row.Payload; Render(); });
        for (int i = 0; i < gate.StageCount; i++)
        {
            string sub;
            if (i < done) sub = $"<color=#{UIPaletteSO.Hex(palette.good)}>{Localization.Get("ui.gate.done", "완료")}</color>";
            else if (i == done && building) sub = $"<color=#{UIPaletteSO.Hex(palette.accent)}>{Localization.Format("ui.gate.building", "짓는 중 · {0}", Remaining(record))}</color>";
            else if (i == done) sub = Localization.Get("ui.gate.next", "다음 단계");
            else sub = $"<color=#{UIPaletteSO.Hex(palette.textDim)}>{Localization.Get("ui.gate.later", "이전 단계 필요")}</color>";

            _rows[i].Payload = i;
            _rows[i].Set(null, $"{i + 1}. {gate.StageName(i)}", sub, string.Empty, i == _picked);
        }

        if (_text != null) _text.text = Detail(gate, done, building, record, wallet, palette);

        if (_buttonBuild != null) _buttonBuild.interactable = ProjectService.BlockReason(gate, wallet) == null && _picked == done;
        if (_textBuild != null) _textBuild.text = Localization.Get("ui.gate.build", "착공");
    }

    private string Detail(ProjectDataSO gate, int done, bool building, ProjectRecord record, CostWallet wallet, UIPaletteSO palette)
    {
        string dim = UIPaletteSO.Hex(palette.textDim);
        StringBuilder sb = new();
        sb.Append("<b>").Append(gate.DisplayName).Append("</b>  ")
          .Append($"<color=#{dim}>{done} / {gate.StageCount}</color>\n");
        if (done == 0 && !string.IsNullOrEmpty(gate.Description)) sb.Append(gate.Description).Append('\n');

        int threatBonus = ProjectService.ThreatCapBonus;
        if (threatBonus > 0) sb.Append(Localization.Format("ui.gate.cap", "지금 위협 상한 +{0}", threatBonus)).Append('\n');

        ProjectStage stage = _picked >= 0 && _picked < gate.StageCount ? gate.Stages[_picked] : null;
        if (stage != null)
        {
            sb.Append("\n<b>").Append(_picked + 1).Append(". ").Append(gate.StageName(_picked)).Append("</b>\n");
            if (!string.IsNullOrEmpty(stage.description)) sb.Append(Localization.Get($"project.{gate.Id}.stage{_picked + 1}.desc", stage.description)).Append('\n');
            sb.Append(Localization.Get("ui.gate.effect", "효과")).Append("  ").Append(EffectText(stage)).Append('\n');

            if (_picked >= done)
            {
                sb.Append(Localization.Get("ui.support.cost", "값")).Append("  ").Append(CostText(stage.cost, wallet, palette)).Append('\n');
                sb.Append(Localization.Get("ui.gate.time", "시간")).Append("  ").Append(TimeText(stage.seconds * 1000L)).Append('\n');
            }

            if (_picked == done && building)
                sb.Append($"<color=#{UIPaletteSO.Hex(palette.accent)}>{Localization.Format("ui.gate.remaining", "남은 시간 {0}", Remaining(record))}</color>\n");
        }

        if (_picked == done && !building) sb.Append($"<color=#{dim}>{Localization.Get("ui.gate.hint", "값은 착공할 때 기지 창고에서 낸다")}</color>");
        return sb.ToString();
    }

    private static string EffectText(ProjectStage stage)
    {
        switch (stage.effect)
        {
            case ProjectEffectType.ThreatCap:
                return Localization.Format("ui.gate.effectCap", "모든 지역 위협 상한 +{0}", stage.value);
            case ProjectEffectType.RevealRegion:
            case ProjectEffectType.FinalRegion:
                RegionDataSO region = RegionDatabaseSO.Find(stage.value);
                string name = region != null ? region.DisplayName : $"#{stage.value}";
                return stage.effect == ProjectEffectType.FinalRegion
                    ? Localization.Format("ui.gate.effectFinal", "최종 지역 {0}의 좌표를 밝힌다", name)
                    : Localization.Format("ui.gate.effectReveal", "지역 {0}의 좌표를 밝힌다", name);
            default:
                return "-";
        }
    }

    private static string CostText(IReadOnlyList<ItemAmount> cost, CostWallet wallet, UIPaletteSO palette)
    {
        StringBuilder sb = new();
        for (int i = 0; i < cost.Count; i++)
        {
            if (!cost[i].IsValid) continue;
            if (sb.Length > 0) sb.Append(" · ");
            bool has = wallet != null && wallet.Has(cost[i].item.Id, cost[i].count);
            sb.Append($"<color=#{UIPaletteSO.Hex(has ? palette.text : palette.bad)}>{cost[i].item.DisplayName} ×{cost[i].count}</color>");
        }

        return sb.ToString();
    }

    private static string Remaining(ProjectRecord record) => record == null ? string.Empty : TimeText(record.endMs - WorldClock.NowMs);

    private static string TimeText(long ms)
    {
        long sec = System.Math.Max(0, (ms + 999) / 1000);
        if (sec >= 3600) return Localization.Format("ui.time.hm", "{0}시간 {1}분", sec / 3600, sec % 3600 / 60);
        if (sec >= 60) return Localization.Format("ui.time.ms", "{0}분 {1}초", sec / 60, sec % 60);
        return Localization.Format("ui.time.s", "{0}초", sec);
    }
}
