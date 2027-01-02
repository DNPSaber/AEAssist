using AEAssist4.Framework.Diagnostics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using Dalamud.Game.ClientState.Party;
using Dalamud.Game.ClientState.Objects.SubKinds;
using System.Diagnostics.CodeAnalysis;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace AEAssist4.Framework.MemApi;

// 动作执行 MemApi 适配器：目标解析锁定、提交前 live 校验，并把结果回派给宿主。
[Service(typeof(IMemApiAction))]
public sealed class MemApiAction : IMemApiAction, IFrameworkUpdate
{
    public const byte GcdCooldownGroup = 58;

    private const int StandardHotbarCount = 10;
    private const int StandardHotbarSlotCount = 12;
    internal const uint CrossHotbarStartId = 10;
    internal const uint CrossHotbarEndExclusive = 18;
    private const int CrossHotbarSlotCount = 16;
    private const int ExpandedHoldSlotStart = 4;
    private const int ExpandedHoldSlotEndExclusive = 12;
    private const int DoubleCrossHotbarSlotCount = 8;
    private const string CrossHotbarAddon = "_ActionCross";

    private static readonly string[] StandardHotbarAddons =
    [
        "_ActionBar", "_ActionBar01", "_ActionBar02", "_ActionBar03", "_ActionBar04",
        "_ActionBar05", "_ActionBar06", "_ActionBar07", "_ActionBar08", "_ActionBar09"
    ];

    private static readonly string[] DoubleCrossHotbarAddons = ["_ActionDoubleCrossL", "_ActionDoubleCrossR"];

    private readonly IDataManager _dataManager;
    private readonly IObjectTable _objectTable;
    private readonly IPlayerState _playerState;
    // 静态 Action 表元信息与射程缓存（按具体 actionId 键控，运行期不变），避免每帧重复查 Excel 与原生射程。
    private readonly record struct ActionMeta(
        byte ClassJobLevel,
        bool TargetArea,
        bool IsGcd,
        bool Found,
        float? ActionRange,
        uint UnlockLink = 0);
    private readonly Dictionary<uint, ActionMeta> _actionMetaCache = new();

    private float _animationLock;

    // 对应 BaseParam 行号：暴击 27、直击 22、信念 44、技速 45、咏速 46（前三项用于伤害判定，后两项用于 GCD 计算）。
    private const int CriticalHitAttributeIndex = 27;
    private const int DirectHitAttributeIndex = 22;
    private const int DeterminationAttributeIndex = 44;
    private const int SkillSpeedAttributeIndex = 45;
    private const int SpellSpeedAttributeIndex = 46;
    private uint? _criticalHit;
    private uint? _directHit;
    private uint? _determination;
    private uint? _skillSpeed;
    private uint? _spellSpeed;

    private readonly AEAssist4.Framework.Services.IClock _clock;
    private int _internalDispatchDepth;

    public MemApiAction(IDataManager dataManager, IObjectTable objectTable, IPlayerState playerState, AEAssist4.Framework.Services.IClock clock)
    {
        _clock = clock;
        _dataManager = dataManager;
        _objectTable = objectTable;
        _playerState = playerState;
    }

    /// <summary>当前框架线程是否正处于宿主主动调用 <c>ActionManager.UseAction</c> 的重入范围内。</summary>
    internal bool IsInternalDispatchActive => _internalDispatchDepth > 0;

    internal void EnterInternalDispatch() => _internalDispatchDepth++;

    internal void ExitInternalDispatch()
    {
        if (_internalDispatchDepth > 0)
            _internalDispatchDepth--;
    }

    int IFrameworkUpdate.Priority => UpdatePriorities.MemApiActionTracking;

    private readonly List<(long DueAtMs, uint OwnerId, uint StatusId)> _pendingStatusRemovals = [];
    public void ScheduleOwnedStatusRemoval(uint statusId, long delayMs)
    {
        if (statusId == 0)
            return;
        var owner = _objectTable.LocalPlayer?.EntityId ?? 0;
        var dueAt = _clock.ElapsedMs + Math.Max(0L, delayMs);
        // 避免无限堆积；同状态同归属更新到期时间。
        for (var i = 0; i < _pendingStatusRemovals.Count; i++)
        {
            if (_pendingStatusRemovals[i].OwnerId == owner && _pendingStatusRemovals[i].StatusId == statusId)
            {
                _pendingStatusRemovals[i] = (dueAt, owner, statusId);
                return;
            }
        }
        if (_pendingStatusRemovals.Count >= 16)
            _pendingStatusRemovals.RemoveAt(0);
        _pendingStatusRemovals.Add((dueAt, owner, statusId));
    }

    unsafe void IFrameworkUpdate.OnFrameworkUpdate()
    {
        if (_pendingStatusRemovals.Count > 0)
        {
            var nowMs = _clock.ElapsedMs;
            var localPlayer = _objectTable.LocalPlayer;
            for (var i = _pendingStatusRemovals.Count - 1; i >= 0; i--)
            {
                var pending = _pendingStatusRemovals[i];
                if (nowMs < pending.DueAtMs)
                    continue;
                _pendingStatusRemovals.RemoveAt(i);
                if (localPlayer is { } player && player.EntityId == pending.OwnerId && player.Address != 0)
                {
                    try
                    {
                        StatusManager.ExecuteStatusOff(pending.StatusId, player.EntityId);
                    }
                    catch (InvalidOperationException boundaryError)
                    {
                        BoundaryDiagnostics.Record(boundaryError);
                    }
                }
            }
        }

        var am = ReadableInstance();
        // ActionManager.AnimationLock 单位为秒，契约与下游（IMemApiAction.AnimationLock / CombatScheduler）统一为毫秒。
        _animationLock = am != null ? am->AnimationLock * 1000f : 0f;

        // 属性表在 UIState 里（`UIState.Instance()->PlayerState.Attributes`），不在 ActionManager 上；
        // 与 ActionManager 分开判空：动作锁读不到时，速度仍然可能是可读的；读不到时清零防止登出残留旧角色属性。
        var ui = ReadableUIState();
        if (ui == null)
        {
            _criticalHit = null;
            _directHit = null;
            _determination = null;
            _skillSpeed = null;
            _spellSpeed = null;
            return;
        }

        // `Attributes` 的静态类型是 int；这些是正数，显式转成契约面上的 uint?。
        _criticalHit = (uint)ui->PlayerState.Attributes[CriticalHitAttributeIndex];
        _directHit = (uint)ui->PlayerState.Attributes[DirectHitAttributeIndex];
        _determination = (uint)ui->PlayerState.Attributes[DeterminationAttributeIndex];
        _skillSpeed = (uint)ui->PlayerState.Attributes[SkillSpeedAttributeIndex];
        _spellSpeed = (uint)ui->PlayerState.Attributes[SpellSpeedAttributeIndex];
    }

    // ── 施法跟踪 ────────────────────────────────────────────────

    public float AnimationLock => _animationLock;

    public uint? SkillSpeed => _skillSpeed;

    public uint? SpellSpeed => _spellSpeed;

    public uint? CriticalHit => _criticalHit;

    public uint? DirectHit => _directHit;

    public uint? Determination => _determination;

    // ── 就绪判定 ────────────────────────────────────────────────────

    // During zone changes cooldowns can still be read, but native status checks require a player.
    private unsafe bool TryGetActionContext(out ActionManager* am, [NotNullWhen(true)] out IPlayerCharacter? local)
    {
        am = ReadableInstance();
        local = am == null ? null : _objectTable.LocalPlayer;
        return local != null;
    }

    public unsafe bool IsUnlocked(uint spellId)
    {
        if (!TryGetActionContext(out var am, out _) || am->GetActionStatus(ActionType.Action, spellId) == 559)
            return false;

        return IsUnlockLinkSatisfied(ReadActionMeta(spellId).UnlockLink);
    }

    public unsafe bool IsReady(uint spellId)
    {
        return TryGetActionContext(out var am, out _) && am->GetActionStatus(ActionType.Action, spellId) == 0;
    }

    // 只查使用条件：关掉复唱与读条/动画锁两项，让“冷却中”由调用方自己的冷却读数负责，
    // 避免公共复唱把整排热键图标误判成条件不满足；切图期间本地角色为空时提前返回，防止原生 GetActionStatus 解引用空角色。
    public unsafe bool AreUseConditionsMet(uint spellId, bool targetSelf = false)
    {
        if (!TryGetActionContext(out var am, out var player))
            return false;
        var targetId = targetSelf ? player.EntityId : 0xE000_0000UL;
        return am->GetActionStatus(ActionType.Action, am->GetAdjustedActionId(spellId), targetId,
            checkRecastActive: false, checkCastingActive: false) == 0;
    }

