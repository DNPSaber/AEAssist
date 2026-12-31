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

        return enabled || (options.ExchangePhases & ~exchanges) != 0;
    }

    private string _loopSettingsIssue = "";

    private void DrawCrossSortPage(string page)
    {
        if (IslandButton.Draw("##df-open-" + page, App.Loc("dutyflow.loop.open_cross"), // 打开 CrossSort 对应设置
                IslandButtonKind.Bordered, UiColors.Accent()))
            _loopSettingsIssue = MemApiDutyLoop.CrossSortSettings(_pluginInterface, page) == "opened" ? "" : page;
        if (_loopSettingsIssue == page)
            UiText.Wrapped(App.Loc("dutyflow.loop.open_missing_hint")); // 手动打开设置
    }

    internal static bool TryImportExchange(DutyLoopPhaseSettings settings, string value)
    {
        if (value.Length is < 5 or > 15) return false;
        var parts = value.Split('|');
        if (parts.Length != 3 || !uint.TryParse(parts[0], out var product) || product is 0 or >= 1000000 ||
            !int.TryParse(parts[1], out var reserve) || reserve is < 0 or > 99999 ||
            !int.TryParse(parts[2], out var limit) || limit is < 1 or > 99) return false;
        settings.ExchangeItemId = product;
        settings.KeepSeals = reserve;
        settings.MaxExchangeQuantity = limit;
        return true;
    }

    private void DrawCompanySettings(DutyLoopOptions options, DutyLoopPhase phase)
    {
        var settings = options.Settings(phase);
        if (!_hasCrossSortCompany && !_hasAutoRetainer)
            UiText.Wrapped(App.Loc("dutyflow.loop.delivery_missing_hint")); // 缺少交装插件
        if (!_hasCrossSortCompany)
            UiText.Wrapped(App.Loc("dutyflow.loop.exchange_missing_hint")); // 缺少军票兑换插件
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
        if (provider.HasValue || (options.TurnInPhases & phase) != 0)
        {
            UiText.Wrapped((provider ?? settings.TurnInProvider) == DutyTurnInProvider.AutoRetainer
                ? App.Loc("dutyflow.loop.arrisk_hint") // 按 AutoRetainer 设置执行
                : App.Loc("dutyflow.loop.turn_hint")); // 在 CrossSort 设置目标
            if (_hasCrossSortCompany && provider == DutyTurnInProvider.CrossSort) DrawCrossSortPage("delivery");
            settings.TurnInUseSlotLimit = LoopFlag("dutyflow.loop.limit", settings.TurnInUseSlotLimit);
            if (settings.TurnInUseSlotLimit)
                settings.TurnInAtMostSlots = LoopNumber("dutyflow.loop.at_most", settings.TurnInAtMostSlots, 0, 140);
        }

        if ((options.ExchangePhases & phase) != 0)
        {
            UiText.Label(App.Loc("dutyflow.loop.exchange")); // 使用军票兑换
            if (_hasCrossSortCompany)
            {
                DrawCrossSortPage("exchange");
                if (IslandButton.Draw("##df-copy-exchange", App.Loc("dutyflow.loop.import_cross"), // 导入兑换商品、保留量和单笔上限
                        IslandButtonKind.Bordered, UiColors.Accent()))
                {
                    var imported = TryImportExchange(settings, MemApiDutyLoop.CrossSortSettings(_pluginInterface, ""));
                    _changed |= imported;
                    _loopSettingsIssue = imported ? "" : "import";
                }
                if (_loopSettingsIssue == "import")
                    UiText.Wrapped(App.Loc("dutyflow.loop.import_missing_hint")); // 未找到有效兑换参数
            }
            settings.ExchangeAbove = LoopNumber("dutyflow.loop.above", settings.ExchangeAbove, 0, 99999);
            settings.KeepSeals = LoopNumber("dutyflow.loop.keep", settings.KeepSeals, 0, 99999);
            settings.ExchangeItemId = (uint)LoopNumber("dutyflow.loop.item", (int)settings.ExchangeItemId, 0, 999999);
            var name = settings.ExchangeItemId == 0 ? null : _data.GetItemName(settings.ExchangeItemId);
            if (!string.IsNullOrEmpty(name)) UiText.Wrapped(name);
            if (string.IsNullOrEmpty(name) || settings.ExchangeAbove <= settings.KeepSeals)
                UiBanner.Warning(App.Loc("dutyflow.loop.bad_hint")); // 物品无效或触发值不高于保留值
            settings.MaxExchangeQuantity = LoopNumber("dutyflow.loop.qty", settings.MaxExchangeQuantity, 1, 99);
            UiText.Wrapped(App.Loc("dutyflow.loop.risk_hint")); // 交装前后各可兑换一笔
        }

        settings.TravelToCompany = LoopFlag("dutyflow.loop.travel", settings.TravelToCompany, _hasLifestream);
        if (!_hasLifestream) UiText.Wrapped(App.Loc("dutyflow.loop.travel_missing_hint")); // 前往军团需要 Lifestream
    }
}
