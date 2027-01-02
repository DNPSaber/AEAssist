namespace AEAssist4.DutyFlow;

/// <summary>单次循环维护。动作提交后仅轮询，收到确认后再读快照决定下一步。</summary>
internal sealed class DutyLoopMaintenance(IDutyLoopPort? port)
{
    private enum Step : byte { Evaluate, TurnIn, Exchange, Inventory }

    private Step _step;
    private DutyLoopAction? _pending;
    private int _sealsBeforeTurnIn;
    private int _commandIndex;
    public bool DispatchingCommand { get; private set; }
    public DutyLoopPhase Phase { get; private set; }
    public DutyLoopOptions Options { get; private set; } = new();
    public string Status { get; private set; } = string.Empty;
    public bool Enabled => Options.Enabled(Phase);
    public bool CancelOnPause => _pending.HasValue && port?.CancelOnPause == true;
    public bool? ReachedGoal(DutyLoopOptions options, in DutyCycleContext ctx, uint conditionId)
        => options.ReachedGoal(in ctx, port, conditionId);

    public void Begin(DutyLoopPhase phase, DutyLoopOptions options)
    {
        Reset();
        Phase = phase;
        Options = options.Resolve(phase);
    }

    public void Reset()
    {
        if (_pending.HasValue)
            port?.Cancel();
        _pending = null;
        _commandIndex = 0;
        _sealsBeforeTurnIn = -1;
        _step = Step.Evaluate;
        Phase = DutyLoopPhase.None;
        Status = string.Empty;
    }

    /// <summary>重载时同步背包检查和超时设置，跳过已关闭的操作，避免重复提交或沿用过期的消费参数。</summary>
    public bool Restrict(DutyLoopOptions updated, DutyMaintenanceStep? step)
    {
        if (Phase == DutyLoopPhase.None)
            return true;

        var next = updated.Resolve(Phase);
        if (Enabled != next.Enabled(Phase) || !Options.Order(Phase).SequenceEqual(next.Order(Phase)))
            return false;
        Options.MateriaPhases &= next.MateriaPhases;
        if (Options.MateriaProvider != next.MateriaProvider) Options.MateriaPhases &= ~Phase;
        Options.DesynthPhases &= next.DesynthPhases;
        Options.RestockPhases &= next.RestockPhases;
        Options.StoragePhases &= next.StoragePhases;
        // 目标或限制变化后不能将新规则套到已选步骤或在途任务，等下次维护再用新快照。
        var currentRules = Options.ResolvedPhaseSettings();
        var nextRules = next.ResolvedPhaseSettings();
        if (currentRules?.StoreBelowFreeSlots != nextRules?.StoreBelowFreeSlots ||
            currentRules?.StorageTargetFreeSlots != nextRules?.StorageTargetFreeSlots)
            Options.StoragePhases &= ~Phase;
        if (!SameDesynthRules(currentRules, nextRules))
            Options.DesynthPhases &= ~Phase;
        if (currentRules == null || nextRules == null ||
            currentRules.RestockFreeSlots != nextRules.RestockFreeSlots ||
            !currentRules.RestockItems.SequenceEqual(nextRules.RestockItems))
            Options.RestockPhases &= ~Phase;
        Options.WaitPhases &= next.WaitPhases;
        Options.CommandPhases &= next.CommandPhases;
        if (!(Options.ExistingSettings(Phase)?.Commands ?? []).SequenceEqual(next.ExistingSettings(Phase)?.Commands ?? []))
            Options.CommandPhases &= ~Phase;
        if (step == DutyMaintenanceStep.Commands && (Options.CommandPhases & Phase) == 0) return false;
        Options.PotionPhases &= next.PotionPhases;
        Options.ManualPhases &= next.ManualPhases;
        if (Options.PotionItemId != next.PotionItemId) Options.PotionPhases = 0;
        Options.FoodPhases &= next.FoodPhases;
        Options.EquipPhases &= next.EquipPhases;
        // 已开始的换装由战备状态机中止。尚未开始时不沿用已撤销的背包范围。
        if ((currentRules?.EquipFromBags ?? false) != (nextRules?.EquipFromBags ?? false))
            Options.EquipPhases &= ~Phase;
        Options.RepairPhases &= next.RepairPhases;
        Options.InventoryPhases = next.InventoryPhases;
        Options.MinimumFreeSlots = next.MinimumFreeSlots;
        Options.TimeoutSec = next.TimeoutSec;
        var travelRevoked = Options.TravelToCompany && !next.TravelToCompany;
        if (travelRevoked || (next.TurnInPhases & Phase) == 0 || next.TurnInProvider != Options.TurnInProvider
            || next.TurnInBelowSlots < Options.TurnInBelowSlots
            || Options.TurnInProvider == DutyTurnInProvider.CrossSort &&
               !SameTurnInRules(currentRules, nextRules))
            Options.TurnInPhases = DutyLoopPhase.None;
        Options.SetSettings(Phase, next.ExistingSettings(Phase));
        if (travelRevoked || (next.ExchangePhases & Phase) == 0 || next.ExchangeItemId != Options.ExchangeItemId
            || next.MaxExchangeQuantity < Options.MaxExchangeQuantity || next.KeepSeals > Options.KeepSeals
            || next.ExchangeAbove > Options.ExchangeAbove)
            Options.ExchangePhases = DutyLoopPhase.None;

        return _pending switch
        {
            DutyLoopAction.TurnIn => (Options.TurnInPhases & Phase) != 0,
            DutyLoopAction.Exchange => (Options.ExchangePhases & Phase) != 0,
            DutyLoopAction.ExtractMateria => (Options.MateriaPhases & Phase) != 0,
            DutyLoopAction.Desynthesize => (Options.DesynthPhases & Phase) != 0,
            DutyLoopAction.Restock => (Options.RestockPhases & Phase) != 0,
            DutyLoopAction.StoreToFreeSlots => (Options.StoragePhases & Phase) != 0,
            _ => true
        };
    }