    public unsafe bool IsReadyOnTarget(uint spellId, ulong targetObjectId)
    {
        return TryGetActionContext(out var manager, out _) && manager->GetActionStatus(ActionType.Action, spellId, targetObjectId) == 0;
    }

    public unsafe PhantomActionSlots ReadPhantomActions()
    {
        if (DutyActionManager.Addresses.GetInstanceIfReady.Value == 0)
            return default;

        DutyActionManager* manager;
        try
        {
            manager = DutyActionManager.GetInstanceIfReady();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return default;
        }

        if (manager == null || manager->NumValidSlots <= 0)
            return default;

        // 逐槽位检查 ActionActive，避免槽位 0 未激活时丢弃槽位 1..4 的有效动作。
        var ids = manager->ActionId;
        var activeFlags = manager->ActionActive;
        var length = Math.Min(PhantomActionSlots.Count, Math.Min((int)manager->NumValidSlots, Math.Min(ids.Length, activeFlags.Length)));
        PhantomActionSlots slots = default;
        for (var index = 0; index < length; index++)
        {
            if (activeFlags[index])
                slots[index] = ids[index];
        }
        return slots;
    }

    public unsafe int ReadDutyActions(Span<DutyActionSlotSnapshot> destination)
    {
        if (destination.IsEmpty || DutyActionManager.Addresses.GetInstanceIfReady.Value == 0)
            return 0;

        DutyActionManager* manager;
        try
        {
            manager = DutyActionManager.GetInstanceIfReady();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return 0;
        }

        if (manager == null)
            return 0;

        var ids = manager->ActionId;
        var activeFlags = manager->ActionActive;
        var curCharges = manager->CurCharges;
        var maxCharges = manager->MaxCharges;
        var recasts = manager->Recast;

        var maxSlots = Math.Min((int)manager->NumValidSlots, Math.Min(ids.Length, activeFlags.Length));
        var count = Math.Min(destination.Length, Math.Max(0, maxSlots));
        if (count == 0)
            return 0;

        var am = ReadableInstance();
        for (var index = 0; index < count; index++)
        {
            var actionId = ids[index];
            var isActive = activeFlags[index];
            if (actionId == 0)
            {
                destination[index] = new DutyActionSlotSnapshot(0u, 0u, false, 0, 0, 0f, 0f, false, false, 0f);
                continue;
            }

            var adjusted = am != null ? am->GetAdjustedActionId(actionId) : actionId;
            var meta = ReadActionMeta(adjusted);

            byte slotMaxCharges;
            byte slotCurCharges;
            if (index < maxCharges.Length && maxCharges[index] > 0)
            {
                slotMaxCharges = maxCharges[index];
                slotCurCharges = index < curCharges.Length ? curCharges[index] : (byte)0;
            }
            else if (am != null)
            {
                slotMaxCharges = (byte)Math.Clamp(EffectiveChargeCap(adjusted), 0, byte.MaxValue);
                slotCurCharges = (byte)Math.Clamp(am->GetCurrentCharges(adjusted), 0u, byte.MaxValue);
            }
            else
            {
                slotMaxCharges = 0;
                slotCurCharges = 0;
            }

            var dutyRecastMs = index < recasts.Length && recasts[index].IsActive
                ? MathF.Max(0f, recasts[index].Total - recasts[index].Elapsed) * 1000f
                : 0f;

            var cooldownRemainingMs = dutyRecastMs;
            if (am != null)
            {
                var readySeconds = MainReadyInSeconds(am, adjusted);
                var extraGroup = am->GetAdditionalRecastGroup(ActionType.Action, adjusted);
                if (extraGroup >= 0)
                    readySeconds = MathF.Max(readySeconds, GroupRemainingSeconds(am, extraGroup));
                if (float.IsFinite(readySeconds))
                    cooldownRemainingMs = MathF.Max(cooldownRemainingMs, readySeconds * 1000f);
            }

            var castTimeMs = am != null
                ? MathF.Max(0f, ActionManager.GetAdjustedCastTime(ActionType.Action, adjusted))
                : 0f;

            destination[index] = new DutyActionSlotSnapshot(
                ActionId: actionId,
                AdjustedActionId: adjusted,
                IsActive: isActive,
                CurrentCharges: slotCurCharges,
                MaxCharges: slotMaxCharges,
                CooldownRemainingMs: cooldownRemainingMs,
                CastTimeMs: castTimeMs,
                IsGcd: meta.IsGcd,
                IsTargetArea: meta.TargetArea,
                RangeYalms: GetActionRange(adjusted, meta));
        }

        return count;
    }

    // 与 CombatScheduler.ActionQueueWindowMs（500ms）对齐，消除 450..500ms 间 GCD 通道开启但 IsUsable 仍为 false 的 50ms 空窗。
    internal const float GcdQueueLeadMs = 500;

    public unsafe bool CanQueueGcd(uint spellId, float cooldownRemainingMs, ulong targetObjectId = 0xE000_0000)
        => CanQueueGcd(spellId, cooldownRemainingMs, targetObjectId, ignoreActionQueued: false);

    public unsafe bool CanQueueGcd(uint spellId, float cooldownRemainingMs, ulong targetObjectId, bool ignoreActionQueued)
    {
        if (!(cooldownRemainingMs is >= 0 and <= GcdQueueLeadMs) || AnimationLock > 0)
            return false;
        return TryGetActionContext(out var manager, out _)
            && CanQueueGcdCore(manager, manager->GetAdjustedActionId(spellId), cooldownRemainingMs, targetObjectId, ignoreActionQueued);
    }

    private unsafe bool CanQueueGcdCore(ActionManager* manager, uint adjustedSpellId, float cooldownRemainingMs, ulong targetObjectId = 0xE000_0000,
        bool ignoreActionQueued = false)
    {
        if (manager == null || !(cooldownRemainingMs is >= 0 and <= GcdQueueLeadMs) || AnimationLock > 0)
            return false;
        var gcdRemaining = GetRemainingGCDMs(manager);
        if (!(gcdRemaining is > 0 and <= GcdQueueLeadMs) || cooldownRemainingMs > gcdRemaining + 1)
            return false;

        return (ignoreActionQueued || !manager->ActionQueued)
            && manager->GetActionStatus(ActionType.Action, adjustedSpellId, targetObjectId,
                checkRecastActive: false) == 0;
    }

    public bool IsLevelEnough(uint spellId)
    {
        var local = _objectTable.LocalPlayer;
        if (local == null) return false;
        return IsLevelEnoughForLevel(spellId, EffectivePlayerLevel);
    }

    internal int GetEffectivePlayerLevel() => EffectivePlayerLevel;

    private bool IsLevelEnoughForLevel(uint spellId, int effectiveLevel)
    {
        var meta = ReadActionMeta(spellId);
        return meta.Found && effectiveLevel >= meta.ClassJobLevel;
    }

    internal void SeedActionMetaForTest(
        uint spellId,
        byte classJobLevel,
        uint unlockLink,
        bool targetArea = false,
        bool isGcd = true,
        float? actionRange = null) =>
        _actionMetaCache[spellId] = new ActionMeta(classJobLevel, targetArea, isGcd, Found: true, actionRange, unlockLink);

    // 职业任务技能（如忍者 35 级地之印 2261 / 45 级人之印 2263）在未完成对应任务时，
    // GetActionStatus 可能因复唱、非 559 状态码或替换 ID（如 18806）而不返回 559；
    // 需结合 Action.UnlockLink 与 UIState.IsUnlockLinkUnlockedOrQuestCompleted 校验真实习得状态。
    private static unsafe bool IsUnlockLinkSatisfied(uint unlockLink)
    {
        if (unlockLink == 0)
            return true;

        if (UIState.Addresses.IsUnlockLinkUnlockedOrQuestCompleted.Value == 0)
            return true;

        var ui = ReadableUIState();
        return ui == null || ui->IsUnlockLinkUnlockedOrQuestCompleted(unlockLink);
    }

    private bool IsActionUnlockedByLinks(uint resolvedId, uint canonicalId, in ActionMeta resolvedMeta)
    {
        if (!IsUnlockLinkSatisfied(resolvedMeta.UnlockLink))
            return false;

        if (resolvedId == canonicalId)
            return true;

        var canonicalUnlockLink = ReadActionMeta(canonicalId).UnlockLink;
        return canonicalUnlockLink == resolvedMeta.UnlockLink || IsUnlockLinkSatisfied(canonicalUnlockLink);
    }

