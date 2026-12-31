using AEAssist4.Framework.MemApi;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;

namespace AEAssist4.DutyFlow;

internal sealed partial class DutyFlowModule
{
    /// <summary>仅在本阶段尚未勾选交装时推荐唯一可用的服务，不自动转交已启用的任务。</summary>
    internal static DutyTurnInProvider? ResolveTurnInProvider(DutyLoopOptions options, DutyLoopPhase phase,
        bool hasCrossSort, bool hasAutoRetainer)
    {
        if ((options.TurnInPhases & phase) == 0 && hasCrossSort != hasAutoRetainer)
            return hasCrossSort ? DutyTurnInProvider.CrossSort : DutyTurnInProvider.AutoRetainer;
        return options.Settings(phase).TurnInProvider switch
        {
            DutyTurnInProvider.CrossSort when hasCrossSort => DutyTurnInProvider.CrossSort,
            DutyTurnInProvider.AutoRetainer when hasAutoRetainer => DutyTurnInProvider.AutoRetainer,
            _ => null
        };
    }

    internal static bool SetTurnInProvider(DutyLoopOptions options, DutyLoopPhase phase, DutyTurnInProvider provider)
    {
        if (!Enum.IsDefined(provider)) return false;
        var settings = options.Settings(phase);
        if (settings.TurnInProvider == provider) return false;
        settings.TurnInProvider = provider;
        return true;
    }

    private readonly int[] _companyPage = [-1, -1, -1];
    private string[] _companyTabs = [];

    private bool DrawCompanySwitches(DutyLoopOptions options, DutyLoopPhase phase)
    {
        var provider = ResolveTurnInProvider(options, phase, _hasCrossSortCompany, _hasAutoRetainer);
        var wasOn = (options.TurnInPhases & phase) != 0;
        options.TurnInPhases = InlinePhase("dutyflow.loop.delivery", options.TurnInPhases, phase, provider.HasValue);
        var enabled = !wasOn && (options.TurnInPhases & phase) != 0;
        if (enabled && provider.HasValue) SetTurnInProvider(options, phase, provider.Value);
        var exchanges = options.ExchangePhases;
        options.ExchangePhases = InlinePhase("dutyflow.loop.exchange", exchanges, phase, _hasCrossSortCompany);
        if (!provider.HasValue && wasOn)
            UiText.Wrapped(App.Loc("dutyflow.loop.offline_hint")); // 原交装插件离线，不自动切换

        var exchangeEnabled = (options.ExchangePhases & ~exchanges) != 0;
        if (enabled || exchangeEnabled) _companyPage[_loopTab] = exchangeEnabled ? 1 : 0;
        return enabled || exchangeEnabled;
    }

    private string _loopSettingsIssue = "";

    private void DrawCrossSortPage(string page)
    {
        if (IslandButton.Draw("##df-open-" + page, App.Loc("dutyflow.loop.open_cross"), // 打开 CrossSort 对应设置
                IslandButtonKind.Bordered, UiColors.Accent()))
            _loopSettingsIssue = MemApiDutyLoop.OpenCrossSortSettings(_pluginInterface, page) == "opened" ? "" : page;
        if (_loopSettingsIssue == page)
            UiText.Wrapped(App.Loc("dutyflow.loop.open_missing_hint")); // 手动打开设置
    }

    private void DrawCompanySettings(DutyLoopOptions options, DutyLoopPhase phase)
    {
        var settings = options.Settings(phase);
        // 切换规则页只改变当前阶段的编辑视图，实际启用仍由上方开关决定。
        ref var page = ref _companyPage[_loopTab];
        if (page < 0)
            page = (options.ExchangePhases & phase) != 0 && (options.TurnInPhases & phase) == 0 ? 1 : 0;
        UiLayout.Spacer();
        SegmentedTabs.Draw("##df-company-page", _companyTabs, ref page);
        if (page == 0)
            DrawDeliverySettings(options, phase, settings);
        else
            DrawExchangeSettings(settings, (options.TurnInPhases & phase) != 0);

        UiLayout.Divider();
        settings.TravelToCompany = LoopFlag("dutyflow.loop.travel", settings.TravelToCompany, _hasLifestream);
        if (!_hasLifestream)
        {
            var hint = App.Loc("dutyflow.loop.travel_missing_hint"); // 需要 Lifestream
            InlineLoopControl(hint);
            RuleNote(hint);
        }
        UiLayout.Divider();
    }

