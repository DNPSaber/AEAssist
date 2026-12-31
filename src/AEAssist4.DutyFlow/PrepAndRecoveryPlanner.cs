using System.Numerics;

namespace AEAssist4.DutyFlow;

/// <summary>进本前装备修理策略。</summary>
public enum DutyRepairMode : byte
{
    /// <summary>关闭自动修理。</summary>
    Disabled = 0,

    /// <summary>仅使用暗物质自修。</summary>
    SelfDarkMatter = 1,

    /// <summary>仅找附近修理 NPC 修理。</summary>
    NpcRepair = 2,

    /// <summary>优先暗物质自修，不可用时回退修理 NPC。</summary>
    SelfThenNpc = 3
}

/// <summary>装备耐久状态快照。</summary>
public readonly record struct DutyDurabilitySnapshot(
    int EquippedItemCount,
    int LowestConditionPercent,
    int ItemsBelowThresholdCount,
    bool HasBrokenItem);

/// <summary>消耗品增益状态快照。</summary>
public readonly record struct DutyConsumableSnapshot(
    bool HasFoodBuff,
    float FoodRemainingSec,
    bool HasSpiritbondBuff,
    bool HasCompanyExpBuff);

/// <summary>战备与恢复规划状态机状态。</summary>
public enum DutyPrepState : byte
{
    /// <summary>未启动或已重置。</summary>
    Idle = 0,

    /// <summary>正在执行推荐装备切换。</summary>
    EquippingRecommended = 1,

    /// <summary>正在读取装备耐久并决定是否修理。</summary>
    CheckingDurability = 2,

    /// <summary>正在提交暗物质自修请求。</summary>
    SelfRepairing = 3,

    /// <summary>正在靠近附近修理 NPC。</summary>
    ApproachingRepairNpc = 4,

    /// <summary>已提交自修或 NPC 修理，等待耐久真正恢复确认。</summary>
    WaitingRepairConfirmation = 5,

    /// <summary>正在检查并提交魔晶石精炼请求。</summary>
    ExtractingMateria = 6,

    /// <summary>已提交精炼请求，等待宿主明确确认精炼完成。</summary>
    WaitingMateriaConfirmation = 7,

    /// <summary>正在维护消耗品（食物/精炼药/军票经验卷轴）。</summary>
    MaintainingConsumables = 8,

    /// <summary>全部战备步骤已真实确认完成。</summary>
    Completed = 9,

    /// <summary>战备流程因未确认或超时而失败。</summary>
    Failed = 10,

    /// <summary>正在修理 NPC 的窗口中依次选择修理并确认费用。</summary>
    RepairingAtNpc = 11,

    /// <summary>NPC 修理已结束（成功或失败），正在关闭窗口；窗口不关闭会占用角色，无法排本。</summary>
    ClosingNpcRepair = 12
}

/// <summary>战备失败原因。</summary>
public enum DutyPrepFailureReason : byte
{
    /// <summary>无失败。</summary>
    None = 0,

    /// <summary>暗物质自修失败。</summary>
    SelfRepairFailed = 1,

    /// <summary>未找到可用的修理 NPC。</summary>
    RepairNpcNotFound = 2,

    /// <summary>交互或自修后未观测到耐久实际恢复确认。</summary>
    RepairNotConfirmed = 3,

    /// <summary>精炼魔晶石请求失败。</summary>
    MateriaExtractFailed = 4,

    /// <summary>精炼魔晶石未获得真实完成确认。</summary>
    MateriaNotConfirmed = 5,

    /// <summary>修理完成后未能关闭 NPC 窗口。</summary>
    NpcRepairNotClosed = 6,

    /// <summary>换装已经提交，无法确认装备栏结果。</summary>
    GearNotConfirmed = 7,

    /// <summary>已指定背包装备来源，但无法完成推荐检查。</summary>
    GearCheckFailed = 8
}

/// <summary>没有吃上食物的原因；不影响继续排本。</summary>
public enum DutyFoodIssue : byte
{
    /// <summary>不需要进食或已吃上。</summary>
    None = 0,

    /// <summary>背包里没有所选食物。</summary>
    NotOwned = 1,

    /// <summary>限时内没有出现进食增益。</summary>
    NotConfirmed = 2
}

/// <summary>战备维护配置选项。</summary>
public sealed class DutyPrepOptions
{
    /// <summary>从原始战备生成独立的阶段选项，不在通关后再消耗进本补给。</summary>
    internal DutyPrepOptions ForPhase(DutyLoopPhase phase, DutyLoopOptions loop, bool supplies = false)
    {
        var copy = (DutyPrepOptions)MemberwiseClone();
        if (!loop.Enabled(phase)) phase = DutyLoopPhase.None;
        if (loop.ExistingSettings(phase) is { } settings)
        {
            copy.RepairMode = settings.RepairMode;
            copy.RepairThresholdPercent = settings.RepairThresholdPercent;
            copy.RepairNpcSearchRangeYalms = settings.RepairNpcSearchRangeYalms;
            copy.FoodItemId = settings.FoodItemId;
            copy.FoodRefreshRemainingSec = settings.FoodRefreshRemainingSec;
        }
        copy.AutoExtractMateria = false; // 精炼由独立、可排序的维护步骤负责。
        if (supplies)
        {
            copy.AutoEquipRecommendedGear = false;
            copy.RepairMode = DutyRepairMode.Disabled;
        }
        else copy.FoodItemId = 0;
        copy.SpiritbondPotionItemId = supplies && (loop.PotionPhases & phase) != 0 ? loop.PotionItemId : 0;
        copy.CompanyExpScrollItemId = supplies && (loop.ManualPhases & phase) != 0 ? DutyLoopOptions.BattleManual : 0;
        copy.AutoEquipRecommendedGear &= (loop.EquipPhases & phase & (DutyLoopPhase.Before | DutyLoopPhase.Between)) != 0;
        copy.EquipFromBags = copy.AutoEquipRecommendedGear && loop.ExistingSettings(phase)?.EquipFromBags == true;
        copy.BagEquipTimeoutSec = loop.TimeoutSec;
        if ((loop.FoodPhases & phase) == 0)
            copy.FoodItemId = 0;
        if ((loop.RepairPhases & phase) == 0)
            copy.RepairMode = DutyRepairMode.Disabled;
        if (phase == DutyLoopPhase.After)
        {
            copy.AutoExtractMateria = false;
            copy.FoodItemId = copy.SpiritbondPotionItemId = copy.CompanyExpScrollItemId = 0;
        }
        return copy;
    }