    private ActionMeta ReadActionMeta(uint spellId)
    {
        if (_actionMetaCache.TryGetValue(spellId, out var cached))
            return cached;

        float? range = ActionManager.Addresses.GetActionRange.Value != 0
            ? ActionManager.GetActionRange(spellId)
            : null;
        var meta = _dataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>() is { } sheet
            && sheet.TryGetRow(spellId, out var row)
            ? new ActionMeta(
                row.ClassJobLevel,
                row.TargetArea,
                row.CooldownGroup == GcdCooldownGroup || row.AdditionalCooldownGroup == GcdCooldownGroup,
                true,
                range,
                row.UnlockLink.RowId)
            : new ActionMeta(0, false, false, false, range);
        _actionMetaCache[spellId] = meta;
        return meta;
    }

    // 帧采样热路径批量读取单个动作的全部实时状态：复用同一次 ActionManager 指针、GetAdjustedActionId 与 GetActionStatus。
    internal unsafe ActionStateSnapshot SampleActionState(
        AEAssist4.CombatRoutine.ActionSamplerEntry entry,
        int effectiveLevel,
        long animationLockMs,
        out uint resolved,
        out bool unlocked)
    {
        var hasContext = TryGetActionContext(out var am, out _);
        resolved = entry.RequiresReplacementResolution && am != null
            ? am->GetAdjustedActionId(entry.CanonicalId)
            : entry.CanonicalId;
        if (entry.RequiresReplacementResolution && am != null && resolved == 0)
        {
            unlocked = false;
            return UnavailableActionState(entry);
        }

        var adjusted = am != null
            ? (entry.RequiresReplacementResolution ? resolved : am->GetAdjustedActionId(resolved))
            : resolved;
        var cap = am != null ? Math.Max((int)ActionManager.GetMaxCharges(adjusted, (uint)Math.Max(0, effectiveLevel)), 1) : 0;
        var current = am != null ? am->GetCurrentCharges(resolved) : 0u;
        var adjustedCurrent = resolved == adjusted ? current : am != null ? am->GetCurrentCharges(adjusted) : 0u;
        var group = am != null ? am->GetRecastGroup((int)ActionType.Action, adjusted) : -1;
        var resolvedGroup = am != null
            ? (resolved == adjusted ? group : am->GetRecastGroup((int)ActionType.Action, resolved))
            : -1;
        var detail = group >= 0 ? Detail(am, group) : null;

        var perChargeSeconds = am == null ? 0f : MainPerChargeSeconds(am, adjusted, group, cap);

        var durationMs = am == null ? 0d : perChargeSeconds * 1000d;

        float remainingMs;
        if (am == null)
        {
            remainingMs = CooldownUnknownMs;
        }
        else
        {
            var readySeconds = group < 0
                ? 0f
                : detail == null
                    ? CooldownUnknownMs
                    : detail->IsActive ? MathF.Max(0f, perChargeSeconds - detail->Elapsed) : 0f;
            var extra = am->GetAdditionalRecastGroup(ActionType.Action, adjusted);
            if (extra >= 0)
                readySeconds = MathF.Max(readySeconds, GroupRemainingSeconds(am, extra));
            remainingMs = readySeconds * 1000f;
        }

        float nextChargeMs;
        if (am == null)
        {
            nextChargeMs = CooldownUnknownMs;
        }
        else if (cap <= 1 || adjustedCurrent >= cap)
        {
            nextChargeMs = 0f;
        }
        else if (detail == null)
        {
            nextChargeMs = CooldownUnknownMs;
        }
        else if (!detail->IsActive)
        {
            nextChargeMs = 0f;
        }
        else
        {
            var perCharge = group != GcdRecastGroup ? perChargeSeconds : SingleChargeSeconds(adjusted);
            if (perCharge <= 0f)
            {
                nextChargeMs = 0f;
            }
            else
            {
                var progress = detail->Elapsed % perCharge;
                nextChargeMs = (progress <= 0f ? perCharge : perCharge - progress) * 1000f;
            }
        }

        var meta = ReadActionMeta(resolved);
        var actionStatus = hasContext ? am->GetActionStatus(ActionType.Action, resolved) : uint.MaxValue;
        unlocked = hasContext
            && actionStatus != 559
            && meta.Found
            && effectiveLevel >= meta.ClassJobLevel
            && IsActionUnlockedByLinks(resolved, entry.CanonicalId, in meta);
        var ready = hasContext && actionStatus == 0;
        var usable = unlocked && (ready
            || (entry.Kind == (byte)CombatRoutine.Contracts.ActionKind.Gcd
                && entry.TargetCompatibility != (byte)ActionTargetCompatibility.Ground
                && CanQueueGcdCore(am, resolved, remainingMs)));

        var castTimeMs = am != null ? Math.Max(0, ActionManager.GetAdjustedCastTime(ActionType.Action, adjusted)) : 0L;
        ushort? recastGroup = resolvedGroup < 0 ? null : (ushort)Math.Min(resolvedGroup, ushort.MaxValue);
        var offCooldown = am != null && am->IsActionOffCooldown(ActionType.Action, adjusted);
        var resourceSufficient = hasContext && am->CheckActionResources(ActionType.Action, adjusted) == 0;

        return new ActionStateSnapshot(
            entry.Key,
            Availability.Available,
            entry.CanonicalId,
            resolved,
            unlocked,
            usable,
            ToCooldownMs(durationMs),
            ToCooldownMs(remainingMs),
            (byte)Math.Clamp(current, 0u, byte.MaxValue),
            (byte)Math.Clamp(cap, 0, byte.MaxValue),
            ToCooldownMs(nextChargeMs),
            castTimeMs,
            animationLockMs,
            recastGroup,
            GetActionRange(resolved, meta),
            (ActionTargetCompatibility)entry.TargetCompatibility,
            IsOffCooldown: offCooldown,
            IsResourceSufficient: resourceSufficient);
    }

    internal static ActionStateSnapshot UnavailableActionState(in AEAssist4.CombatRoutine.ActionSamplerEntry entry) =>
        new(entry.Key, Availability.Unavailable, entry.CanonicalId, null, null, null, null, null, null, null,
            null, null, null, null, null, null);

    // 冷却是否转好交给游戏判定：它会算上滑步窗口，拿 Total/Elapsed 自己比会漏掉那一段。
    public unsafe bool IsActionOffCooldown(uint spellId)
    {
        var am = ReadableInstance();
        return am != null && am->IsActionOffCooldown(ActionType.Action, am->GetAdjustedActionId(spellId));
    }

    // 资源检查只看资源：返回 0 表示资源这一项没问题，非 0 就是缺（572 = 资源不足）。
    // 它不看冷却也不看目标条件——这正是 IsReady 之外作者需要的那个细分。
    public unsafe bool IsResourceSufficient(uint spellId)
    {
        return TryGetActionContext(out var am, out _) && am->CheckActionResources(ActionType.Action, am->GetAdjustedActionId(spellId)) == 0;
    }

    // ── GCD ──────────────────────────────────────────────────────────

    // GCD 的复唱组下标：Action 表的 CooldownGroup 是 1 基的，GetRecastGroupDetail 收 0 基下标，
    // 所以取 GcdCooldownGroup - 1。对 GCD 来说走的就是这一个组。
    private const int GcdRecastGroup = GcdCooldownGroup - 1;

    public unsafe float GetGCDDurationMs()
    {
        var am = ReadableInstance();
        if (am == null) return 0f;
        var detail = GcdDetail(am);
        if (detail == null || !detail->IsActive) return 0f;
        // 走 GetRecastTimeForGroup 以获取等级同步后的实际层数复唱（直读 RecastDetail.Total 会得到未同步值）；
        // 读不到时报 0 仅用于 SecondHalfOpen 相位提示，不直接开关任何 lane。
        return am->GetRecastTimeForGroup(GcdRecastGroup) * 1000f;
    }

    // 读不到 GCD 剩余时的保守默认值：0 会敞开 GCD 排队窗口（CombatScheduler.CalculateWindow），
    // +∞ 会因 float→int 饱和使 AllowedWeaves 变为上限 2 而敞开 oGCD lane。
    // 取 500 < v < 780 中段的 600ms（对应默认 ActionExecutionHost 预算参数），使两条 lane 均保持关闭（见 CombatSchedulerTests）。
    private const float GcdUnreadableRemainingMs = 600f;

    public unsafe float GetRemainingGCDMs() => GetRemainingGCDMs(ReadableInstance());

    private static unsafe float GetRemainingGCDMs(ActionManager* am)
    {
        if (am == null) return GcdUnreadableRemainingMs;
        var detail = GcdDetail(am);
        if (detail == null) return GcdUnreadableRemainingMs;
        if (!detail->IsActive) return 0f;
        return MathF.Max(0f, am->GetRecastTimeForGroup(GcdRecastGroup) - detail->Elapsed) * 1000f;
    }