    private static bool SameDesynthRules(DutyLoopPhaseSettings? current, DutyLoopPhaseSettings? next) =>
        current != null && next != null &&
        current.DesynthByCategory == next.DesynthByCategory && current.DesynthCategories == next.DesynthCategories &&
        current.DesynthAllMatches == next.DesynthAllMatches && current.DesynthItemId == next.DesynthItemId &&
        current.DesynthLimit == next.DesynthLimit && current.DesynthMinLevel == next.DesynthMinLevel &&
        current.DesynthMaxLevel == next.DesynthMaxLevel && current.DesynthCommonOnly == next.DesynthCommonOnly &&
        current.DesynthSkillUp == next.DesynthSkillUp && current.DesynthSkillUpLimit == next.DesynthSkillUpLimit &&
        current.DesynthGuaranteeNq == next.DesynthGuaranteeNq && current.DesynthProtectGearsets == next.DesynthProtectGearsets &&
        current.DesynthProtectGearsetter == next.DesynthProtectGearsetter &&
        current.DesynthProtectRecommended == next.DesynthProtectRecommended;

    private static bool SameTurnInRules(DutyLoopPhaseSettings? current, DutyLoopPhaseSettings? next) =>
        current == null ? next == null :
        next != null && current.TurnInLimit == next.TurnInLimit &&
        current.TurnInMinLevel == next.TurnInMinLevel && current.TurnInMaxLevel == next.TurnInMaxLevel &&
        current.TurnInBlacklist.SequenceEqual(next.TurnInBlacklist);

    public DutyFlowPortResult Tick(float elapsedSec, DutyMaintenanceStep? step)
    {
        // 选步和首次提交分属两帧。期间可能关闭动作，不能只在排入步骤时检查。
        if (step == null && (Options.InventoryPhases & Phase) == 0)
            return DutyFlowPortResult.Succeeded;
        if (!_pending.HasValue && step is { } selected && (Options.PhasesFor(selected) & Phase) == 0)
            return DutyFlowPortResult.Succeeded;
        if (step == DutyMaintenanceStep.Wait) return TickWait(elapsedSec);
        if (step == DutyMaintenanceStep.Commands) return TickCommands();
        if (port is null)
            return DutyFlowPortResult.Failed("Duty loop maintenance port is unavailable.");
        if (elapsedSec >= Options.TimeoutSec)
            return DutyFlowPortResult.Failed($"Duty loop {Phase} timed out: {Status}");
        if (step != null && step != DutyMaintenanceStep.Company)
        {
            var action = step switch
            {
                DutyMaintenanceStep.ExtractMateria => DutyLoopAction.ExtractMateria,
                DutyMaintenanceStep.Desynthesize => DutyLoopAction.Desynthesize,
                DutyMaintenanceStep.Restock => DutyLoopAction.Restock,
                DutyMaintenanceStep.StoreToFreeSlots => DutyLoopAction.StoreToFreeSlots,
                _ => throw new InvalidOperationException("Invalid inventory step.")
            };
            var polling = _pending.HasValue;
            // 只在提交前读触发值。存入第一批后空格可能已过线，仍须轮询到任务正式结束。
            if (!polling && action == DutyLoopAction.StoreToFreeSlots)
            {
                var rules = Options.ResolvedPhaseSettings();
                if (rules?.ValidStorageRules() != true) return DutyFlowPortResult.Failed("Invalid storage rules.");
                if (!port.TryRead(out var bag) || bag.FreeSlots is < 0 or > 140)
                    return Wait("Waiting for inventory.");
                if (bag.FreeSlots >= rules.StoreBelowFreeSlots) return DutyFlowPortResult.Succeeded;
            }
            _pending = action;
            var result = polling ? port.Poll() : port.Start(action, Options.Clone());
            Status = string.IsNullOrEmpty(result.Reason) ? action.ToString() : result.Reason;
            if (result.IsSucceeded) _pending = null;
            return result;
        }
        if (_pending.HasValue)
            return HandleResult(port.Poll());

        if (!port.TryRead(out var snapshot) || snapshot.FreeSlots is < 0 or > 140)
            return Wait("Waiting for inventory.");

        if (step == null)
            return snapshot.FreeSlots < Options.MinimumFreeSlots
                ? DutyFlowPortResult.Failed($"Insufficient inventory space: {snapshot.FreeSlots}/{Options.MinimumFreeSlots} free slots.")
                : DutyFlowPortResult.Succeeded;

        var turnIn = (Options.TurnInPhases & Phase) != 0 && snapshot.FreeSlots < Options.TurnInBelowSlots;
        var exchange = (Options.ExchangePhases & Phase) != 0;
        if ((turnIn || exchange) && (snapshot.MaxSeals <= 0 || snapshot.Seals < 0 || snapshot.Seals > snapshot.MaxSeals))
            return Wait("Waiting for company seals.");

        var full = snapshot.Seals >= snapshot.MaxSeals;
        var canExchange = exchange && snapshot.Seals >= Options.ExchangeAbove && snapshot.Seals > Options.KeepSeals;
        if (_step == Step.Evaluate)
        {
            // 先兑换留出军票空间。背包已满但仍能收军票时，优先交装腾出空格。
            const uint venture = 21072; // 探险币不占主背包格，可以先为交装腾出军票容量。
            if (turnIn && canExchange && (snapshot.FreeSlots > 0 || full || Options.ExchangeItemId == venture))
                return Start(DutyLoopAction.Exchange, Step.TurnIn);
            _step = turnIn ? Step.TurnIn : Step.Exchange;
        }
        if (_step == Step.TurnIn)
        {
            if (turnIn && !full)
            {
                _sealsBeforeTurnIn = snapshot.Seals;
                return Start(DutyLoopAction.TurnIn, Step.Exchange);
            }
            // 军票仍满或已不需要交装，跳过本次交装与后置兑换，保留独立的背包复查。
            _step = Step.Inventory;
        }
        // 交装插件可能只腾出空格；没有实际增票时不得再次花费原余额。
        if (_step == Step.Exchange && canExchange && snapshot.Seals > _sealsBeforeTurnIn)
            return Start(DutyLoopAction.Exchange, Step.Inventory);

        return DutyFlowPortResult.Succeeded;
    }