    /// <summary>是否自动穿戴最强推荐装备。</summary>
    public bool AutoEquipRecommendedGear { get; set; }

    /// <summary>背包和兵装库一起检查，仅在对应阶段启用推荐换装时生效。</summary>
    public bool EquipFromBags { get; set; }

    /// <summary>逐件换装共用本阶段的步骤超时。原生一键换装保留短超时。</summary>
    public int BagEquipTimeoutSec { get; set; } = 180;

    /// <summary>装备修理策略。</summary>
    public DutyRepairMode RepairMode { get; set; } = DutyRepairMode.SelfThenNpc;

    /// <summary>触发修理的最低耐久百分比阈值（0..99）。</summary>
    public int RepairThresholdPercent { get; set; } = 30;

    /// <summary>搜索附近修理 NPC 的最大半径（yalms）。</summary>
    public float RepairNpcSearchRangeYalms { get; set; } = 25f;

    /// <summary>接近修理 NPC 的最大交互距离（yalms）。</summary>
    public float RepairNpcInteractDistanceYalms { get; set; } = 3.5f;

    /// <summary>走向修理 NPC 的超时秒数。</summary>
    public float RepairNpcApproachTimeoutSec { get; set; } = 60f;

    /// <summary>等待修理结果真实确认的超时秒数。</summary>
    public float RepairConfirmTimeoutSec { get; set; } = 15f;

    /// <summary>是否自动精炼魔晶石。</summary>
    public bool AutoExtractMateria { get; set; }

    /// <summary>等待魔晶石精炼真实确认的超时秒数。</summary>
    public float MateriaConfirmTimeoutSec { get; set; } = 15f;

    /// <summary>食物基础物品 ID（0 表示关闭）。</summary>
    public uint FoodItemId { get; set; }

    /// <summary>食物剩余时间低于该秒数时补吃。</summary>
    public float FoodRefreshRemainingSec { get; set; } = 180f;

    /// <summary>精炼药物品 ID（0 表示关闭）。</summary>
    public uint SpiritbondPotionItemId { get; set; }

    /// <summary>军票经验卷轴物品 ID（0 表示关闭）。</summary>
    public uint CompanyExpScrollItemId { get; set; }

    /// <summary>同类消耗品重试冷却秒数。</summary>
    public float ConsumableRetryCooldownSec { get; set; } = 10f;

    /// <summary>拟人操作节流最小秒数。</summary>
    public float MinJitterSec { get; set; } = 0.15f;

    /// <summary>拟人操作节流最大秒数。</summary>
    public float MaxJitterSec { get; set; } = 0.35f;
}

/// <summary>战备规划单帧状态输出。</summary>
public readonly record struct DutyPrepStatus(
    DutyPrepState State,
    DutyPrepFailureReason FailureReason,
    string FailureDetail,
    bool EquippedRecommendedGear,
    bool RepairConfirmed,
    bool UsedNpcRepair,
    bool MateriaExtractionConfirmed,
    int LowestDurabilityPercent,
    uint UsedConsumableItemId,
    ulong TargetRepairNpcGameObjectId,
    DutyFlowMoveRequest MoveRequest);

/// <summary>战备与恢复宿主端口接口（要求显式确认结果，杜绝“点任意 NPC 就报已修理”）。</summary>
public interface IDutyPrepPort
{
    /// <summary>读取当前装备耐久快照。</summary>
    DutyDurabilitySnapshot ReadDurability(int thresholdPercent);

    /// <summary>执行穿戴最强推荐装备。</summary>
    DutyFlowPortResult EquipRecommendedGear();

    /// <summary>无升级时也可正常结束，但不记为实际换装。旧端口不支持背包来源时明确失败。</summary>
    DutyFlowPortResult EquipRecommendedGear(bool fromBags, out bool equipped)
    {
        var result = fromBags
            ? DutyFlowPortResult.Failed("Backpack gear checks are unavailable.")
            : EquipRecommendedGear();
        equipped = result.IsSucceeded;
        return result;
    }

    /// <summary>换装已提交但无法确认时必须停止，避免按过期装备继续修理或排队。</summary>
    bool HasUnconfirmedGearChange => false;

    /// <summary>发起暗物质自修。</summary>
    DutyFlowPortResult RequestSelfRepair();

    /// <summary>
    /// 推进一步 NPC 修理（交互、选择修理、确认费用）；未提交费用确认前返回 <see cref="DutyFlowPortStatus.Waiting"/>。
    /// </summary>
    DutyFlowPortResult AdvanceNpcRepair(ulong npcGameObjectId);