    public unsafe ComboSnapshot? ReadCombo()
    {
        var manager = ReadableInstance();
        if (manager == null)
            return null;

        var combo = manager->Combo;
        if (!float.IsFinite(combo.Timer))
            return null;
        if (combo.Action == 0 || combo.Timer <= 0)
            return default(ComboSnapshot);

        return new ComboSnapshot(combo.Action, (long)Math.Ceiling(combo.Timer * 1000d));
    }

    // ── 复唱组的判空入口 ─────────────────────────────────────────────

    // 复唱组读取上限：只拦荒谬组号防越界，真实组号必须放行——新月岛辅助技能用 83/87 号组，
    // 超出 RecastAdvanceDetector 的 80 组快照范围，但原生 GetRecastGroupDetail 由游戏自行处理边界。
    private const int RecastGroupReadCapacity = 256;

    /// <summary>某个复唱组的读数；读不到（<paramref name="am"/> 为空、组号越界、游戏返回 null）报 null。</summary>
    private static unsafe RecastDetail* Detail(ActionManager* am, int group)
    {
        if (am == null || group < 0 || group >= RecastGroupReadCapacity) return null;
        return am->GetRecastGroupDetail(group);
    }

    /// <summary>GCD 复唱组的读数；读不到报 null。</summary>
    private static unsafe RecastDetail* GcdDetail(ActionManager* am) => Detail(am, GcdRecastGroup);

    // 统一将原生单例脱离游戏进程时抛出的 InvalidOperationException 收敛为 null，使下游判空分支在测试中可达。
    private static unsafe ActionManager* ReadableInstance()
    {
        try
        {
            return ActionManager.Instance();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return null;
        }
    }

    private static unsafe UIState* ReadableUIState()
    {
        try
        {
            return UIState.Instance();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return null;
        }
    }

    private static unsafe InventoryManager* ReadableInventoryManager()
    {
        try
        {
            return InventoryManager.Instance();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return null;
        }
    }

    // NaN / +Inf 冷却统一视为不可用（long.MaxValue），避免 (long)NaN == 0 把异常冷却误判为立即可用。
    internal static long ToCooldownMs(float ms) =>
        float.IsNaN(ms) || float.IsPositiveInfinity(ms) ? long.MaxValue : ms <= 0f ? 0L : (long)ms;

    internal static long ToCooldownMs(double ms) =>
        double.IsNaN(ms) || double.IsPositiveInfinity(ms) ? long.MaxValue : ms <= 0d ? 0L : (long)ms;

    // ── 冷却 ─────────────────────────────────────────────────────

    // RecastDetail 为充能资源条语义：Total = 单层复唱 × 满层数，Elapsed = 当前已攒量，
    // 剩余可用时间 = max(0, 单层复唱 - Elapsed)（用 Total - Elapsed 会误把满层时间当剩余）。
    public unsafe float GetCooldownMs(uint spellId)
    {
        var am = ReadableInstance();
        if (am == null) return CooldownUnknownMs;
        var adjusted = am->GetAdjustedActionId(spellId);
        var ready = MainReadyInSeconds(am, adjusted);
        // 附加复唱组：这个动作除了主冷却之外自己还挂的那个（非 spell 恒为 -1）。两个都得等，取较大者。
        var extra = am->GetAdditionalRecastGroup(ActionType.Action, adjusted);
        if (extra >= 0)
            ready = MathF.Max(ready, GroupRemainingSeconds(am, extra));
        return ready * 1000f;
    }

    // 冷却不可读时取 +∞（与 SimulatedCombatWorld 的 UnavailableDurationMs 同口径）：
    // 返回 0 会让 FrameQuery.ActionReadySoon 误判为"即将就绪"而提前开闸；落帧后 (long)+∞ 饱和为 long.MaxValue。
    private const float CooldownUnknownMs = float.PositiveInfinity;

    /// <summary>单次批采样热键/支援技能 UI 状态，复用同一次原生 ActionManager 指针与调整后 ID。</summary>
    public unsafe HotkeyActionUiSnapshot SampleHotkeyUiState(
        uint spellId,
        bool checkActionChange = false,
        bool includeConditionChecks = true,
        bool targetSelfForConditions = false)
    {
        var hasContext = TryGetActionContext(out var am, out var local);
        if (am == null)
            return new HotkeyActionUiSnapshot(spellId, CooldownUnknownMs, CooldownUnknownMs, 0u, 0, false, false, false, false);

        var actualId = checkActionChange ? am->GetAdjustedActionId(spellId) : spellId;
        if (actualId == 0)
            actualId = spellId;
        var adjusted = checkActionChange ? actualId : am->GetAdjustedActionId(actualId);

        var effectiveLevel = EffectivePlayerLevel;
        var chargeCap = Math.Max((int)ActionManager.GetMaxCharges(adjusted, (uint)Math.Max(0, effectiveLevel)), 1);
        var mainGroup = am->GetRecastGroup((int)ActionType.Action, adjusted);
        var ready = mainGroup < 0 ? 0f : GroupReadyInSeconds(am, adjusted, mainGroup, chargeCap);
        var extra = am->GetAdditionalRecastGroup(ActionType.Action, adjusted);
        if (extra >= 0)
            ready = MathF.Max(ready, GroupRemainingSeconds(am, extra));
        var cooldownMs = ready * 1000f;

        var currentCharges = am->GetCurrentCharges(actualId);
        var adjustedCharges = adjusted == actualId ? currentCharges : am->GetCurrentCharges(adjusted);
        var nextChargeMs = ComputeNextChargeMs(am, adjusted, mainGroup, chargeCap, adjustedCharges);

        // 切图期间本地角色为空，原生 GetActionStatus 查自身状态会解引用空角色而崩溃；此时只返回冷却/充能读数。
        if (!includeConditionChecks || !hasContext || local == null)
            return new HotkeyActionUiSnapshot(actualId, cooldownMs, nextChargeMs, currentCharges, chargeCap, false, false, false, false);

        var unlocked = am->GetActionStatus(ActionType.Action, actualId) != 559
            && IsActionUnlockedByLinks(actualId, spellId, ReadActionMeta(actualId));
        var levelEnough = IsLevelEnoughForLevel(actualId, effectiveLevel);
        var resourceOk = unlocked && am->CheckActionResources(ActionType.Action, adjusted) == 0;
        var targetId = 0xE000_0000UL;
        bool conditionsMet;
        if (targetSelfForConditions)
        {
            conditionsMet = am->GetActionStatus(ActionType.Action, adjusted, local.EntityId,
                checkRecastActive: false, checkCastingActive: false) == 0;
        }
        else
        {
            conditionsMet = am->GetActionStatus(ActionType.Action, adjusted, targetId,
                checkRecastActive: false, checkCastingActive: false) == 0;
        }

        return new HotkeyActionUiSnapshot(actualId, cooldownMs, nextChargeMs, currentCharges, chargeCap,
            unlocked, levelEnough, resourceOk, conditionsMet);
    }

    private unsafe float GroupReadyInSeconds(ActionManager* am, uint adjusted, int group, int chargeCap)
    {
        var detail = Detail(am, group);
        return detail == null ? CooldownUnknownMs
            : detail->IsActive ? MathF.Max(0f, MainPerChargeSeconds(am, adjusted, group, chargeCap) - detail->Elapsed) : 0f;
    }

    private static unsafe float ComputeNextChargeMs(ActionManager* am, uint adjusted, int group, int cap, uint currentCharges)
    {
        if (cap <= 1 || currentCharges >= cap)
            return 0f;
        var detail = Detail(am, group);
        if (detail == null)
            return CooldownUnknownMs;
        var perCharge = SingleChargeSeconds(adjusted);
        if (perCharge <= 0f)
            return 0f;
        var progress = detail->Elapsed % perCharge;
        return (progress <= 0f ? perCharge : perCharge - progress) * 1000f;
    }

    /// <summary>下一层充能还要多久（ms）；已经满充能时为 0，读不到时为 <see cref="float.PositiveInfinity"/>。
    /// 与 <see cref="GetCooldownMs"/> 的区别：后者回答"现在能不能按"，这个回答"再攒一层要多久"。</summary>
    public unsafe float GetNextChargeMs(uint spellId)
    {
        var am = ReadableInstance();
        if (am == null) return CooldownUnknownMs;
        var adjusted = am->GetAdjustedActionId(spellId);
        var cap = EffectiveChargeCap(adjusted);
        if (cap <= 1) return 0f;
        if (am->GetCurrentCharges(adjusted) >= cap) return 0f;

        var group = am->GetRecastGroup((int)ActionType.Action, adjusted);
        var detail = Detail(am, group);
        if (detail == null) return CooldownUnknownMs;
        var perCharge = SingleChargeSeconds(adjusted);
        if (perCharge <= 0f) return 0f;
        // 攒满一层是 Elapsed 跨过单次复唱的下一个整数倍；刚好整除时说明刚用掉一层，等满一整轮。
        var progress = detail->Elapsed % perCharge;
        return (progress <= 0f ? perCharge : perCharge - progress) * 1000f;
    }

