using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using System.Globalization;
using System.Runtime.CompilerServices;
using Dalamud.Game.ClientState.Objects.Enums;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using AozAction = Lumina.Excel.Sheets.AozAction;
using AozActionTransient = Lumina.Excel.Sheets.AozActionTransient;
using GearsetItemIndex = FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule.GearsetItemIndex;
using static AEAssist4.DutyFlow.DutyFlowPortResult;

namespace AEAssist4.Framework.MemApi;

/// <summary>只在框架帧采样主背包，按任务 ID 驱动可选军团服务。</summary>
internal sealed unsafe partial class MemApiDutyLoop(
    IDalamudPluginInterface plugins, IPlayerState player, IObjectTable objects, ICondition conditions, IClock clock,
    IDataManager data, ICommandManager commands)
    : IDutyLoopPort
{
    private enum Stage { Idle, Travel, CrossSort, AutoRetainer, Inventory, DrMateria }
    private Stage _stage;
    private DutyLoopAction _action;
    private DutyLoopOptions _options = new();
    private ulong _owner;
    private byte _company;
    private string _id = "";
    private long _submitted;
    private long _nextPoll;
    private bool _busyObserved;
    public bool CancelOnPause => _stage != Stage.Idle;
    private DutyLoopSnapshot _initial;
    private bool UnsafeState => NativeReadinessGuard.IsBetweenAreas(conditions)
        || conditions.Any(ConditionFlag.InCombat, ConditionFlag.BoundByDuty,
            ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95, ConditionFlag.LoggingOut);

    public bool TryRead(out DutyLoopSnapshot snapshot) => TryReadInventory(0, out snapshot, out _, out _);

    public bool TryCount(uint itemId, out int count)
    {
        count = 0;
        return itemId != 0 && TryReadInventory(itemId, out _, out count, out _);
    }

    private bool TryReadInventory(uint itemId, out DutyLoopSnapshot snapshot, out int count,
        out (byte Id, byte Rank) company)
    {
        company = default;
        snapshot = default;
        count = 0;
        if (!player.IsLoaded || player.ContentId == 0 || UnsafeState
            || InventoryManager.StaticAddressPointers.pInstance == null
            || PlayerState.StaticAddressPointers.pInstance == null)
            return false;
        try
        {
            var inv = InventoryManager.Instance();
            var state = PlayerState.Instance();
            if (inv == null || state == null) return false;
            var quantity = 0;
            for (var i = 0; i < 4; ++i)
            {
                var bag = inv->GetInventoryContainer((InventoryType)i);
                if (bag == null || !bag->IsLoaded || bag->Items == null || bag->Size != 35) return false;
                if (itemId != 0)
                    for (var slot = 0; slot < bag->Size; ++slot)
                        if (bag->Items[slot].ItemId == itemId)
                            quantity += bag->Items[slot].Quantity;
            }
            var gc = state->GrandCompany;
            var free = inv->GetEmptySlotsInBag();
            if (free > 140) return false;
            if (gc is >= 1 and <= 3)
            {
                var rank = state->GetGrandCompanyRank();
                snapshot = new((int)free, (int)inv->GetCompanySeals(gc), (int)inv->GetMaxCompanySeals(gc));
                company = (gc, rank);
            }
            else
                snapshot = new((int)free, 0, 0);
            count = quantity;
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public bool TryReadRested(out bool hasRestedXp)
    {
        hasRestedXp = false;
        if (!player.IsLoaded || UnsafeState || objects.LocalPlayer == null) return false;
        try
        {
            var hud = AgentHUD.Instance();
            if (hud == null) return false;
            hasRestedXp = hud->ExpRestedExperience > 0;
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 离线或原生地址尚未解析时无法判定，不能当作休息经验已耗尽。
            return false;
        }
    }

    // 图鉴编号和动作表行号不同。只缓存表内解锁条件，每次都读当前角色的习得状态。
    private Dictionary<int, uint>? _blueSpellLinks;

    private Dictionary<int, uint> ReadBlueSpellLinks()
    {
        var result = new Dictionary<int, uint>();
        var entries = data.GetExcelSheet<AozActionTransient>();
        foreach (var row in data.GetExcelSheet<AozAction>())
        {
            if (row.Rank == 0 || !entries.TryGetRow(row.RowId, out var entry) || entry.Number == 0 ||
                row.Action.ValueNullable is not { } action || action.UnlockLink.RowId == 0) continue;
            result[entry.Number] = action.UnlockLink.RowId;
        }
        return result;
    }

    public bool TryBlueSpell(int number, out bool learned)
    {
        learned = false;
        if (!player.IsLoaded || UnsafeState || number is < 1 or > 255 ||
            UIState.Addresses.IsUnlockLinkUnlockedOrQuestCompleted.Value == 0) return false;
        try
        {
            var state = UIState.Instance();
            if (state == null || !(_blueSpellLinks ??= ReadBlueSpellLinks()).TryGetValue(number, out var link)) return false;
            learned = state->IsUnlockLinkUnlockedOrQuestCompleted(link);
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    private const string CollectionCheck = "GlamourLog.IsContentComplete";
    private const string CrossSortCollection = "CrossSort.Collection.V1.Duty";

    internal static bool HasCollectionService(IDalamudPluginInterface plugins) => HasGate(plugins, CollectionCheck);
    internal static bool HasCrossSortCollection(IDalamudPluginInterface plugins) =>
        HasGate(plugins, CrossSortCollection) || HasCollectionDetails(plugins);

    internal static DutyCollectionProvider? ResolveCollectionProvider(DutyCollectionProvider preference,
        bool glamourLog, bool crossSort) => (glamourLog, crossSort) switch
    {
        (true, true) => preference,
        (true, false) => DutyCollectionProvider.GlamourLog,
        (false, true) => DutyCollectionProvider.CrossSort,
        _ => null
    };

    internal static bool TryReadCollectionProgress(string? progress, out bool complete)
    {
        complete = false;
        if (progress is not { Length: >= 3 and <= 21 }) return false;
        var separator = progress.IndexOf('|');
        if (separator < 1 || !Count(progress.AsSpan(0, separator), out var collected) ||
            !Count(progress.AsSpan(separator + 1), out var total) || total == 0 || collected > total)
            return false;
        complete = collected == total;
        return true;

        static bool Count(ReadOnlySpan<char> field, out uint count)
        {
            count = 0;
            return field.Length is >= 1 and <= 10 && !field.ContainsAnyExceptInRange('0', '9') &&
                   uint.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out count);
        }
    }

    public bool TryCollectionComplete(uint conditionId, DutyCollectionProvider preference, out bool complete)
    {
        complete = false;
        if (conditionId == 0 || !player.IsLoaded || UnsafeState) return false;
        var owner = player.ContentId;
        if (owner == 0) return false;
        try
        {
            // 仅在查询前选择来源。已选来源暂时读不到时等待，不能套用另一插件的判定。
            bool collected;
            switch (ResolveCollectionProvider(preference, HasCollectionService(plugins), HasCrossSortCollection(plugins)))
            {
                case DutyCollectionProvider.GlamourLog:
                    collected = plugins.GetIpcSubscriber<uint, bool>(CollectionCheck).InvokeFunc(conditionId);
                    break;
                case DutyCollectionProvider.CrossSort:
                    if (!HasGate(plugins, CrossSortCollection))
                    {
                        if (!TryCollectionItems(conditionId, out var details)) return false;
                        collected = details.All(item => item.Collected);
                        break;
                    }
                    var request = string.Create(CultureInfo.InvariantCulture, $"{owner}|{conditionId}");
                    var progress = plugins.GetIpcSubscriber<string, string>(CrossSortCollection).InvokeFunc(request);
                    if (!TryReadCollectionProgress(progress, out collected)) return false;
                    break;
                default:
                    return false;
            }
            if (!player.IsLoaded || player.ContentId != owner || UnsafeState) return false;
            complete = collected;
            return true;
        }
        catch (Exception boundaryError) { BoundaryDiagnostics.Record(boundaryError); return false; } // 可选插件可能刚刚卸载。
    }

    private const string CompanyChannel = "CrossSort.Company.V1.";

    internal static uint[] CrossSortBagGear(IDalamudPluginInterface pluginInterface)
    {
        try
        {
            var call = pluginInterface.GetIpcSubscriber<string, string>(CompanyChannel + "BagGear");
            return call.HasFunction ? ParseBagGear(call.InvokeFunc("")) : [];
        }
        catch (Exception boundaryError) { BoundaryDiagnostics.Record(boundaryError); return []; } // 背包不可用时仍可按名称添加保护。
    }

    internal static uint[] ParseBagGear(string? value)
    {
        if (value is not { Length: > 0 and < 980 }) return [];
        var entries = value.Split(',');
        if (entries.Length > 140) return [];
        var result = new List<uint>(entries.Length);
        foreach (var entry in entries)
        {
            if (!uint.TryParse(entry, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                    out var id) || id is 0 or > 999999) return [];
            if (!result.Contains(id)) result.Add(id);
        }
        return result.ToArray();
    }

    internal static string CrossSortOffers(IDalamudPluginInterface pluginInterface) =>
        QueryCrossSort(pluginInterface, CompanyChannel + "Offers", "");

    internal static string OpenCrossSortSettings(IDalamudPluginInterface pluginInterface, string page) =>
        QueryCrossSort(pluginInterface, "CrossSort.Duty.V1.OpenSettings", page);

    private static string QueryCrossSort(IDalamudPluginInterface pluginInterface, string channel, string argument)
    {
        try
        {
            var call = pluginInterface.GetIpcSubscriber<string, string>(channel);
            return call.HasFunction ? call.InvokeFunc(argument) ?? "" : "";
        }
        catch (Exception boundaryError) { BoundaryDiagnostics.Record(boundaryError); return ""; } // 兼容无快捷设置接口的旧版和热重载中的插件。
    }

    private const string SndBusy = "SomethingNeedDoing.IsAnyMacroRunning";

    internal static bool HasSndService(IDalamudPluginInterface pluginInterface) => HasBusyService(pluginInterface, SndBusy);

    internal static bool HasLifestreamBusyService(IDalamudPluginInterface pluginInterface) => HasBusyService(pluginInterface, "Lifestream.IsBusy");

    private static bool HasBusyService(IDalamudPluginInterface pluginInterface, string channel)
    {
        try { return pluginInterface.GetIpcSubscriber<bool>(channel) is { HasFunction: true }; }
        catch (Exception e) when (e is NotImplementedException or ObjectDisposedException) { BoundaryDiagnostics.Record(e); return false; }
    }

    public bool TrySndBusy(out bool busy) => TryBusy(SndBusy, out busy);

    public bool TryLifestreamBusy(out bool busy) => TryBusy("Lifestream.IsBusy", out busy);

    private bool TryBusy(string channel, out bool busy)
    {
        busy = false;
        try
        {
            var query = plugins.GetIpcSubscriber<bool>(channel);
            if (!query.HasFunction) return false;
            busy = query.InvokeFunc();
            return true;
        }
        catch (Exception boundaryError) { BoundaryDiagnostics.Record(boundaryError); return false; }
    }

    internal static bool IsPluginCommand(string? command)
    {
        if (command is not { Length: >= 2 and <= 500 } || command[0] != '/' ||
            char.IsWhiteSpace(command[1]) || command.Any(char.IsControl)) return false;
        var end = command.IndexOf(' ');
        var name = end < 0 ? command : command[..end];
        return !name.Equals(HostCommandService.MainCommand, StringComparison.OrdinalIgnoreCase);
    }

    public bool TryRunCommand(string command)
    {
        if (!player.IsLoaded || UnsafeState || !IsPluginCommand(command)) return false;
        // 只交给 Dalamud 已注册命令。找不到处理器时绝不回退到游戏聊天。
        try { return commands.ProcessCommand(command); }
        catch (Exception boundaryError) { BoundaryDiagnostics.Record(boundaryError); return false; }
    }

    public DutyFlowPortResult Start(DutyLoopAction action, DutyLoopOptions options)
    {
        if (_stage != Stage.Idle || !TryReadInventory(0, out _initial, out _, out var company))
            return Failed("Inventory services are unavailable.");
        _owner = player.ContentId;
        _company = company.Id;
        _action = action;
        _options = options.Clone();
        _id = Guid.NewGuid().ToString("N");
        _nextPoll = 0;
        try
        {
            if (action == DutyLoopAction.ExtractMateria)
            {
                if (options.MateriaProvider == DutyMateriaProvider.DailyRoutines) return StartDrMateria();
                if (!AvailableServices(plugins).Inventory) return Failed("CrossSort.Duty.V2 IPC is unavailable.");
                Begin(Stage.Inventory);
                return CrossResult(InventoryCall("Begin", FormattableString.Invariant($"{_id}|{_owner}|{(int)action}")));
            }
            if (action is DutyLoopAction.Desynthesize or DutyLoopAction.Restock or DutyLoopAction.StoreToFreeSlots)
            {
                var rules = _options.ResolvedPhaseSettings();
                if (action == DutyLoopAction.StoreToFreeSlots)
                {
                    if (!HasStorageService(plugins)) return Failed("CrossSort.Storage.V1 IPC is unavailable.");
                }
                else if (action == DutyLoopAction.Desynthesize)
                {
                    if (!HasDesynthRules(plugins)) return Failed("CrossSort.Inventory.V2 IPC is unavailable.");
                    if (rules?.DesynthProtectGearsetter == true && !HasGearsetter(plugins))
                        return Failed("Gearsetter upgrade protection is unavailable.");
                }
                else if (!HasInventoryRules(plugins)) return Failed("CrossSort.Inventory.V1 IPC is unavailable.");
                var request = InventoryRequest(_id, _owner, action, rules);
                if (request.Length == 0) return Failed("Invalid inventory rules.");
                Begin(Stage.Inventory);
                return CrossResult(InventoryCall("Begin", request));
            }
            if (_initial.MaxSeals <= 0 || action is not (DutyLoopAction.TurnIn or DutyLoopAction.Exchange))
                return Failed("Company services are unavailable.");
            if (action == DutyLoopAction.TurnIn && company.Rank <= 5)
                return Failed("Grand Company rank is too low for expert delivery.");
            if (action == DutyLoopAction.Exchange && (options.ExchangeItemId == 0 || options.ExchangeAbove <= options.KeepSeals))
                return Failed("Invalid exchange item or seal reserve.");
            if (MissingCompanyService() is { } reason) return Failed(reason);
            if (UsesCrossSort)
            {
                var request = Request();
                if (request.Length == 0) return Failed("Invalid company rules.");
                var ready = Cross("Check", request);
                if (ready != "ready") return Failed($"CrossSort · {ready}");
            }
            else if (Busy("AutoRetainer.PluginState.IsBusy")) return Failed("AutoRetainer is busy.");
            if (Nearby()) return Dispatch();
            if (!options.TravelToCompany) return Failed("Move within reach of your Grand Company officer.");
            if (!AvailableServices(plugins).Lifestream) return Failed("Lifestream travel IPC is unavailable.");
            if (Busy("Lifestream.IsBusy")) return Failed("Lifestream is busy.");
            plugins.GetIpcSubscriber<string, object>("Lifestream.ExecuteCommand").InvokeAction("gc");
            Begin(Stage.Travel);
            return Waiting("Lifestream · gc");
        }
        catch (Exception e)
        {
            if (_stage == Stage.Inventory && _action == DutyLoopAction.StoreToFreeSlots) Cancel();
            _stage = Stage.Idle;
            return Failed($"Duty IPC · {e.Message}");
        }
    }

    private bool UsesCrossSort => _action == DutyLoopAction.Exchange || _options.TurnInProvider == DutyTurnInProvider.CrossSort;

    private string? MissingCompanyService()
    {
        var services = AvailableServices(plugins);
        if (UsesCrossSort) return services.Company ? null : "CrossSort.Company.V1 IPC is unavailable.";
        if (_options.TurnInProvider != DutyTurnInProvider.AutoRetainer) return "Invalid delivery provider.";
        return services.AutoRetainer ? null : "AutoRetainer delivery IPC is unavailable.";
    }

    private bool Nearby()
    {
        var local = objects.LocalPlayer;
        var events = EventFramework.Instance();
        if (local == null || local.Address == 0 || events == null) return false;
        var officer = Officer(_company, _action);
        foreach (var obj in objects)
            if (obj.BaseId == officer && obj.ObjectKind == ObjectKind.EventNpc && obj.IsTargetable && obj.Address != 0 &&
                events->CheckInteractRange((NativeObject*)local.Address, (NativeObject*)obj.Address, 1, false))
                return true;
        return false;
    }

    internal static uint Officer(byte gc, DutyLoopAction action)
    {
        uint personnel = gc switch { 1 => 1002388, 2 => 1002394, 3 => 1002391, _ => 0 };
        return action == DutyLoopAction.Exchange && personnel != 0 ? personnel - 1 : personnel;
    }

    // 仅框架线程访问。按宿主缓存订阅句柄，插件热加载后重新读取注册状态。
    private static readonly ConditionalWeakTable<IDalamudPluginInterface, Dictionary<string, ICallGateSubscriber>> ServiceGates = new();

    private static bool HasGate(IDalamudPluginInterface plugins, string channel, bool action = false)
    {
        var gates = ServiceGates.GetValue(plugins, static _ => new(StringComparer.Ordinal));
        try
        {
            if (!gates.TryGetValue(channel, out var gate))
            {
                gate = channel switch
                {
                    CollectionCheck => plugins.GetIpcSubscriber<uint, bool>(channel),
                    GearsetterRecommendations => plugins.GetIpcSubscriber<byte, List<(uint, InventoryType?, byte?, GearsetItemIndex)>>(channel),
                    "AutoRetainer.PluginState.IsBusy" or "Lifestream.IsBusy" => plugins.GetIpcSubscriber<bool>(channel),
                    "Lifestream.ExecuteCommand" => plugins.GetIpcSubscriber<string, object>(channel),
                    _ when action => plugins.GetIpcSubscriber<object>(channel),
                    _ => plugins.GetIpcSubscriber<string, string>(channel)
                };
            }
            if (gate != null && (action ? gate.HasAction : gate.HasFunction))
            {
                gates[channel] = gate;
                return true;
            }
        }
        catch (Exception ex) when (ex is NotImplementedException or ObjectDisposedException)
        {
            BoundaryDiagnostics.Record(ex);
            // 离线模拟器不提供 IPC，插件卸载时旧句柄也可能失效。
        }
        gates.Remove(channel);
        return false;
    }

    private const string RestockChannel = "CrossSort.Inventory.V1.";
    private const string StorageChannel = "CrossSort.Storage.V1.";
    private const string DesynthChannel = "CrossSort.Inventory.V2.";
    private const string MateriaChannel = "CrossSort.Duty.V2.";
    internal const string GearRecommendation = "CrossSort.Gear.V1.Recommend";
    internal static bool HasGearUpgrades(IDalamudPluginInterface plugins) => HasGate(plugins, GearRecommendation);
    private const string GearsetterRecommendations = "Gearsetter.GetRecommendationsForGearset";

    internal static bool HasGearsetter(IDalamudPluginInterface plugins) => HasGate(plugins, GearsetterRecommendations);

    internal static bool HasDesynthRules(IDalamudPluginInterface plugins) =>
        HasGate(plugins, DesynthChannel + "Begin") && HasGate(plugins, DesynthChannel + "Poll") &&
        HasGate(plugins, DesynthChannel + "Cancel");

    internal static bool HasInventoryRules(IDalamudPluginInterface plugins) =>
        HasGate(plugins, RestockChannel + "Begin") && HasGate(plugins, RestockChannel + "Poll") &&
        HasGate(plugins, RestockChannel + "Cancel");

    internal static bool HasStorageService(IDalamudPluginInterface plugins) =>
        HasGate(plugins, StorageChannel + "Begin") && HasGate(plugins, StorageChannel + "Poll") &&
        HasGate(plugins, StorageChannel + "Cancel");

    internal static (bool Company, bool Inventory, bool AutoRetainer, bool Lifestream) AvailableServices(IDalamudPluginInterface plugins)
    {
        bool Has(string channel, bool action = false) => HasGate(plugins, channel, action);
        return (
            Has(CompanyChannel + "Check") && Has(CompanyChannel + "Begin") &&
            Has(CompanyChannel + "Poll") && Has(CompanyChannel + "Cancel"),
            Has(MateriaChannel + "Begin") && Has(MateriaChannel + "Poll") && Has(MateriaChannel + "Cancel"),
            Has("AutoRetainer.PluginState.IsBusy") && Has("AutoRetainer.GC.EnqueueInitiation", action: true),
            Has("Lifestream.IsBusy") && Has("Lifestream.ExecuteCommand", action: true) && Has("Lifestream.Abort", action: true));
    }

    private bool Busy(string channel) => plugins.GetIpcSubscriber<bool>(channel).InvokeFunc();

    // 提交、轮询和取消始终用同一协议。缺少分解 V2 时不降级到忽略装备保护的旧版。
    internal static string InventoryChannel(DutyLoopAction action) => action switch
    {
        DutyLoopAction.ExtractMateria => MateriaChannel,
        DutyLoopAction.Restock => RestockChannel,
        DutyLoopAction.StoreToFreeSlots => StorageChannel,
        DutyLoopAction.Desynthesize => DesynthChannel,
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    private string InventoryCall(string method, string arg) =>
        plugins.GetIpcSubscriber<string, string>(InventoryChannel(_action) + method).InvokeFunc(arg);

    // 旧版 Duty.V2 只提交动作编号，不能携带目标。分解与补货不得回退到角色的其他清单。
    internal static string InventoryRequest(string id, ulong owner, DutyLoopAction action, DutyLoopPhaseSettings? rules)
    {
        if (owner == 0 || !Guid.TryParseExact(id, "N", out var task) || task == Guid.Empty || rules == null) return "";
        if (action == DutyLoopAction.StoreToFreeSlots && rules.ValidStorageRules())
            return FormattableString.Invariant($"{id}|{owner}|{rules.StorageTargetFreeSlots}");
        if (action == DutyLoopAction.Desynthesize && rules.ValidDesynthRules())
        {
            var item = rules.DesynthByCategory ? 0u : rules.DesynthItemId;
            var categories = rules.DesynthByCategory ? rules.DesynthCategories : 0;
            // 0 仅代表显式勾选的整类处理，不修改已保存的单次上限。
            var limit = rules.DesynthByCategory && rules.DesynthAllMatches ? 0 : rules.DesynthLimit;
            return string.Create(CultureInfo.InvariantCulture,
                $"{id}|{owner}|{(int)action}|{item}|{limit}|{rules.DesynthMinLevel}|{rules.DesynthMaxLevel}|" +
                $"{(rules.DesynthCommonOnly ? 1 : 0)}|{categories}|{(rules.DesynthSkillUp ? 1 : 0)}|{rules.DesynthSkillUpLimit}|" +
                $"{(rules.DesynthGuaranteeNq ? 1 : 0)}|{(rules.DesynthProtectGearsets ? 1 : 0)}|" +
                $"{(rules.DesynthProtectGearsetter ? 1 : 0)}|{(rules.DesynthProtectRecommended ? 1 : 0)}");
        }
        if (action != DutyLoopAction.Restock || !rules.ValidRestockRules()) return "";
        var items = string.Join(',', rules.RestockItems.Select(static item =>
            FormattableString.Invariant($"{item.ItemId}:{item.Total}:{item.Nq}:{item.Hq}")));
        return FormattableString.Invariant($"{id}|{owner}|{(int)action}|{rules.RestockFreeSlots}|{items}");
    }

    private string Cross(string method, string arg) =>
        plugins.GetIpcSubscriber<string, string>(CompanyChannel + method).InvokeFunc(arg);

    private string Request() =>
        CompanyRequest(_id, _owner, _company, _action, _options, _options.ResolvedPhaseSettings());

    // 只给执行器本次所需参数。预检与实际提交使用同一份阶段快照。
    internal static string CompanyRequest(string id, ulong owner, byte company, DutyLoopAction action,
        DutyLoopOptions options, DutyLoopPhaseSettings? rules)
    {
        if (action == DutyLoopAction.Exchange && options.ExchangeItemId is > 0 and <= 999999 &&
            options.KeepSeals >= 0 && options.ExchangeAbove <= 99999 && options.ExchangeAbove > options.KeepSeals &&
            options.MaxExchangeQuantity is >= 1 and <= 99)
            return FormattableString.Invariant(
                $"{id}|{owner}|{company}|1|{options.ExchangeItemId}|{options.KeepSeals}|{options.MaxExchangeQuantity}|{options.ExchangeAbove}|0|1|1|9999|");
        if (action != DutyLoopAction.TurnIn || options.TurnInProvider != DutyTurnInProvider.CrossSort ||
            options.TurnInBelowSlots is < 1 or > 140 || rules == null || !rules.ValidTurnInRules()) return "";
        var excluded = string.Join(',', rules.TurnInBlacklist.Select(
            static itemId => itemId.ToString(CultureInfo.InvariantCulture)));
        return FormattableString.Invariant(
            $"{id}|{owner}|{company}|0|0|0|1|0|{options.TurnInBelowSlots}|{rules.TurnInLimit}|{rules.TurnInMinLevel}|{rules.TurnInMaxLevel}|{excluded}");
    }

    private void Begin(Stage stage)
    {
        _stage = stage;
        _submitted = clock.ElapsedMs;
        _busyObserved = false;
    }

    private DutyFlowPortResult Dispatch()
    {
        _stage = Stage.Idle;
        if (!TryReadInventory(0, out _initial, out _, out var company)
            || company.Id != _company || player.ContentId != _owner)
            return Failed("Character or company changed.");
        if (_action == DutyLoopAction.TurnIn ? _initial.FreeSlots >= _options.TurnInBelowSlots : _initial.Seals < _options.ExchangeAbove)
            return Failed("Inventory changed during travel.");
        if (MissingCompanyService() is { } reason) return Failed(reason);
        if (UsesCrossSort)
        {
            Begin(Stage.CrossSort);
            return CrossResult(Cross("Begin", Request()));
        }
        if (Busy("AutoRetainer.PluginState.IsBusy")) return Failed("AutoRetainer is busy.");
        plugins.GetIpcSubscriber<object>("AutoRetainer.GC.EnqueueInitiation").InvokeAction();
        Begin(Stage.AutoRetainer);
        return Waiting("AutoRetainer · GC");
    }

    private DutyFlowPortResult CrossResult(string result)
    {
        if (_stage == Stage.Inventory && _action == DutyLoopAction.StoreToFreeSlots)
        {
            var storage = StorageResult(result, _options.ResolvedPhaseSettings()?.StorageTargetFreeSlots ?? 0);
            if (storage.IsFailed) Cancel();
            else if (storage.IsSucceeded)
            {
                _stage = Stage.Idle;
                if (storage.Reason.Length != 0)
                    CoreLogger.Info($"[DutyFlow] Storage below target · {storage.Reason}");
            }
            return storage;
        }
        if (result == "running") return Waiting("CrossSort · " + _action);
        _stage = Stage.Idle;
        return result == "succeeded" ? Succeeded : Failed("CrossSort · " + result);
    }

    public DutyFlowPortResult Poll()
    {
        if (_stage == Stage.Idle || _owner == 0 || _owner != player.ContentId)
            return Failed("Company request is no longer active.");
        var now = clock.ElapsedMs;
        if (now < _nextPoll) return Waiting();
        _nextPoll = now + 150;
        try
        {
            if (_stage == Stage.DrMateria) return PollDrMateria();
            if (_stage == Stage.Inventory)
                return UnsafeState ? Failed("CrossSort interrupted.") : CrossResult(InventoryCall("Poll", _id));
            if (_stage == Stage.Travel)
            {
                if (Busy("Lifestream.IsBusy")) { _busyObserved = true; return Waiting(); }
                if (UnsafeState || !player.IsLoaded || objects.LocalPlayer == null) return Waiting();
                if (Nearby()) return Dispatch();
                if (_busyObserved || now - _submitted > 8000) return Failed("Lifestream did not reach the officer.");
                return Waiting();
            }
            if (UnsafeState || !TryReadInventory(0, out var current, out _, out var company) || company.Id != _company)
                return Failed("Company request interrupted.");
            if (_stage == Stage.CrossSort) return CrossResult(Cross("Poll", _id));
            if (Busy("AutoRetainer.PluginState.IsBusy")) { _busyObserved = true; return Waiting(); }
            if (!_busyObserved && now - _submitted < 8000) return Waiting();
            _stage = Stage.Idle;
            return _busyObserved && (current.FreeSlots > _initial.FreeSlots || current.Seals > _initial.Seals)
                ? Succeeded : Failed("AutoRetainer delivery was not confirmed.");
        }
        catch (Exception e)
        {
            if (_stage == Stage.Inventory && _action == DutyLoopAction.StoreToFreeSlots) Cancel();
            _stage = Stage.Idle;
            return Failed($"Duty IPC · {e.Message}");
        }
    }

    public void Cancel()
    {
        var previous = _stage;
        _bonded.Clear(); // 已提交的 DR 命令没有撤销接口，不重发、不切换到其他插件。
        _stage = Stage.Idle;
        try
        {
            if (previous == Stage.Inventory) InventoryCall("Cancel", _id);
            if (previous == Stage.CrossSort) Cross("Cancel", _id);
            // 发送 gc 后可能立即进入切图，取消时还没有首次 Poll。
            if (previous == Stage.Travel && Busy("Lifestream.IsBusy"))
                plugins.GetIpcSubscriber<object>("Lifestream.Abort").InvokeAction();
        }
        catch (Exception boundaryError) { BoundaryDiagnostics.Record(boundaryError); /* 插件卸载时已无可取消的 IPC，CrossSort 无轮询即停止。 */ }
    }
}