    /// <summary>关闭 NPC 修理窗口；窗口已关闭且角色空闲时返回 <see cref="DutyFlowPortStatus.Succeeded"/>。</summary>
    DutyFlowPortResult CloseNpcRepair();

    /// <summary>根据前后耐久快照判断修理是否已真实完成。</summary>
    bool IsRepairConfirmed(in DutyDurabilitySnapshot before, in DutyDurabilitySnapshot after);

    /// <summary>查询当前是否存在可精炼的魔晶石装备。</summary>
    bool HasExtractableMateria();

    /// <summary>发起魔晶石精炼。</summary>
    DutyFlowPortResult RequestExtractMateria();

    /// <summary>查询最近一次魔晶石精炼是否已获得真实完成确认。</summary>
    bool IsMateriaExtractionConfirmed();

    /// <summary>
    /// 对自己使用指定消耗品（同时持有时优先 HQ）。背包没有时返回 <see cref="DutyFlowPortStatus.Failed"/>；
    /// 成功只代表已提交，是否生效以增益状态为准。
    /// </summary>
    DutyFlowPortResult TryUseConsumable(uint itemId, ulong playerGameObjectId);
}

/// <summary>
/// 进本前战备（推荐装备 / 修理 / 魔晶石精炼 / 消耗品）抽象状态机。
/// 仅在端口明确确认耐久已恢复或精炼真正完成后才置完成，绝不假设“提交交互=完成”。
/// </summary>
public sealed class PrepAndRecoveryPlanner
{
    // 每步都要等原生窗口出现或消失，逐帧重复点击没有意义。
    private const float NpcWindowStepIntervalSec = 0.5f;
    private const float FoodTimeoutSec = 30f;
    private const float MaxRepairNpcHeightDeltaYalms = 3.0f;
    private const float RepairNpcSpawnGraceSec = 3.5f;
    private const float RepairNpcLostGraceSec = 2.0f;
    private const float EquipRecommendedTimeoutSec = 10f;
    private const float DurabilityLoadTimeoutSec = 10f;
    private const float SelfRepairSubmitTimeoutSec = 10f;
    private const float MateriaSubmitTimeoutSec = 10f;

    private readonly IDutyPrepPort _port;

    private DutyPrepState _state = DutyPrepState.Idle;
    private DutyPrepFailureReason _failureReason;
    private string _failureDetail = string.Empty;
    // NPC 修理失败后先关窗口再报告，期间暂存失败原因。
    private DutyPrepFailureReason _pendingFailureReason;
    private string _pendingFailureDetail = string.Empty;

    private DutyDurabilitySnapshot _durabilityBeforeRepair;
    private DutyDurabilitySnapshot _latestDurability;
    private bool _equippedGear;
    private bool _repairConfirmed;
    private bool _usedNpcRepair;
    private bool _materiaConfirmed;
    private float _nextNpcWindowStepSec;
    private ulong _targetRepairNpcId;
    private float _waitStartSec = float.NegativeInfinity;
    private float _targetRepairNpcMissingSinceSec = float.NegativeInfinity;
    private bool _isPaused;
    private double _pausedAtSec = double.NegativeInfinity;

    private float _nextActionAllowedSec;
    private float _lastFoodAttemptSec = float.NegativeInfinity;
    private float _foodStartSec = float.NegativeInfinity;
    private bool _foodSubmitted;
    private bool _foodHandled;
    private DutyConsumableSnapshot _buffsBeforeFood;
    private float _optionalStartSec = float.NegativeInfinity;
    private float _lastSpiritbondAttemptSec = float.NegativeInfinity;
    private float _lastExpScrollAttemptSec = float.NegativeInfinity;
    private bool _spiritbondHandled;
    private bool _expScrollHandled;
    private uint _jitterSeed = 0x9E37_79B9u;

    /// <summary>构造战备规划器。</summary>
    public PrepAndRecoveryPlanner(IDutyPrepPort port)
    {
        _port = port ?? throw new ArgumentNullException(nameof(port));
    }

    /// <summary>当前战备状态。</summary>
    public DutyPrepState State => _state;

    /// <summary>NPC 修理窗口是否可能仍打开；此时停止须由宿主负责关闭窗口。</summary>
    public bool IsNpcRepairWindowInUse =>
        _state is DutyPrepState.RepairingAtNpc or DutyPrepState.ClosingNpcRepair
        || (_state == DutyPrepState.WaitingRepairConfirmation && _usedNpcRepair);

    /// <summary>本轮战备没有吃上食物的原因。</summary>
    public DutyFoodIssue FoodIssue { get; private set; }

    /// <summary>是否已真实确认装备修理完成。</summary>
    public bool RepairConfirmed => _repairConfirmed;

    /// <summary>是否已真实确认魔晶石精炼完成。</summary>
    public bool MateriaExtractionConfirmed => _materiaConfirmed;

    /// <summary>当前是否处于原地暂停状态。</summary>
    public bool IsPaused => _isPaused;

    /// <summary>启动新一轮进本前战备流程。</summary>
    public void BeginPrep(DutyPrepOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Reset();
        _state = options.AutoEquipRecommendedGear
            ? DutyPrepState.EquippingRecommended
            : DutyPrepState.CheckingDurability;
    }

    /// <summary>原地暂停战备状态机并冻结超时计时，保留耐久快照与目标修理 NPC。</summary>
    public void Pause(double nowSec)
    {
        if (_isPaused || _state is DutyPrepState.Idle or DutyPrepState.Completed or DutyPrepState.Failed)
            return;

        _isPaused = true;
        _pausedAtSec = double.IsFinite(nowSec) ? nowSec : 0d;
    }