    private void DrawDeliverySettings(DutyLoopOptions options, DutyLoopPhase phase, DutyLoopPhaseSettings settings)
    {
        if (!_hasCrossSortCompany && !_hasAutoRetainer)
            RuleNote(App.Loc("dutyflow.loop.delivery_missing_hint")); // 缺少交装插件
        if (_hasCrossSortCompany && _hasAutoRetainer)
        {
            UiText.Label(App.Loc("dutyflow.loop.provider")); // 交装服务
            var selected = (int)settings.TurnInProvider;
            if (SegmentedTabs.Draw("##df-provider", Providers, ref selected))
                _changed |= SetTurnInProvider(options, phase, (DutyTurnInProvider)selected);
        }
        else if ((_hasCrossSortCompany || _hasAutoRetainer) &&
                 ResolveTurnInProvider(options, phase, _hasCrossSortCompany, _hasAutoRetainer) == null)
        {
            var label = _hasCrossSortCompany
                ? App.Loc("dutyflow.loop.use_cross") // 本阶段改用 CrossSort
                : App.Loc("dutyflow.loop.use_ar"); // 本阶段改用 AutoRetainer
            if (IslandButton.Draw("##df-switch-delivery", label, IslandButtonKind.Bordered, UiColors.Accent()))
                _changed |= SetTurnInProvider(options, phase, _hasCrossSortCompany ? DutyTurnInProvider.CrossSort : DutyTurnInProvider.AutoRetainer);
        }

        var provider = ResolveTurnInProvider(options, phase, _hasCrossSortCompany, _hasAutoRetainer);
        settings.TurnInUseSlotLimit = LoopFlag("dutyflow.loop.limit", settings.TurnInUseSlotLimit);
        if (settings.TurnInUseSlotLimit)
            settings.TurnInAtMostSlots = RuleNumber("dutyflow.loop.at_most", settings.TurnInAtMostSlots, 0, 140);
        if ((provider ?? settings.TurnInProvider) == DutyTurnInProvider.AutoRetainer)
            UiText.Wrapped(App.Loc("dutyflow.loop.arrisk_hint")); // 按 AutoRetainer 设置执行
        else
            DrawTurnInRules(settings);
    }

    private void DrawExchangeSettings(DutyLoopPhaseSettings settings, bool deliveryEnabled)
    {
        if (!_hasCrossSortCompany)
            RuleNote(App.Loc("dutyflow.loop.exchange_missing_hint")); // 缺少军票兑换插件

        settings.ExchangeAbove = RuleNumber("dutyflow.loop.above", settings.ExchangeAbove, 0, 99999);
        settings.KeepSeals = RuleNumber("dutyflow.loop.keep", settings.KeepSeals, 0, 99999);
        settings.MaxExchangeQuantity = RuleNumber("dutyflow.loop.qty", settings.MaxExchangeQuantity, 1, 99);
        if (settings.ExchangeAbove <= settings.KeepSeals)
            UiBanner.Warning(App.Loc("dutyflow.loop.bad_hint")); // 触发值不高于保留值
        RuleNote(deliveryEnabled
            ? App.Loc("dutyflow.loop.risk_hint") // 交装前后各可兑换一笔
            : App.Loc("dutyflow.loop.exchange_hint")); // 按门槛与保留量兑换
        UiLayout.Divider();
        DrawExchangePicker(settings);
    }
}