    private DutyFlowPortResult TickWait(float elapsedSec)
    {
        var settings = Options.ExistingSettings(Phase);
        var delay = (settings?.WaitMs ?? 1000) / 1000f;
        if (elapsedSec < delay) return Wait("Waiting for configured delay.");
        var travel = false;
        var macro = false;
        if (settings?.WaitForLifestream == true && (port == null || !port.TryLifestreamBusy(out travel)))
            return DutyFlowPortResult.Failed("Lifestream status IPC is unavailable.");
        if (settings?.WaitForSnd == true && (port == null || !port.TrySndBusy(out macro)))
            return DutyFlowPortResult.Failed("SND status IPC is unavailable.");
        if (!travel && !macro) return DutyFlowPortResult.Succeeded;
        var plugin = travel ? "Lifestream" : "SND";
        return elapsedSec - delay >= Options.TimeoutSec
            ? DutyFlowPortResult.Failed($"Waiting for {plugin} timed out.")
            : Wait(travel ? "Waiting for Lifestream." : "Waiting for SND.");
    }

    private DutyFlowPortResult TickCommands()
    {
        var settings = Options.ExistingSettings(Phase);
        if (port == null || settings == null || !settings.ValidCommands())
            return DutyFlowPortResult.Failed("Invalid plugin command list.");
        if (_commandIndex >= settings.Commands.Length) return DutyFlowPortResult.Succeeded;
        // 命令可能同步触发停止、重载或再次推进。调用前记下进度，每帧最多提交一条。
        var owner = Options;
        DispatchingCommand = true;
        bool accepted;
        try { accepted = port.TryRunCommand(settings.Commands[_commandIndex++]); }
        finally { DispatchingCommand = false; }
        if (Phase == DutyLoopPhase.None || !ReferenceEquals(owner, Options)) return DutyFlowPortResult.Waiting();
        return accepted ? Wait("Running plugin commands.")
            : DutyFlowPortResult.Failed($"Plugin command {_commandIndex} was not accepted.");
    }

    private DutyFlowPortResult Start(DutyLoopAction action, Step next)
    {
        if (action == DutyLoopAction.Exchange && Options.ExchangeItemId == 0)
            return DutyFlowPortResult.Failed("No company seal exchange item selected.");

        _step = next;
        _pending = action;
        Status = action == DutyLoopAction.Exchange ? "Exchanging company seals." : "Turning in equipment.";
        return HandleResult(port!.Start(action, Options.Clone()));
    }

    private DutyFlowPortResult HandleResult(DutyFlowPortResult result)
    {
        if (result.IsFailed)
            return result;
        if (result.IsSucceeded)
            _pending = null;
        else if (!string.IsNullOrEmpty(result.Reason))
            Status = result.Reason;
        return DutyFlowPortResult.Waiting(Status);
    }

    private DutyFlowPortResult Wait(string reason)
    {
        Status = reason;
        return DutyFlowPortResult.Waiting(reason);
    }
}