    /// <summary>从原地暂停恢复战备状态机，并将全部相对超时与节流时间戳平移暂停时长。</summary>
    public void Resume(double nowSec)
    {
        if (!_isPaused)
            return;

        var safeNow = double.IsFinite(nowSec) ? nowSec : 0d;
        var delta = double.IsFinite(_pausedAtSec) ? (float)Math.Max(0d, safeNow - _pausedAtSec) : 0f;
        if (delta > 0f && float.IsFinite(delta))
        {
            ShiftTimer(ref _waitStartSec, delta);
            ShiftTimer(ref _targetRepairNpcMissingSinceSec, delta);
            ShiftPositiveTimer(ref _nextNpcWindowStepSec, delta);
            ShiftPositiveTimer(ref _nextActionAllowedSec, delta);
            ShiftTimer(ref _lastFoodAttemptSec, delta);
            ShiftTimer(ref _foodStartSec, delta);
            ShiftTimer(ref _optionalStartSec, delta);
            ShiftTimer(ref _lastSpiritbondAttemptSec, delta);
            ShiftTimer(ref _lastExpScrollAttemptSec, delta);
        }

        _isPaused = false;
        _pausedAtSec = double.NegativeInfinity;
    }

    /// <summary>彻底清空战备状态与临时目标引用。</summary>
    public void Reset()
    {
        _state = DutyPrepState.Idle;
        _failureReason = DutyPrepFailureReason.None;
        _failureDetail = string.Empty;
        _pendingFailureReason = DutyPrepFailureReason.None;
        _pendingFailureDetail = string.Empty;
        _durabilityBeforeRepair = default;
        _latestDurability = default;
        _equippedGear = false;
        _repairConfirmed = false;
        _usedNpcRepair = false;
        _materiaConfirmed = false;
        _nextNpcWindowStepSec = 0f;
        _targetRepairNpcId = 0UL;
        _waitStartSec = float.NegativeInfinity;
        _targetRepairNpcMissingSinceSec = float.NegativeInfinity;
        _isPaused = false;
        _pausedAtSec = double.NegativeInfinity;
        _nextActionAllowedSec = 0f;
        _lastFoodAttemptSec = float.NegativeInfinity;
        _foodStartSec = float.NegativeInfinity;
        _foodSubmitted = false;
        _foodHandled = false;
        _buffsBeforeFood = default;
        FoodIssue = DutyFoodIssue.None;
        _optionalStartSec = float.NegativeInfinity;
        _lastSpiritbondAttemptSec = float.NegativeInfinity;
        _lastExpScrollAttemptSec = float.NegativeInfinity;
        _spiritbondHandled = false;
        _expScrollHandled = false;
    }

    /// <summary>按帧被动推进进本前战备状态机。</summary>
    public DutyPrepStatus Tick(
        in DutyFlowContext ctx,
        DutyPrepOptions options,
        in DutyConsumableSnapshot consumables)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (_isPaused || !float.IsFinite(ctx.NowSec))
            return BuildStatus(0u, DutyFlowMoveRequest.None);

        var threshold = Math.Clamp(options.RepairThresholdPercent, 0, 99);