    /// <summary>单次复唱总时长（多充能技能返回单层时长，剩余冷却请看 <see cref="GetCooldownMs"/>）。</summary>
    public unsafe TimeSpan GetRecastTime(uint spellId)
    {
        var am = ReadableInstance();
        if (am == null) return TimeSpan.Zero;
        var adjusted = am->GetAdjustedActionId(spellId);
        var group = am->GetRecastGroup((int)ActionType.Action, adjusted);
        return TimeSpan.FromSeconds(MainPerChargeSeconds(am, adjusted, group));
    }

    private int EffectiveChargeCap(uint adjusted)
        => Math.Max((int)ActionManager.GetMaxCharges(adjusted, (uint)Math.Max(0, EffectivePlayerLevel)), 1);

    // 复唱组的总时长可能仍按未同步的层数记账（如 60 级虹吸弹的总时长为 90 秒，手里只有两层）。
    // 多充能动作直接问客户端每层复唱。公共 GCD 随最后使用的战技变化，只读组时长。
    private static unsafe float SingleChargeSeconds(uint adjusted)
        => ActionManager.GetAdjustedRecastTime(ActionType.Action, adjusted) / 1000f;

    private unsafe float MainPerChargeSeconds(ActionManager* am, uint adjusted, int group, int? chargeCap = null)
    {
        if (group < 0) return 0f;
        if (group == GcdRecastGroup) return am->GetRecastTimeForGroup(group);
        if ((chargeCap ?? EffectiveChargeCap(adjusted)) > 1) return SingleChargeSeconds(adjusted);

        // 复唱组尚无时长时，已就绪的单充能动作仍有自己的复唱时长。
        var seconds = am->GetRecastTimeForGroup(group);
        return seconds == 0f ? SingleChargeSeconds(adjusted) : seconds;
    }

    // 主复唱组的"还要多久能用"；读不到复唱组时报"未知"（+∞）而不是 0。
    // 0 会被读成"现在就能按"，理由见 `CooldownUnknownMs`。
    private unsafe float MainReadyInSeconds(ActionManager* am, uint adjusted)
    {
        var group = am->GetRecastGroup((int)ActionType.Action, adjusted);
        if (group < 0) return 0f;
        var detail = Detail(am, group);
        return detail == null ? CooldownUnknownMs
            : detail->IsActive ? MathF.Max(0f, MainPerChargeSeconds(am, adjusted, group) - detail->Elapsed) : 0f;
    }

    // 某个复唱组的剩余时长，按单次冷却算（附加组不分充能——它是"除了主冷却之外另挂的一个冷却"）。
    // 读不到时同样报"未知"：这个值会和主冷却取较大者，报 0 等于放行。
    private static unsafe float GroupRemainingSeconds(ActionManager* am, int group)
    {
        var detail = Detail(am, group);
        if (detail == null) return CooldownUnknownMs;
        if (!detail->IsActive) return 0f;
        return MathF.Max(0f, am->GetRecastTimeForGroup(group) - detail->Elapsed);
    }

    // ── 充能次数 ──────────────────────────────────────────────────────

    public unsafe uint CurrentCharges(uint spellId)
    {
        var am = ReadableInstance();
        return am != null ? am->GetCurrentCharges(spellId) : 0u;
    }

    public unsafe int MaxCharges(uint spellId)
    {
        var am = ReadableInstance();
        // 等级同步会去掉增加充能的特性。无充能动作返回 0，逻辑上仍算一层。
        return am != null ? EffectiveChargeCap(am->GetAdjustedActionId(spellId)) : 0;
    }

    private int EffectivePlayerLevel
        => _playerState.IsLoaded && _playerState.EffectiveLevel > 0
            ? _playerState.EffectiveLevel : _objectTable.LocalPlayer?.Level ?? 0;

    // ── 连击 ────────────────────────────────────────────────────────

    public unsafe uint CheckActionChange(uint spellId)
    {
        var am = ReadableInstance();
        return am != null ? am->GetAdjustedActionId(spellId) : spellId;
    }

    // ── 射程 / 视线 ─────────────────────────────────────────────────

