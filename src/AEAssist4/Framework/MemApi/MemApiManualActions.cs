using System.Buffers.Binary;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using ActionSheet = Lumina.Excel.Sheets.Action;

namespace AEAssist4.Framework.MemApi;

// ExecuteSlot / ExecuteSlotById 标记热栏调用来源（覆盖键鼠普通栏与手柄十字栏）；UseAction 提供游戏解析出的目标与动作参数，
// 并在热栏钩子不可用或宏/点击直达 UseAction 时经宿主重入闸门安全兜底捕获手动输入。
[Service(typeof(IMemApiManualActions))]
internal sealed unsafe class MemApiManualActions(
    IGameInteropProvider interop, IFramework framework, IClientState clientState, IObjectTable objects,
    IDataManager data, IMemApiAura auras, IMemApiDuty duty, IMemApiAction actions, IClock clock)
    : IMemApiManualActions, IDisposable
{
    private const ulong NoTarget = 0xE000_0000;
    private const int GcdRecastGroup = MemApiAction.GcdCooldownGroup - 1;
    private Hook<RaptureHotbarModule.Delegates.ExecuteSlot>? _executeSlot;
    private Hook<RaptureHotbarModule.Delegates.ExecuteSlotById>? _executeSlotById;
    private Hook<ActionManager.Delegates.UseAction>? _useAction;
    private Func<ManualActionPress, bool>? _capture;
    private bool _installAttempted;
    private uint _slotActionId;

    public void SetCapture(Func<ManualActionPress, bool>? capture)
    {
        if (capture is null)
        {
            Volatile.Write(ref _capture, null);
            return;
        }
        Volatile.Write(ref _capture, capture);
        if (_installAttempted)
            return;
        _installAttempted = true;
        try
        {
            var useAddress = (nint)ActionManager.MemberFunctionPointers.UseAction;
            if (!NativeCaptureMemory.IsExecutable(useAddress))
                throw new InvalidOperationException("The SDK action entry point is unavailable.");
            _useAction = interop.HookFromAddress<ActionManager.Delegates.UseAction>(useAddress, UseAction);
            _useAction.Enable();

            // 优先挂载 ExecuteSlot；国服 SDK 签名重叠且包装序言变化时，直接回退挂载 ExecuteSlotById
            //（覆盖普通键鼠热栏 0-9 与手柄十字热键栏/W 十字栏 10-17），绝不因此销毁 UseAction 钩子。
            var slotAddress = ResolveExecuteSlot();
            var byIdAddress = (nint)RaptureHotbarModule.MemberFunctionPointers.ExecuteSlotById;
            if (NativeCaptureMemory.IsExecutable(slotAddress))
            {
                _executeSlot = interop.HookFromAddress<RaptureHotbarModule.Delegates.ExecuteSlot>(slotAddress, ExecuteSlot);
                _executeSlot.Enable();
            }
            else if (NativeCaptureMemory.IsExecutable(byIdAddress))
            {
                _executeSlotById = interop.HookFromAddress<RaptureHotbarModule.Delegates.ExecuteSlotById>(byIdAddress, ExecuteSlotById);
                _executeSlotById.Enable();
                CoreLogger.Info("Manual action interception: using ExecuteSlotById + UseAction fallback hook.");
            }
            else
            {
                CoreLogger.Warning("Manual action interception: hotbar slot hook unavailable; using UseAction fallback.");
            }
        }
        catch (Exception exception)
        {
            DisposeHooks();
            CoreLogger.Warning($"Manual action interception unavailable: {exception.Message}");
        }
    }

    private static nint ResolveExecuteSlot()
    {
        var slot = (nint)RaptureHotbarModule.MemberFunctionPointers.ExecuteSlot;
        var byId = (nint)RaptureHotbarModule.MemberFunctionPointers.ExecuteSlotById;
        if (slot != byId || !NativeCaptureMemory.IsExecutable(byId))
            return slot;

        // 国服 SDK 的两个签名可能都命中按编号执行的包装函数。该版本三个分支分别找到普通栏、
        // 十字栏或兜底槽，再将 RDX 设置为槽指针并尾跳到同一实现。包装函数本身不能按槽指针 ABI 挂钩。
        Span<byte> wrapper = stackalloc byte[93];
        if (!NativeCaptureMemory.TryCopy((byte*)byId, wrapper)
            || !wrapper[..9].SequenceEqual(new byte[] { 0x4C, 0x8B, 0xC9, 0x41, 0x83, 0xF8, 0x10, 0x73, 0x45 })
            || wrapper[34] != 0xE9 || wrapper[73] != 0xE9 || wrapper[88] != 0xE9)
            return 0;

        var first = byId + 39 + BinaryPrimitives.ReadInt32LittleEndian(wrapper[35..]);
        var second = byId + 78 + BinaryPrimitives.ReadInt32LittleEndian(wrapper[74..]);
        var third = byId + 93 + BinaryPrimitives.ReadInt32LittleEndian(wrapper[89..]);
        if (first != second || first != third || !NativeCaptureMemory.IsExecutable(first))
            return 0;

        // 验证已知实现的入口及其从 RDX 读取 HotbarSlot.CommandType 的指令。
        Span<byte> entry = stackalloc byte[25];
        return NativeCaptureMemory.TryCopy((byte*)first, entry)
            && entry[..5].SequenceEqual(new byte[] { 0x48, 0x89, 0x5C, 0x24, 0x08 })
            && entry[18..].SequenceEqual(new byte[] { 0x0F, 0xB6, 0x82, 0xC7, 0, 0, 0 })
            ? first : 0;
    }

    private void DisposeHooks()
    {
        _executeSlot?.Dispose();
        Volatile.Write(ref _executeSlot, null);
        _executeSlotById?.Dispose();
        Volatile.Write(ref _executeSlotById, null);
        _useAction?.Dispose();
        Volatile.Write(ref _useAction, null);
    }

    public void Dispose()
    {
        Volatile.Write(ref _capture, null);
        DisposeHooks();
        _installAttempted = false;
    }

    private byte ExecuteSlot(RaptureHotbarModule* self, RaptureHotbarModule.HotbarSlot* slot)
    {
        var hook = Volatile.Read(ref _executeSlot);
        if (hook is null)
            return 0;
        var original = hook.Original;
        if (Volatile.Read(ref _capture) is null || !framework.IsInFrameworkUpdateThread)
            return original(self, slot);

        var previous = _slotActionId;
        _slotActionId = ReadSlotActionId(slot);
        try
        {
            return original(self, slot);
        }
        finally
        {
            _slotActionId = previous;
        }
    }

    private byte ExecuteSlotById(RaptureHotbarModule* self, uint barId, uint slotId)
    {
        var hook = Volatile.Read(ref _executeSlotById);
        if (hook is null)
            return 0;
        var original = hook.Original;
        if (Volatile.Read(ref _capture) is null || !framework.IsInFrameworkUpdateThread)
            return original(self, barId, slotId);

        var previous = _slotActionId;
        var slot = self != null ? self->GetSlotById(barId, slotId) : null;
        _slotActionId = ReadSlotActionId(slot);
        try
        {
            return original(self, barId, slotId);
        }
        finally
        {
            _slotActionId = previous;
        }
    }

    private static uint ReadSlotActionId(RaptureHotbarModule.HotbarSlot* slot)
    {
        if (slot == null)
            return 0;
        Span<RaptureHotbarModule.HotbarSlot> copy = stackalloc RaptureHotbarModule.HotbarSlot[1];
        return NativeCaptureMemory.TryCopy(slot, copy)
            && copy[0].CommandType == RaptureHotbarModule.HotbarSlotType.Action
            ? copy[0].CommandId
            : 0;
    }

    /// <summary>
    /// 判定一次原生 <c>ActionManager.UseAction</c> 调用是否属于可拦截的手动输入：
    /// 严格排除宿主内部提交、游戏原生队列回放（<c>UseActionMode.Queue</c>）及非普通技能路径，
    /// 优先使用热栏槽位原始 ID，在点击/宏/十字栏兜底路径下安全回退为 <paramref name="actionId"/>。
    /// </summary>
    internal static bool ShouldInterceptUseAction(
        ActionType type,
        ActionManager.UseActionMode mode,
        uint comboRouteId,
        uint extraParam,
        uint actionId,
        bool isFrameworkThread,
        bool isInternalDispatch,
        uint slotActionId,
        out uint baseActionId)
    {
        baseActionId = 0;
        if (type != ActionType.Action
            || mode != ActionManager.UseActionMode.None
            || comboRouteId != 0
            || extraParam != 0
            || actionId == 0
            || !isFrameworkThread
            || isInternalDispatch)
        {
            return false;
        }

        baseActionId = slotActionId != 0 ? slotActionId : actionId;
        return true;
    }

    internal bool IsInternalActionDispatchActive => actions is MemApiAction { IsInternalDispatchActive: true };

    private bool UseAction(ActionManager* self, ActionType type, uint actionId, ulong targetId, uint extraParam,
        ActionManager.UseActionMode mode, uint comboRouteId, bool* outAreaTargeted)
    {
        var hook = Volatile.Read(ref _useAction);
        if (hook is null)
            return false;
        var original = hook.Original;
        if (ShouldInterceptUseAction(
                type,
                mode,
                comboRouteId,
                extraParam,
                actionId,
                framework.IsInFrameworkUpdateThread,
                IsInternalActionDispatchActive,
                _slotActionId,
                out var baseActionId))
        {
            try
            {
                if (Volatile.Read(ref _capture) is { } capture
                    && TryReadPress(self, baseActionId, actionId, targetId, out var press)
                    && capture(press))
                {
                    if (outAreaTargeted != null)
                        *outAreaTargeted = false;
                    return false;
                }
            }
            catch (Exception exception)
            {
                CoreLogger.Warning($"Manual action interception failed: {exception.Message}");
            }
        }
        return original(self, type, actionId, targetId, extraParam, mode, comboRouteId, outAreaTargeted);
    }

    private bool TryReadPress(ActionManager* manager, uint baseActionId, uint actionId, ulong targetId, out ManualActionPress press)
    {
        press = default;
        if (manager == null || !clientState.IsLoggedIn || auras.IsBetweenAreas()
            || auras.IsPlayerOccupied() || !auras.IsInCombat()
            || duty.IsPvP() || objects.LocalPlayer is not { IsDead: false } player)
            return false;

        var actual = manager->GetAdjustedActionId(baseActionId);
        if (baseActionId != actionId && actual != actionId)
            return false;
        // ActionCategory 2/3/4 分别为魔法、战技、能力。
        if (data.GetExcelSheet<ActionSheet>() is not { } sheet || !sheet.TryGetRow(actual, out var row)
            || row.TargetArea || row.ActionCategory.RowId is not (2 or 3 or 4)
            || !(actions.GetCooldownMs(actual) is >= 0 and <= ManualActionPress.LifetimeMs))
            return false;

        var target = FindTarget(targetId, player, row, actual);
        if (target is null || target.EntityId is 0 or (uint)NoTarget
            || manager->GetActionStatus(ActionType.Action, actual, target.EntityId,
                checkRecastActive: false, checkCastingActive: false) != 0)
            return false;

        var jobId = (JobId)player.ClassJob.RowId;
        if (!Enum.IsDefined(jobId))
            return false;

        var isGcd = manager->GetRecastGroup((int)ActionType.Action, actual) == GcdRecastGroup
            || manager->GetAdditionalRecastGroup(ActionType.Action, actual) == GcdRecastGroup;
        press = new(baseActionId, actual, isGcd,
            ResolvedActionTarget.ForObjectId(target.EntityId) with { FrozenDataId = target.BaseId },
            player.EntityId, clientState.TerritoryType, jobId, clock.ElapsedMs);
        return true;
    }

    /// <summary>
    /// 按游戏原生目标解析语义选择手动按键目标：保留有效队友/敌对硬目标与手柄软目标；
    /// 当动作允许以自身为目标（如治疗单奶）且传入目标不可用（例如选中 Boss）时，回退至玩家自身。
    /// </summary>
    internal static TTarget? ResolveManualTarget<TTarget>(
        ulong targetId,
        TTarget player,
        bool canTargetSelf,
        bool canTargetOther,
        Func<ulong, TTarget?> lookupTarget,
        Func<TTarget, bool> canUseOnTarget)
        where TTarget : class
    {
        if (canTargetSelf && (targetId is 0 or NoTarget || !canTargetOther))
            return player;
        var target = lookupTarget(targetId);
        if (target is not null && canUseOnTarget(target))
            return target;
        return canTargetSelf && canUseOnTarget(player) ? player : null;
    }

    private IGameObject? FindTarget(ulong id, IPlayerCharacter player, ActionSheet row, uint actual)
    {
        var canTargetOther = row.CanTargetHostile || row.CanTargetParty || row.CanTargetAlly
            || row.CanTargetAlliance || row.CanTargetOwnPet || row.CanTargetPartyPet;
        return ResolveManualTarget<IGameObject>(
            id,
            player,
            row.CanTargetSelf,
            canTargetOther,
            targetId => objects.SearchById(targetId)
                ?? (targetId is > 0 and < NoTarget ? objects.SearchByEntityId((uint)targetId) : null),
            candidate => candidate is { IsTargetable: true, Address: not 0 }
                && ActionManager.CanUseActionOnTarget(actual, (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)candidate.Address));
    }
}