        switch (_state)
        {
            case DutyPrepState.Idle:
            case DutyPrepState.Completed:
            case DutyPrepState.Failed:
                return BuildStatus(0u, DutyFlowMoveRequest.None);

            case DutyPrepState.EquippingRecommended:
            {
                if (float.IsNegativeInfinity(_waitStartSec))
                    _waitStartSec = ctx.NowSec;

                // 已达超时边界时不再推进下一件，以免在失败帧提交新操作。
                if (options.EquipFromBags && ctx.NowSec - _waitStartSec >= Math.Clamp(options.BagEquipTimeoutSec, 1, 1800))
                    return _port.HasUnconfirmedGearChange
                        ? Fail(DutyPrepFailureReason.GearNotConfirmed, "Gear update not confirmed. Check equipped items before restarting.")
                        : Fail(DutyPrepFailureReason.GearCheckFailed, "Backpack gear check timed out.");

                var res = _port.EquipRecommendedGear(options.EquipFromBags, out var equipped);
                if (res.IsWaiting && (options.EquipFromBags || ctx.NowSec - _waitStartSec < EquipRecommendedTimeoutSec))
                    return BuildStatus(0u, DutyFlowMoveRequest.None);

                if (_port.HasUnconfirmedGearChange)
                    return Fail(DutyPrepFailureReason.GearNotConfirmed, "Gear update not confirmed. Check equipped items before restarting.");
                if (options.EquipFromBags && res.IsFailed)
                    return Fail(DutyPrepFailureReason.GearCheckFailed, res.Reason);
                _equippedGear = res.IsSucceeded && equipped;
                _waitStartSec = float.NegativeInfinity;
                _state = DutyPrepState.CheckingDurability;
                return BuildStatus(0u, DutyFlowMoveRequest.None);
            }

            case DutyPrepState.CheckingDurability:
            {
                _latestDurability = _port.ReadDurability(threshold);
                _durabilityBeforeRepair = _latestDurability;

                // 切图落地初期背包容器可能尚未加载完成：等待短暂时间，避免装备数为 0 时跳过修理直接排本。
                if (options.RepairMode != DutyRepairMode.Disabled && _latestDurability.EquippedItemCount == 0)
                {
                    if (float.IsNegativeInfinity(_waitStartSec))
                        _waitStartSec = ctx.NowSec;
                    if ((ctx.NowSec - _waitStartSec) < DurabilityLoadTimeoutSec)
                        return BuildStatus(0u, DutyFlowMoveRequest.None);
                }

                _waitStartSec = float.NegativeInfinity;
                var needsRepair = options.RepairMode != DutyRepairMode.Disabled
                    && _latestDurability.EquippedItemCount > 0
                    && (_latestDurability.HasBrokenItem
                        || _latestDurability.ItemsBelowThresholdCount > 0
                        || _latestDurability.LowestConditionPercent <= threshold);

                if (!needsRepair)
                {
                    _repairConfirmed = true;
                    _state = options.AutoExtractMateria
                        ? DutyPrepState.ExtractingMateria
                        : DutyPrepState.MaintainingConsumables;
                    return BuildStatus(0u, DutyFlowMoveRequest.None);
                }

                _state = options.RepairMode is DutyRepairMode.SelfDarkMatter or DutyRepairMode.SelfThenNpc
                    ? DutyPrepState.SelfRepairing
                    : DutyPrepState.ApproachingRepairNpc;
                return BuildStatus(0u, DutyFlowMoveRequest.None);
            }

            case DutyPrepState.SelfRepairing:
            {
                if (float.IsNegativeInfinity(_waitStartSec))
                    _waitStartSec = ctx.NowSec;

                var res = _port.RequestSelfRepair();
                if (res.IsWaiting)
                {
                    if ((ctx.NowSec - _waitStartSec) < SelfRepairSubmitTimeoutSec)
                        return BuildStatus(0u, DutyFlowMoveRequest.None);

                    if (options.RepairMode == DutyRepairMode.SelfThenNpc)
                        return FallBackToNpc();

                    return Fail(DutyPrepFailureReason.SelfRepairFailed, "Timed out waiting for self repair.");
                }

                _waitStartSec = float.NegativeInfinity;
                if (res.IsSucceeded)
                {
                    _usedNpcRepair = false;
                    var after = _port.ReadDurability(threshold);
                    _latestDurability = after;
                    if (_port.IsRepairConfirmed(in _durabilityBeforeRepair, in after))
                    {
                        _repairConfirmed = true;
                        _state = options.AutoExtractMateria
                            ? DutyPrepState.ExtractingMateria
                            : DutyPrepState.MaintainingConsumables;
                    }
                    else
                    {
                        _waitStartSec = ctx.NowSec;
                        _state = DutyPrepState.WaitingRepairConfirmation;
                    }

                    return BuildStatus(0u, DutyFlowMoveRequest.None);
                }

                if (options.RepairMode == DutyRepairMode.SelfThenNpc)
                    return FallBackToNpc();

                return Fail(DutyPrepFailureReason.SelfRepairFailed, res.Reason);
            }

            case DutyPrepState.ApproachingRepairNpc:
            {
                if (float.IsNegativeInfinity(_waitStartSec))
                    _waitStartSec = ctx.NowSec;

                var approachTimeout = NormalizePositiveOption(options.RepairNpcApproachTimeoutSec, 30f);
                var searchRange = NormalizePositiveOption(options.RepairNpcSearchRangeYalms, 30f);
                if (!TryFindRepairNpc(in ctx, searchRange, out var npc))
                {
                    if (_targetRepairNpcId != 0UL)
                    {
                        // 已锁定修理 NPC 但主城拥挤对象表偶尔单帧漏扫：给予短暂丢失宽限避免误中断。
                        if (float.IsNegativeInfinity(_targetRepairNpcMissingSinceSec))
                            _targetRepairNpcMissingSinceSec = ctx.NowSec;

                        if ((ctx.NowSec - _targetRepairNpcMissingSinceSec) < RepairNpcLostGraceSec
                            && (ctx.NowSec - _waitStartSec) < approachTimeout)
                        {
                            return BuildStatus(0u, DutyFlowMoveRequest.None);
                        }
                    }
                    else if ((ctx.NowSec - _waitStartSec) < RepairNpcSpawnGraceSec)
                    {
                        // 刚退出副本回到主城时，周边 NPC 可能晚数秒才加载进对象表，给予短宽限后再报错。
                        return BuildStatus(0u, DutyFlowMoveRequest.None);
                    }

                    return Fail(DutyPrepFailureReason.RepairNpcNotFound, $"No repair NPC within {searchRange:0} yalms; move near one or repair manually.");
                }

                _targetRepairNpcMissingSinceSec = float.NegativeInfinity;
                _targetRepairNpcId = npc.GameObjectId;

                // 与 MacroNavexController 保持一致的 2D 水平距离 + 合理高度窗口，消除高台/柜台修理 NPC 3D/2D 死锁。
                var horizDistSq = DutyFlowGeometry.HorizontalDistanceSquared(ctx.PlayerPosition, npc.Position);
                var heightDelta = MathF.Abs(ctx.PlayerPosition.Y - npc.Position.Y);
                var interactDist = MathF.Max(1.0f, NormalizePositiveOption(options.RepairNpcInteractDistanceYalms, 4.0f));
                if (horizDistSq > interactDist * interactDist || heightDelta > MaxRepairNpcHeightDeltaYalms)
                {
                    if ((ctx.NowSec - _waitStartSec) >= approachTimeout)
                        return Fail(DutyPrepFailureReason.RepairNpcNotFound, "Timed out walking to the repair NPC.");

                    var move = new DutyFlowMoveRequest(
                        IsActive: true,
                        TargetPosition: npc.Position,
                        StopDistanceYalms: Math.Clamp(interactDist * 0.8f, 0.45f, 3.8f),
                        RequestSprint: false,
                        ShouldJump: false,
                        DeflectDirectionXZ: Vector2.Zero,
                        ShouldReplan: false);
                    return BuildStatus(0u, move);
                }

                _waitStartSec = ctx.NowSec;
                _state = DutyPrepState.RepairingAtNpc;
                return BuildStatus(0u, DutyFlowMoveRequest.None);
            }

            case DutyPrepState.RepairingAtNpc:
            {
                if (ctx.NowSec >= _nextNpcWindowStepSec)
                {
                    _nextNpcWindowStepSec = ctx.NowSec + NpcWindowStepIntervalSec;
                    var res = _port.AdvanceNpcRepair(_targetRepairNpcId);
                    if (res.IsFailed)
                        return FailAtNpc(ctx.NowSec, DutyPrepFailureReason.RepairNotConfirmed, res.Reason);

                    if (res.IsSucceeded)
                    {
                        // 费用确认已提交也不算修好，必须等待耐久恢复确认。
                        _usedNpcRepair = true;
                        _waitStartSec = ctx.NowSec;
                        _state = DutyPrepState.WaitingRepairConfirmation;
                        return BuildStatus(0u, DutyFlowMoveRequest.None);
                    }
                }

                if ((ctx.NowSec - _waitStartSec) >= RepairTimeoutSec(options))
                    return FailAtNpc(ctx.NowSec, DutyPrepFailureReason.RepairNotConfirmed, "Timed out using the repair NPC window.");

                return BuildStatus(0u, DutyFlowMoveRequest.None);
            }

            case DutyPrepState.WaitingRepairConfirmation:
            {
                var after = _port.ReadDurability(threshold);
                _latestDurability = after;

                if (_port.IsRepairConfirmed(in _durabilityBeforeRepair, in after))
                {
                    _repairConfirmed = true;
                    if (_usedNpcRepair)
                    {
                        _waitStartSec = ctx.NowSec;
                        _state = DutyPrepState.ClosingNpcRepair;
                    }
                    else
                    {
                        _state = StateAfterRepair(options);
                    }

                    return BuildStatus(0u, DutyFlowMoveRequest.None);
                }

                if ((ctx.NowSec - _waitStartSec) >= RepairTimeoutSec(options))
                {
                    if (_usedNpcRepair)
                        return FailAtNpc(ctx.NowSec, DutyPrepFailureReason.RepairNotConfirmed, "Paid the repair NPC but durability did not recover; check your gil.");
                    if (options.RepairMode == DutyRepairMode.SelfThenNpc)
                        return FallBackToNpc();
                    return Fail(DutyPrepFailureReason.RepairNotConfirmed, "Self repair request completed without confirmed durability recovery.");
                }

                return BuildStatus(0u, DutyFlowMoveRequest.None);
            }

            case DutyPrepState.ClosingNpcRepair:
            {
                if (ctx.NowSec >= _nextNpcWindowStepSec)
                {
                    _nextNpcWindowStepSec = ctx.NowSec + NpcWindowStepIntervalSec;
                    if (_port.CloseNpcRepair().IsSucceeded)
                    {
                        _targetRepairNpcId = 0UL;
                        if (_pendingFailureReason != DutyPrepFailureReason.None)
                            return Fail(_pendingFailureReason, _pendingFailureDetail);
                        _state = StateAfterRepair(options);
                        return BuildStatus(0u, DutyFlowMoveRequest.None);
                    }
                }

                if ((ctx.NowSec - _waitStartSec) >= RepairTimeoutSec(options))
                    return _pendingFailureReason != DutyPrepFailureReason.None
                        ? Fail(_pendingFailureReason, _pendingFailureDetail)
                        : Fail(DutyPrepFailureReason.NpcRepairNotClosed, "Gear was repaired but the repair NPC window did not close.");

                return BuildStatus(0u, DutyFlowMoveRequest.None);
            }

            case DutyPrepState.ExtractingMateria:
            {
                if (!_port.HasExtractableMateria())
                {
                    _waitStartSec = float.NegativeInfinity;
                    _materiaConfirmed = true;
                    _state = DutyPrepState.MaintainingConsumables;
                    return BuildStatus(0u, DutyFlowMoveRequest.None);
                }

                if (float.IsNegativeInfinity(_waitStartSec))
                    _waitStartSec = ctx.NowSec;

                var res = _port.RequestExtractMateria();
                if (res.IsWaiting)
                {
                    var submitTimeout = float.IsFinite(options.MateriaConfirmTimeoutSec) && options.MateriaConfirmTimeoutSec > 0f
                        ? options.MateriaConfirmTimeoutSec
                        : MateriaSubmitTimeoutSec;
                    if ((ctx.NowSec - _waitStartSec) < submitTimeout)
                        return BuildStatus(0u, DutyFlowMoveRequest.None);

                    return Fail(DutyPrepFailureReason.MateriaExtractFailed, "Timed out waiting to start materia extraction.");
                }

                _waitStartSec = float.NegativeInfinity;
                if (res.IsFailed)
                    return Fail(DutyPrepFailureReason.MateriaExtractFailed, res.Reason);

                if (_port.IsMateriaExtractionConfirmed())
                {
                    _materiaConfirmed = true;
                    _state = DutyPrepState.MaintainingConsumables;
                }
                else
                {
                    _waitStartSec = ctx.NowSec;
                    _state = DutyPrepState.WaitingMateriaConfirmation;
                }

                return BuildStatus(0u, DutyFlowMoveRequest.None);
            }

            case DutyPrepState.WaitingMateriaConfirmation:
            {
                if (_port.IsMateriaExtractionConfirmed())
                {
                    _materiaConfirmed = true;
                    _state = DutyPrepState.MaintainingConsumables;
                    return BuildStatus(0u, DutyFlowMoveRequest.None);
                }

                var timeout = float.IsFinite(options.MateriaConfirmTimeoutSec) && options.MateriaConfirmTimeoutSec > 0f
                    ? options.MateriaConfirmTimeoutSec
                    : 15f;
                if ((ctx.NowSec - _waitStartSec) >= timeout)
                    return Fail(DutyPrepFailureReason.MateriaNotConfirmed, "Materia extraction was not confirmed before timeout.");

                return BuildStatus(0u, DutyFlowMoveRequest.None);
            }

            case DutyPrepState.MaintainingConsumables:
            {
                if (!TryFinishFood(in ctx, options, in consumables, out var food))
                    return BuildStatus(food, DutyFlowMoveRequest.None);

                var used = TryMaintainConsumables(options, in consumables, in ctx, out var allConsumablesHandled);
                if (allConsumablesHandled)
                    _state = DutyPrepState.Completed;
                return BuildStatus(used, DutyFlowMoveRequest.None);
            }

            default:
                return BuildStatus(0u, DutyFlowMoveRequest.None);
        }
    }

    /// <summary>
    /// 需要时进食并等增益真正出现，返回 true 表示这一步已结束。食物只是增益，
    /// 背包没有或始终吃不上时记下原因后照常排本，不中断循环。
    /// </summary>
    private bool TryFinishFood(in DutyFlowContext ctx, DutyPrepOptions options, in DutyConsumableSnapshot buffs, out uint usedItemId)
    {
        usedItemId = 0u;
        if (_foodHandled || options.FoodItemId == 0u)
            return true;

        var eaten = _foodSubmitted
            ? buffs.HasFoodBuff && (!_buffsBeforeFood.HasFoodBuff || buffs.FoodRemainingSec > _buffsBeforeFood.FoodRemainingSec)
            : buffs.HasFoodBuff && buffs.FoodRemainingSec >= options.FoodRefreshRemainingSec;
        if (eaten)
        {
            _foodHandled = true;
            return true;
        }

        if (float.IsNegativeInfinity(_foodStartSec))
            _foodStartSec = ctx.NowSec;
        if ((ctx.NowSec - _foodStartSec) >= FoodTimeoutSec)
            return SkipFood(DutyFoodIssue.NotConfirmed);

        if (ctx.InCombat || ctx.IsBetweenAreas || ctx.IsPlayerBusy
            || ctx.NowSec < _nextActionAllowedSec
            || !IsCooldownReady(ctx.NowSec, _lastFoodAttemptSec, ConsumableCooldownSec(options)))
        {
            return false;
        }

        var result = _port.TryUseConsumable(options.FoodItemId, ctx.PlayerGameObjectId);
        ScheduleJitter(ctx.NowSec, options);
        if (result.IsFailed)
            return SkipFood(DutyFoodIssue.NotOwned);
        if (!result.IsSucceeded)
            return false;

        if (!_foodSubmitted)
            _buffsBeforeFood = buffs;
        _foodSubmitted = true;
        _lastFoodAttemptSec = ctx.NowSec;
        usedItemId = options.FoodItemId;
        return false;
    }

    private bool SkipFood(DutyFoodIssue issue)
    {
        FoodIssue = issue;
        _foodHandled = true;
        return true;
    }

    private static float ConsumableCooldownSec(DutyPrepOptions options) =>
        float.IsFinite(options.ConsumableRetryCooldownSec) && options.ConsumableRetryCooldownSec > 0f
            ? options.ConsumableRetryCooldownSec
            : 10f;

    /// <summary>尝试按节流窗口逐项维护精炼药/经验卷轴（返回本次使用的物品 ID，未使用返回 0）。</summary>
    private uint TryMaintainConsumables(DutyPrepOptions options, in DutyConsumableSnapshot buffs, in DutyFlowContext ctx, out bool allHandled)
    {
        if (options.SpiritbondPotionItemId == 0u || buffs.HasSpiritbondBuff)
            _spiritbondHandled = true;
        if (options.CompanyExpScrollItemId == 0u || buffs.HasCompanyExpBuff)
            _expScrollHandled = true;

        var nowSec = ctx.NowSec;
        if (float.IsNegativeInfinity(_optionalStartSec)) _optionalStartSec = nowSec;
        // 药效可能迟到。提交后只看增益，不重发。可选增益缺失或冷却未结束时限时跳过。
        if (nowSec - _lastSpiritbondAttemptSec >= 8f && float.IsFinite(_lastSpiritbondAttemptSec))
            _spiritbondHandled = true;
        if (nowSec - _lastExpScrollAttemptSec >= 8f && float.IsFinite(_lastExpScrollAttemptSec))
            _expScrollHandled = true;
        allHandled = (_spiritbondHandled && _expScrollHandled) || nowSec - _optionalStartSec >= FoodTimeoutSec;
        if (allHandled || ctx.InCombat || ctx.IsBetweenAreas || ctx.IsPlayerBusy ||
            !float.IsFinite(nowSec) || nowSec < _nextActionAllowedSec)
            return 0u;

        var potion = !_spiritbondHandled;
        if (float.IsFinite(potion ? _lastSpiritbondAttemptSec : _lastExpScrollAttemptSec))
            return 0u;
        var item = potion ? options.SpiritbondPotionItemId : options.CompanyExpScrollItemId;
        var result = _port.TryUseConsumable(item, ctx.PlayerGameObjectId);
        ScheduleJitter(nowSec, options);
        if (potion)
        {
            _spiritbondHandled = result.IsFailed;
            if (result.IsSucceeded) _lastSpiritbondAttemptSec = nowSec;
        }
        else
        {
            _expScrollHandled = result.IsFailed;
            if (result.IsSucceeded) _lastExpScrollAttemptSec = nowSec;
        }
        return result.IsSucceeded ? item : 0u;
    }

    /// <summary>在确定性拟人防抖窗口内消费一个动作令牌。</summary>
    public bool TryConsumeJitterSlot(float nowSec, float minJitterSec = 0.15f, float maxJitterSec = 0.35f)
    {
        if (!float.IsFinite(nowSec) || nowSec < _nextActionAllowedSec)
            return false;

        ScheduleJitter(nowSec, minJitterSec, maxJitterSec);
        return true;
    }

    private static DutyPrepState StateAfterRepair(DutyPrepOptions options) =>
        options.AutoExtractMateria ? DutyPrepState.ExtractingMateria : DutyPrepState.MaintainingConsumables;

    private static float RepairTimeoutSec(DutyPrepOptions options) =>
        float.IsFinite(options.RepairConfirmTimeoutSec) && options.RepairConfirmTimeoutSec > 0f
            ? options.RepairConfirmTimeoutSec
            : 15f;

    private DutyPrepStatus FallBackToNpc()
    {
        _waitStartSec = float.NegativeInfinity;
        _targetRepairNpcId = 0UL;
        _targetRepairNpcMissingSinceSec = float.NegativeInfinity;
        _state = DutyPrepState.ApproachingRepairNpc;
        return BuildStatus(0u, DutyFlowMoveRequest.None);
    }

    private static float NormalizePositiveOption(float value, float fallback) =>
        float.IsFinite(value) && value > 0f ? value : fallback;

    /// <summary>窗口要逐层关闭，先转入关闭阶段，全部关闭后再报告失败，不让角色停在占用状态。</summary>
    private DutyPrepStatus FailAtNpc(float nowSec, DutyPrepFailureReason reason, string detail)
    {
        _pendingFailureReason = reason;
        _pendingFailureDetail = detail;
        _waitStartSec = nowSec;
        _state = DutyPrepState.ClosingNpcRepair;
        return BuildStatus(0u, DutyFlowMoveRequest.None);
    }

    private DutyPrepStatus Fail(DutyPrepFailureReason reason, string detail)
    {
        _state = DutyPrepState.Failed;
        _failureReason = reason;
        _failureDetail = detail;
        return BuildStatus(0u, DutyFlowMoveRequest.None);
    }

    private DutyPrepStatus BuildStatus(uint usedConsumableId, in DutyFlowMoveRequest move) =>
        new(
            _state,
            _failureReason,
            _failureDetail,
            _equippedGear,
            _repairConfirmed,
            _usedNpcRepair,
            _materiaConfirmed,
            _latestDurability.LowestConditionPercent,
            usedConsumableId,
            _targetRepairNpcId,
            move);

    private void ScheduleJitter(float nowSec, DutyPrepOptions options) =>
        ScheduleJitter(nowSec, options.MinJitterSec, options.MaxJitterSec);

    private void ScheduleJitter(float nowSec, float minSec, float maxSec)
    {
        var lo = float.IsFinite(minSec) ? MathF.Max(0f, minSec) : 0.15f;
        var hi = float.IsFinite(maxSec) ? MathF.Max(lo, maxSec) : MathF.Max(lo, 0.35f);

        var timeBits = (uint)BitConverter.SingleToInt32Bits(nowSec);
        var x = _jitterSeed ^ timeBits;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        if (x == 0u)
            x = 0x6D2B_79F5u;
        _jitterSeed = x;

        var t = (x & 0xFFFFu) / 65535f;
        _nextActionAllowedSec = nowSec + lo + ((hi - lo) * t);
    }

    private static bool TryFindRepairNpc(in DutyFlowContext ctx, float maxRangeYalms, out DutyFlowActor found)
    {
        var span = ctx.NearbyActors.Span;
        var rangeSq = MathF.Max(1f, maxRangeYalms);
        rangeSq *= rangeSq;
        var bestDistSq = float.MaxValue;
        var hasFound = false;
        found = default;

        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (!actor.IsRepairNpc || !actor.IsInteractable || actor.GameObjectId == 0UL)
                continue;
            if (MathF.Abs(ctx.PlayerPosition.Y - actor.Position.Y) > MaxRepairNpcHeightDeltaYalms)
                continue;

            var dSq = DutyFlowGeometry.HorizontalDistanceSquared(ctx.PlayerPosition, actor.Position);
            if (dSq <= rangeSq && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                found = actor;
                hasFound = true;
            }
        }

        return hasFound;
    }

    private static void ShiftTimer(ref float value, float delta)
    {
        if (!float.IsNegativeInfinity(value) && float.IsFinite(value))
            value += delta;
    }

    private static void ShiftPositiveTimer(ref float value, float delta)
    {
        if (value > 0f && float.IsFinite(value))
            value += delta;
    }

    private static bool IsCooldownReady(float nowSec, float lastAttemptSec, float cooldownSec) =>
        float.IsNegativeInfinity(lastAttemptSec) || (nowSec - lastAttemptSec) >= cooldownSec;
}