    // 射程与视线均由游戏 GetActionInRangeOrLoS 统一判定（566=超出距离，562=视线受阻），避免自建射线与客户端结论分歧。
    public unsafe ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget)
    {
        // 地面指向技能：坐标是玩家自己瞄的，射程由游戏在真正施加时夹取，这里不做判定。
        if (frozenTarget.Kind == ResolvedActionTargetKind.Location)
            return ActionRangeCheck.Ok;

        var am = ReadableInstance();
        var player = _objectTable.LocalPlayer;
        if (am == null || player == null)
            return ActionRangeCheck.TargetUnresolved;
        // 提交目标是锁定后的对象，不是当前选中目标——所以必须按它自己的坐标判定。
        if (ResolveEntity(frozenTarget.ObjectId).GameObject is not { } targetObject)
            return ActionRangeCheck.TargetUnresolved;

        var meta = ReadActionMeta(spellId);
        if (!meta.Found)
            return ActionRangeCheck.TargetUnresolved;
        // 地面 AoE 类动作没有可判定的目标，游戏也只要求能放下。
        if (meta.TargetArea)
            return ActionRangeCheck.Ok;

        var source = (GameObject*)(void*)player.Address;
        var target = (GameObject*)(void*)targetObject.Address;
        if (source == null || target == null)
            return ActionRangeCheck.TargetUnresolved;

        // 游戏返回的是 LogMessage 行号：0 = 没问题，566 = 超出技能距离，562 = 视线被挡。
        return ActionManager.GetActionInRangeOrLoS(am->GetAdjustedActionId(spellId), source, target) switch
        {
            OutOfRangeCode => ActionRangeCheck.OutOfRange,
            LineOfSightBlockedCode => ActionRangeCheck.LineOfSightBlocked,
            _ => ActionRangeCheck.Ok
        };
    }

    // GetActionInRangeOrLoS 的返回码（LogMessage 行号）：566 超出技能距离，562 视线被挡。
    // 判据与取舍见上面 `CheckActionRange` 的说明。
    private const uint OutOfRangeCode = 566;
    private const uint LineOfSightBlockedCode = 562;

    public float GetActionRange(uint spellId) => GetActionRange(spellId, ReadActionMeta(spellId));

    private float GetActionRange(uint spellId, ActionMeta meta)
    {
        if (meta.ActionRange is { } range)
            return range;
        if (ActionManager.Addresses.GetActionRange.Value == 0)
            return 0f;
        var measured = ActionManager.GetActionRange(spellId);
        _actionMetaCache[spellId] = meta with { ActionRange = measured };
        return measured;
    }

    // 复唱组下标：GetRecastGroup 返回负数表示这个动作没有组。作者用它判"同一个组＝共用复唱计时"。
    public unsafe ushort? RecastGroup(uint spellId)
    {
        var am = ReadableInstance();
        if (am == null) return null;
        var group = am->GetRecastGroup((int)ActionType.Action, spellId);
        return group < 0 ? null : (ushort)Math.Min(group, ushort.MaxValue);
    }

    public unsafe bool? IsGcdAction(uint spellId)
    {
        var am = ReadableInstance();
        if (am == null)
            return null;
        var adjusted = am->GetAdjustedActionId(spellId);
        var mainGroup = am->GetRecastGroup((int)ActionType.Action, adjusted);
        var extraGroup = am->GetAdditionalRecastGroup(ActionType.Action, adjusted);
        if (mainGroup < 0 && extraGroup < 0)
            return null;
        return mainGroup == GcdRecastGroup || extraGroup == GcdRecastGroup;
    }

    // ── 咏唱 ────────────────────────────────────────────────────

    // 咏唱时长：瞬发动作返回 0，那是真实事实而不是缺失。
    public unsafe long GetCastTimeMs(uint spellId)
    {
        var am = ReadableInstance();
        if (am == null) return 0;
        var adjusted = am->GetAdjustedActionId(spellId);
        return Math.Max(0, ActionManager.GetAdjustedCastTime(ActionType.Action, adjusted));
    }

    // 当前咏唱动作 ID（0 表示未读条）；由 NativeBattleCast 守卫无效地址。
    public uint CurrentCastingActionId() => NativeBattleCast.Read(_objectTable.LocalPlayer?.Address ?? 0)?.ActionId ?? 0u;

    // 读取当前读条动作、类别与已转换的目标 EntityId；排除坐骑与任务道具以便宿主服务层准确归因与防抖。
    public unsafe BattleCastRead? ReadCurrentCast()
    {
        if (NativeBattleCast.Read(_objectTable.LocalPlayer?.Address ?? 0) is not { IsCasting: true } cast || cast.ActionId == 0)
            return null;

        var targetId = 0UL;
        var rawTargetId = (ulong)cast.TargetId;
        if (rawTargetId is not (0 or 0xE000_0000))
        {
            if (_objectTable.SearchById(cast.TargetId) is { EntityId: > 0 and not 0xE000_0000 and var entityId })
                targetId = entityId;
            else if (rawTargetId <= uint.MaxValue
                && _objectTable.SearchByEntityId((uint)rawTargetId) is { EntityId: > 0 and not 0xE000_0000 and var fallbackId })
                targetId = fallbackId;
        }

        return new BattleCastRead(
            cast.ActionId,
            cast.ActionType,
            targetId,
            cast.ActionType is (byte)ActionType.Mount or (byte)ActionType.EventItem);
    }

    public void SuppressCombatActions(ulong expectedPlayerId) => SuppressCombatActions(expectedPlayerId, cancelCast: true);

    public void SuppressPendingCombatActions(ulong expectedPlayerId) => SuppressCombatActions(expectedPlayerId, cancelCast: false);

    private unsafe void SuppressCombatActions(ulong expectedPlayerId, bool cancelCast)
    {
        if (_objectTable.LocalPlayer is not { Address: not 0 } player || player.EntityId != expectedPlayerId)
            return;

        // ActionQueued 是原生队列的有效位；保留动作、目标等其余字段交给游戏覆盖。
        var manager = ReadableInstance();
        if (manager != null && manager->ActionQueued)
            manager->ActionQueued = false;

        var ui = ReadableUIState();
        if (ui == null)
            return;

        if (cancelCast && Hotbar.MemberFunctionPointers.CancelCast != null && NativeBattleCast.Read(player.Address) is { IsCasting: true })
            ui->Hotbar.CancelCast();
        if (ui->WeaponState.AutoAttackState.IsAutoAttacking && AutoAttackState.MemberFunctionPointers.Set != null)
            ui->WeaponState.AutoAttackState.Set(false);
    }

    public unsafe void SuppressAutoAttack(ulong expectedPlayerId)
    {
        if (_objectTable.LocalPlayer is not { Address: not 0 } player || player.EntityId != expectedPlayerId)
            return;

        var ui = ReadableUIState();
        if (ui == null)
            return;

        if (ui->WeaponState.AutoAttackState.IsAutoAttacking && AutoAttackState.MemberFunctionPointers.Set != null)
            ui->WeaponState.AutoAttackState.Set(false);
    }

    public unsafe bool TryCancelCast(ulong expectedPlayerId)
    {
        if (_objectTable.LocalPlayer is not { Address: not 0 } player || player.EntityId != expectedPlayerId)
            return false;
        if (NativeBattleCast.Read(player.Address) is not { IsCasting: true } cast)
            return false;
        if (cast.ActionType is (byte)ActionType.Mount or (byte)ActionType.EventItem)
            return false;

        var ui = ReadableUIState();
        if (ui == null || Hotbar.MemberFunctionPointers.CancelCast == null)
            return false;

        // ActionQueued 是原生队列的有效位；先清除以免断条后立刻触发待发技能。
        var manager = ReadableInstance();
        if (manager != null && manager->ActionQueued)
            manager->ActionQueued = false;

        ui->Hotbar.CancelCast();
        return true;
    }

    // ── 道具 / 药水 ───────────────────────────────────────────────────

    // 道具不走动作采样: 复唱按 ActionType.Item 直接问复唱计时器, 不自己算 recast group,
    // 免得把物品的 group 映射搞错(物品的 group 来自 Item 表, 与技能不是一套)。
    public unsafe ItemStateRead ReadItemState(uint itemId)
    {
        var am = ReadableInstance();
        if (am == null)
            return default;

        var inventory = ReadableInventoryManager();
        var baseItemId = ItemIdResolver.BaseItemId(itemId);
        // 只看背包: 装备栏/军械库对消耗品没有意义, 显式关掉避免把同名装备算成"持有"。
        // HQ 是独立计数，只查 NQ 会把只有 HQ 的药误判为未持有。
        var owned = inventory != null
            && (inventory->GetInventoryItemCount(baseItemId, false, false, false, 0) > 0
                || inventory->GetInventoryItemCount(baseItemId, true, false, false, 0) > 0);
        var queryId = ResolveUsableItemId(itemId);
        var active = am->IsRecastTimerActive(ActionType.Item, queryId);
        return new ItemStateRead(owned, active,
            am->GetRecastTime(ActionType.Item, queryId) * 1000f,
            am->GetRecastTimeElapsed(ActionType.Item, queryId) * 1000f);
    }

    public unsafe uint ResolveUsableItemId(uint itemId)
    {
        if (itemId == 0)
            return 0;
        var inventory = ReadableInventoryManager();
        if (inventory == null)
            return itemId;
        var baseItemId = ItemIdResolver.BaseItemId(itemId);
        return ItemIdResolver.Resolve(
            itemId,
            inventory->GetInventoryItemCount(baseItemId, false, false, false, 0),
            inventory->GetInventoryItemCount(baseItemId, true, false, false, 0));
    }

    public unsafe bool TryCollectOwnedInventoryItemIds(ISet<uint> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.Clear();

        var inventory = ReadableInventoryManager();
        if (inventory == null)
            return false;

        ReadOnlySpan<InventoryType> pages =
        [
            InventoryType.Inventory1,
            InventoryType.Inventory2,
            InventoryType.Inventory3,
            InventoryType.Inventory4,
        ];

        for (var p = 0; p < pages.Length; p++)
        {
            var container = inventory->GetInventoryContainer(pages[p]);
            if (container == null || !container->IsLoaded || container->Items == null || container->Size <= 0)
                continue;

            for (var i = 0; i < container->Size; i++)
            {
                var item = container->Items[i];
                if (item.ItemId != 0 && item.Quantity > 0)
                    destination.Add(ItemIdResolver.BaseItemId(item.ItemId));
            }
        }

        return true;
    }

    // 复唱组数量：对应 ActionManager 的定长 _cooldowns 数组，用来整表比对"哪个组刚被触发"。
    private const int RecastGroupCapacity = RecastAdvanceDetector.GroupCapacity;

    // 复唱组基线需每帧更新，否则同一动作连发时无法通过资源条回退识别再次触发（见 RecastGroupBaseline）。
    private readonly RecastGroupBaseline _groupBaseline = new();
    // 本帧的整表读数落点：先攒进它，用完再由 `RecastGroupBaseline` 换成基线。
    private readonly RecastGroupSnapshot[] _groupSnapshotScratch = new RecastGroupSnapshot[RecastGroupCapacity];
    private bool _sequenceInitialized;
    private ushort _lastSequence;

    // 读取游戏维护的动作序号，并在推进时由复唱组快照反查实际触发的动作 ID（非本插件提交且无组变化的动作不产出事件）。
    public unsafe ActionSequenceRead ReadActionSequence()
    {
        var am = ReadableInstance();
        if (am == null)
            return ActionSequenceRead.Unavailable;

        // 整表读数**每帧**都要抓：它是基线的来源，而基线必须是"上一帧的观测"（见 `RecastGroupBaseline`）。
        CaptureGroupSnapshots(am, _groupSnapshotScratch);
        var sequence = am->LastUsedActionSequence;
        // 首次观测只播种，不报推进：否则插件刚加载时会把历史状态当成"刚刚用了一个动作"。
        if (!_sequenceInitialized)
        {
            _sequenceInitialized = true;
            _lastSequence = sequence;
            _groupBaseline.Observe(_groupSnapshotScratch, sequenceAdvanced: false, GcdRecastGroup);
            return new(true, false, sequence, 0);
        }

        var advanced = sequence != _lastSequence;
        _lastSequence = sequence;
        var group = _groupBaseline.Observe(_groupSnapshotScratch, advanced, GcdRecastGroup);
        return new(true, advanced, sequence, group == RecastAdvanceDetector.NotFound ? 0u : _groupSnapshotScratch[group].ActionId);
    }

    public unsafe ActionQueueRead? ReadActionQueue()
    {
        var manager = ReadableInstance();
        if (manager == null)
            return null;
        return manager->ActionQueued && manager->QueuedActionType == ActionType.Action
            ? new(manager->QueuedActionId, manager->QueuedTargetId.Id, manager->LastUsedActionSequence)
            : new(0, 0, manager->LastUsedActionSequence);
    }

    public unsafe void ClearActionQueue()
    {
        var manager = ReadableInstance();
        if (manager != null && manager->ActionQueued)
            manager->ActionQueued = false;
    }

    public unsafe void PulseHotbarAction(uint actionId)
    {
        var manager = ReadableInstance();
        if (manager == null || actionId == 0)
            return;

        try
        {
            var units = RaptureAtkUnitManager.Instance();
            var hotbars = RaptureHotbarModule.Instance();
            if (units == null || hotbars == null)
                return;

            var adjusted = manager->GetAdjustedActionId(actionId);
            PulseStandardHotbars(units, hotbars, manager, adjusted);
            PulseCrossHotbar(units, hotbars, manager, adjusted);
            PulseDoubleCrossHotbars(units, hotbars, manager, adjusted);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 客户端未初始化热栏或当前 SDK 未解析到入口时，跳过动画。
        }
    }

    internal static bool IsCrossHotbarId(uint hotbarId)
        => hotbarId is >= CrossHotbarStartId and < CrossHotbarEndExclusive;

    internal static bool TryResolveExpandedHoldTargetFallback(uint currentHotbarId, uint mapValue, out uint hotbarId, out bool useLeftSide)
    {
        if (mapValue is < 1 or > 20 || !IsCrossHotbarId(currentHotbarId))
        {
            hotbarId = 0;
            useLeftSide = false;
            return false;
        }

        useLeftSide = (mapValue & 1) != 0;
        var rawTarget = CrossHotbarStartId + ((mapValue - 1) >> 1);
        var adjusted = rawTarget == 19 ? currentHotbarId - 1 : rawTarget == 18 ? currentHotbarId + 1 : rawTarget;
        hotbarId = adjusted >= CrossHotbarEndExclusive
            ? CrossHotbarStartId
            : adjusted < CrossHotbarStartId
                ? CrossHotbarEndExclusive - 1
                : adjusted;
        return true;
    }

    internal static bool TryMapCrossHotbarSlot(int uiIndex, bool isExpandedHold, bool expandedUseLeftSide, out uint raptureSlotIndex)
    {
        if (!isExpandedHold)
        {
            if (uiIndex is >= 0 and < CrossHotbarSlotCount)
            {
                raptureSlotIndex = (uint)uiIndex;
                return true;
            }

            raptureSlotIndex = 0;
            return false;
        }

        if (uiIndex is >= ExpandedHoldSlotStart and < ExpandedHoldSlotEndExclusive)
        {
            raptureSlotIndex = (uint)(uiIndex - ExpandedHoldSlotStart + (expandedUseLeftSide ? 0 : 8));
            return true;
        }

        raptureSlotIndex = 0;
        return false;
    }

    internal static bool TryMapDoubleCrossHotbarSlot(int uiIndex, bool useLeftSide, bool showLeftGroup, bool showRightGroup, out uint raptureSlotIndex)
    {
        if (uiIndex is < 0 or >= DoubleCrossHotbarSlotCount
            || (uiIndex < 4 && !showLeftGroup)
            || (uiIndex >= 4 && !showRightGroup))
        {
            raptureSlotIndex = 0;
            return false;
        }

        raptureSlotIndex = (useLeftSide ? 0u : 8u) + (uint)uiIndex;
        return true;
    }

    private static unsafe bool MatchesHotbarAction(ActionManager* manager, RaptureHotbarModule.HotbarSlot* slot, uint adjustedActionId)
        => slot != null
            && slot->CommandType == RaptureHotbarModule.HotbarSlotType.Action
            && slot->CommandId != 0
            && ((slot->ApparentSlotType == RaptureHotbarModule.HotbarSlotType.Action && slot->ApparentActionId == adjustedActionId)
                || manager->GetAdjustedActionId(slot->CommandId) == adjustedActionId);

    private static unsafe bool CanPulseSlot(AddonActionBarBase* bar, int index)
        => index >= 0
            && index < bar->ActionBarSlotVector.Count
            && bar->ActionBarSlotVector.First != null
            && bar->ActionBarSlotVector.First[index].ComponentDragDrop != null;

    private static unsafe void PulseStandardHotbars(RaptureAtkUnitManager* units, RaptureHotbarModule* hotbars, ActionManager* manager, uint adjusted)
    {
        foreach (var name in StandardHotbarAddons)
        {
            var unit = units->GetAddonByName(name);
            if (unit == null || !unit->IsVisible || !unit->IsReady)
                continue;

            var bar = (AddonActionBarBase*)unit;
            if (bar->RaptureHotbarId >= StandardHotbarCount || bar->DisplayPetBar || bar->DragDropInProgress)
                continue;

            var count = Math.Min(Math.Min((int)bar->SlotCount, StandardHotbarSlotCount), bar->ActionBarSlotVector.Count);
            for (var index = 0; index < count; index++)
            {
                if (CanPulseSlot(bar, index) && MatchesHotbarAction(manager, hotbars->GetSlotById(bar->RaptureHotbarId, (uint)index), adjusted))
                    bar->PulseActionBarSlot(index);
            }
        }
    }

    private static unsafe void PulseCrossHotbar(RaptureAtkUnitManager* units, RaptureHotbarModule* hotbars, ActionManager* manager, uint adjusted)
    {
        var unit = units->GetAddonByName(CrossHotbarAddon);
        if (unit == null || !unit->IsVisible || !unit->IsReady || (unit->RootNode != null && !unit->RootNode->IsVisible()))
            return;

        var cross = (AddonActionCross*)unit;
        var bar = (AddonActionBarBase*)unit;
        if (cross->DisplayPetBar || cross->DisplayPetBarCross || cross->DragDropInProgress || cross->InEditMode || cross->DisplayChangeSet
            || (cross->ContainerNode != null && !cross->ContainerNode->IsVisible()))
            return;

        var isExpandedHold = cross->Selected is ActionCrossSelect.LR or ActionCrossSelect.RL;
        uint hotbarId;
        bool expandedUseLeftSide;
        if (isExpandedHold)
        {
            if (!TryResolveExpandedHoldTarget(cross, out hotbarId, out expandedUseLeftSide))
                return;
        }
        else
        {
            hotbarId = cross->RaptureHotbarId;
            expandedUseLeftSide = false;
        }

        if (!IsCrossHotbarId(hotbarId))
            return;

        var startIndex = isExpandedHold ? ExpandedHoldSlotStart : 0;
        var maxSlots = isExpandedHold ? ExpandedHoldSlotEndExclusive : CrossHotbarSlotCount;
        var count = Math.Min(Math.Min((int)cross->SlotCount, maxSlots), cross->ActionBarSlotVector.Count);
        var slotGroups = cross->SlotGroups;
        for (var uiIndex = startIndex; uiIndex < count; uiIndex++)
        {
            var groupIndex = uiIndex / 4;
            if (groupIndex < slotGroups.Length && slotGroups[groupIndex].SlotContainer != null && !slotGroups[groupIndex].SlotContainer->AtkResNode.IsVisible())
                continue;
            if (!TryMapCrossHotbarSlot(uiIndex, isExpandedHold, expandedUseLeftSide, out var raptureSlotIndex))
                continue;
            if (CanPulseSlot(bar, uiIndex) && MatchesHotbarAction(manager, hotbars->GetSlotById(hotbarId, raptureSlotIndex), adjusted))
                cross->PulseActionBarSlot(uiIndex);
        }
    }

    private static unsafe bool TryResolveExpandedHoldTarget(AddonActionCross* cross, out uint hotbarId, out bool useLeftSide)
    {
        try
        {
            var left = false;
            hotbarId = cross->GetExpandedHoldBarTarget(&left);
            useLeftSide = left;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return TryResolveExpandedHoldTargetFallback(cross->RaptureHotbarId, cross->ExpandedHoldMapValue, out hotbarId, out useLeftSide);
        }

        return IsCrossHotbarId(hotbarId);
    }

    private static unsafe void PulseDoubleCrossHotbars(RaptureAtkUnitManager* units, RaptureHotbarModule* hotbars, ActionManager* manager, uint adjusted)
    {
        foreach (var name in DoubleCrossHotbarAddons)
        {
            var unit = units->GetAddonByName(name);
            if (unit == null || !unit->IsVisible || !unit->IsReady || (unit->RootNode != null && !unit->RootNode->IsVisible()))
                continue;

            var doubleCross = (AddonActionDoubleCrossBase*)unit;
            var bar = (AddonActionBarBase*)unit;
            if (doubleCross->DisplayPetBar || doubleCross->DragDropInProgress
                || (doubleCross->ContainerNode != null && !doubleCross->ContainerNode->IsVisible()))
                continue;

            var hotbarId = (uint)doubleCross->BarTarget;
            if (!IsCrossHotbarId(hotbarId))
                continue;

            var showLeftGroup = doubleCross->ShowDPadSlots != 0
                && doubleCross->SlotContainerL != null
                && doubleCross->SlotContainerL->AtkResNode.IsVisible();
            var showRightGroup = doubleCross->SlotContainerR != null
                && doubleCross->SlotContainerR->AtkResNode.IsVisible();
            if (!showLeftGroup && !showRightGroup)
                continue;

            var useLeftSide = doubleCross->UseLeftSide != 0;
            var count = Math.Min(Math.Min((int)doubleCross->SlotCount, DoubleCrossHotbarSlotCount), doubleCross->ActionBarSlotVector.Count);
            for (var uiIndex = 0; uiIndex < count; uiIndex++)
            {
                if (!TryMapDoubleCrossHotbarSlot(uiIndex, useLeftSide, showLeftGroup, showRightGroup, out var raptureSlotIndex))
                    continue;
                if (CanPulseSlot(bar, uiIndex) && MatchesHotbarAction(manager, hotbars->GetSlotById(hotbarId, raptureSlotIndex), adjusted))
                    doubleCross->PulseActionBarSlot(uiIndex);
            }
        }
    }

    private unsafe void CaptureGroupSnapshots(ActionManager* am, RecastGroupSnapshot[] destination)
    {
        for (var group = 0; group < RecastGroupCapacity; group++)
        {
            var detail = Detail(am, group);
            destination[group] = detail != null ? new(detail->ActionId, detail->Elapsed) : default;
        }
    }

    internal const uint NinjaNinjutsuBaseActionId = 2260;

    /// <summary>判断是否为忍者结印派生的忍术/通灵之术动作 ID（原生热键栏始终通过 2260 触发）。</summary>
    internal static bool IsNinjaDerivedNinjutsuId(uint actionId) => actionId is
        2265 or 2266 or 2267 or 2268 or 2269 or 2270 or 2271 or 2272 or 16491 or 16492;

    /// <summary>判断一次派发是否属于派生忍术通过基础忍术 2260 的预期提交。</summary>
    internal static bool IsExpectedBaseDispatchForAdjusted(uint nativeSubmittedId, uint adjustedId) =>
        nativeSubmittedId == NinjaNinjutsuBaseActionId && IsNinjaDerivedNinjutsuId(adjustedId);

    // 仅当实时 GetAdjustedActionId(2260) 与预期派生忍术一致时才经由基础忍术 2260 派发，
    // 既对齐原版热键栏语义避免触发监听派生 ID 的结印重放钩子，又防止结印过期或突变时误放错误忍术/兔子。
    private static unsafe uint ResolveNativeUseActionId(ActionManager* am, NativeActionKind actionKind, uint adjusted) =>
        actionKind == NativeActionKind.Action
        && IsNinjaDerivedNinjutsuId(adjusted)
        && am->GetAdjustedActionId(NinjaNinjutsuBaseActionId) == adjusted
            ? NinjaNinjutsuBaseActionId
            : adjusted;

    public unsafe ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
    {
        var am = ReadableInstance();
        if (am == null)
            return ActionUseResult.Fail(ActionUseFailureKind.ActionManagerUnavailable, "ActionManager unavailable");

        var actionType = actionKind is NativeActionKind.Item or NativeActionKind.Potion ? ActionType.Item : ActionType.Action;
        // 统一在提交入口解析 HQ/NQ，host.potion、自动喝药与 bard.potion 都受益；HQ 优先。
        var adjusted = actionType == ActionType.Action ? am->GetAdjustedActionId(actionId) : ResolveUsableItemId(actionId);
        if (ActionUseResult.CheckExactActionId(actionKind, actionId, adjusted) is { } changed)
            return changed;

        // 地面指向动作：坐标直接交给游戏的 UseActionLocation，它会自行夹取射程并校验视线。
        if (target.Kind == ResolvedActionTargetKind.Location)
            return UseAtLocation(am, actionType, actionId, adjusted, target.Location);

        var targetResult = ResolveEntity(target.ObjectId);
        if (targetResult.GameObject == null)
            return ActionUseResult.Fail(ActionUseFailureKind.TargetResolutionFailed, targetResult.FailureReason ?? "target resolution failed");

        // 道具路径要带 extraParam 0xFFFF：游戏就是这么标记"用在自己身上"的，
        // 少这个参数会让部分消耗品用不出去。
        var extraParam = actionType == ActionType.Item ? (uint)0xFFFF : 0u;
        var targetEntityId = targetResult.GameObject.EntityId;
        var nativeActionId = actionType == ActionType.Action
            ? ResolveNativeUseActionId(am, actionKind, adjusted)
            : adjusted;
        var beforeSeq = am->LastUsedActionSequence;
        var beforeQueued = am->ActionQueued;
        var beforeQueuedId = am->QueuedActionId;
        var beforeQueuedTarget = am->QueuedTargetId.Id;
        bool accepted;
        EnterInternalDispatch();
        try
        {
            accepted = am->UseAction(actionType, nativeActionId, targetEntityId, extraParam);
        }
        finally
        {
            ExitInternalDispatch();
        }

        if (!accepted && actionType == ActionType.Action)
        {
            accepted = IsSecondaryAcceptanceObserved(
                beforeSeq, beforeQueued, beforeQueuedId, beforeQueuedTarget,
                am->LastUsedActionSequence, am->ActionQueued, am->QueuedActionId, am->QueuedTargetId.Id,
                adjusted, targetEntityId, nativeActionId);
        }

        return accepted
            ? ActionUseSucceeded(actionId, nativeActionId)
            : new ActionUseResult(false, ActionUseFailureKind.UseActionFailed, $"UseAction returned false for {actionKind} {nativeActionId} target {target.ObjectId}")
                { NativeSubmittedActionId = nativeActionId };
    }

    /// <summary>
    /// 当第三方 <c>UseAction</c> 钩子放行动作却返回 false 时，按原生动作序号推进或队列新写入判定实际已受理，
    /// 避免宿主漏记 attempt / 排队读条冻结并每帧重复提交。
    /// </summary>
    internal static bool IsSecondaryAcceptanceObserved(
        ushort beforeSequence,
        bool beforeQueued,
        uint beforeQueuedActionId,
        ulong beforeQueuedTargetId,
        ushort afterSequence,
        bool afterQueued,
        uint afterQueuedActionId,
        ulong afterQueuedTargetId,
        uint expectedAdjustedActionId,
        ulong expectedTargetEntityId,
        uint expectedNativeActionId = 0)
    {
        if (afterSequence != beforeSequence)
            return true;

        var matchedAction = afterQueuedActionId == expectedAdjustedActionId
            || (expectedNativeActionId != 0 && afterQueuedActionId == expectedNativeActionId);
        return afterQueued
            && matchedAction
            && afterQueuedTargetId == expectedTargetEntityId
            && (!beforeQueued
                || beforeQueuedActionId != afterQueuedActionId
                || beforeQueuedTargetId != expectedTargetEntityId);
    }

    private static ActionUseResult ActionUseSucceeded(uint requestedId, uint adjustedId) =>
        requestedId == adjustedId
            ? ActionUseResult.Success
            : ActionUseResult.Success with { NativeSubmittedActionId = adjustedId };

    private static unsafe ActionUseResult UseAtLocation(
        ActionManager* am, ActionType actionType, uint requestedId, uint adjustedId, System.Numerics.Vector3 location)
    {
        // targetId 用 0xE0000000（游戏自己的"无指定目标"哨兵），地面动作不看目标只看坐标。
        // location 是形参，本身就是栈上的副本，取地址安全。
        return am->UseActionLocation(actionType, adjustedId, 0xE0000000u, &location)
            ? ActionUseSucceeded(requestedId, adjustedId)
            : new ActionUseResult(false, ActionUseFailureKind.UseActionFailed, $"UseActionLocation returned false for {adjustedId} at {location}")
                { NativeSubmittedActionId = adjustedId };
    }

    private TargetResolutionResult ResolveEntity(ulong entityId)
    {
        if (entityId == 0)
            return new(null, "entity id must be greater than zero");
        if (entityId <= uint.MaxValue && _objectTable.SearchByEntityId((uint)entityId) is { } gameObject)
            return new(gameObject, null);

        return new(null, $"entity {entityId} not found");
    }

    // 目标解析结果载体：成功附带 GameObject，失败附带原因（`ResolveEntity` 的两条失败路径都填它）。
    private readonly record struct TargetResolutionResult(
        // 解析到的目标对象；失败为 null。
        IGameObject? GameObject,
        // 失败原因；成功为 null，`TryUseAction` 直接把它塞进 `ActionUseResult`。
        string? FailureReason);
}
