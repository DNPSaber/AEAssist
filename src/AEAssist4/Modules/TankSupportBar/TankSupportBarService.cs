using System;
using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.TankSupportBar;

/// <summary>管理支援模式，查询实际技能状态并通过当前会话提交基础技能。</summary>
[Service]
public sealed class TankSupportBarService(
    TankSupportFrameState frames,
    IMemApiAction actions,
    IMemApiData? data,
    IBindingDispatcher dispatcher,
    IRotationUiService ui,
    ICombatRoutineService combatRoutine,
    Configuration configuration,
    IClock clock)
{
    private const long ActivationFeedbackMs = 350;
    private readonly long[] _activatedUntil = new long[TankSupportBarSettings.SlotCount];
    private long? _coverRevision;

    public bool CanSwitchCover => frames.PlayerJob == JobId.Paladin;

    public TankSupportMode Mode => CanSwitchCover && _coverRevision == frames.JobRevision
        ? TankSupportMode.Cover : TankSupportMode.Primary;

    public void SetMode(TankSupportMode mode) =>
        _coverRevision = mode == TankSupportMode.Cover && CanSwitchCover ? frames.JobRevision : null;

    public TankSupportActionSelection? CurrentSelection =>
        frames.PlayerJob is { } job && TankSupportActions.TryResolve(job, Mode, out var selection)
            ? selection : null;

    public bool IsBarActive => configuration.TankSupportBar.Enabled &&
        frames.PlayerJob is { } job && TankSupportActions.IsTank(job) &&
        !configuration.ShouldDisableInPvp(combatRoutine.IsPvpArea);

    public bool HasSession => ui.Current is not null;

    public bool HostAllowsDispatch => combatRoutine.IsEnabled && !combatRoutine.IsPaused && !combatRoutine.IsStopped;

    public bool IsSlotActive(byte slot)
    {
        var index = slot - TankSupportBarSettings.FirstSlot;
        return index >= 0 && index < _activatedUntil.Length && clock.ElapsedMs < _activatedUntil[index];
    }

    public TankSupportSlotState GetSlotState(byte slot)
    {
        if (CurrentSelection is not { } selection)
            return default(TankSupportSlotState) with { Slot = slot, Reason = TankSupportUnavailableReason.NotTank };

        var snapshot = CaptureActionSnapshot(selection);
        return GetSlotState(slot, in snapshot);
    }

    /// <summary>单帧只采样一次当前支援技能的原生状态（复唱/充能/解锁/等级/资源/射程），供 7 个小队槽位共用。</summary>
    public TankSupportActionSnapshot CaptureActionSnapshot(TankSupportActionSelection selection)
    {
        var sampled = actions.SampleHotkeyUiState(
            selection.BaseActionId,
            checkActionChange: true,
            includeConditionChecks: true,
            targetSelfForConditions: false);
        var actualId = sampled.ActualActionId != 0 ? sampled.ActualActionId : selection.BaseActionId;
        var gcd = actions.GetRemainingGCDMs();
        var cooldown = RotationOverlayRenderer.NormalizeRemainingCooldownMs(sampled.CooldownMs, gcd);
        var display = float.IsFinite(sampled.NextChargeMs) && sampled.NextChargeMs > 0
            ? RotationOverlayRenderer.NormalizeRemainingCooldownMs(sampled.NextChargeMs, gcd) : cooldown;
        var range = actions.GetActionRange(actualId);
        return new TankSupportActionSnapshot(
            selection.BaseActionId,
            actualId,
            selection.Mode,
            cooldown,
            sampled.NextChargeMs,
            display,
            RotationOverlayRenderer.IsCoolingDown(cooldown),
            sampled.CurrentCharges,
            Math.Max(1, sampled.MaxCharges),
            sampled.IsUnlocked,
            sampled.IsLevelEnough,
            sampled.IsResourceSufficient,
            range,
            frames.PlayerDead,
            HasSession,
            HostAllowsDispatch);
    }

    /// <summary>使用已采样的技能快照计算单个小队槽位的支援状态（避免 7 次重复原生查询）。</summary>
    public TankSupportSlotState GetSlotState(byte slot, in TankSupportActionSnapshot snapshot)
    {
        var exists = frames.TryGetPartySlot(slot, out var member) && slot >= TankSupportBarSettings.FirstSlot;
        var dead = exists && member.IsDead;
        var targetable = exists && member.Targetable;
        var outOfRange = exists && snapshot.Range > 0 && frames.PlayerPosition is { } player &&
            member.PositionYalms is { } target &&
            IsOutOfRange(player, target, snapshot.Range + frames.PlayerHitboxRadius + member.HitboxRadiusYalms);

        var reason = snapshot.PlayerDead ? TankSupportUnavailableReason.PlayerDead
            : !exists ? TankSupportUnavailableReason.EmptySlot
            : dead ? TankSupportUnavailableReason.Dead
            : !targetable ? TankSupportUnavailableReason.Untargetable
            : outOfRange ? TankSupportUnavailableReason.OutOfRange
            : !snapshot.Unlocked ? TankSupportUnavailableReason.NotUnlocked
            : !snapshot.LevelEnough ? TankSupportUnavailableReason.LevelTooLow
            : !snapshot.ResourceSufficient ? TankSupportUnavailableReason.NotEnoughResource
            : !snapshot.HasSession ? TankSupportUnavailableReason.NoSession
            : !snapshot.HostAllowsDispatch ? TankSupportUnavailableReason.HostNotRunning
            : TankSupportUnavailableReason.None;

        return new(slot, exists, dead, outOfRange, snapshot.Unlocked, snapshot.LevelEnough, snapshot.ResourceSufficient,
            snapshot.BaseActionId, snapshot.ActionId, snapshot.Mode, snapshot.CooldownMs, snapshot.NextChargeMs,
            snapshot.Charges, snapshot.MaxCharges, snapshot.DisplayCooldownMs, snapshot.CoolingDown,
            reason == TankSupportUnavailableReason.None, reason, targetable, snapshot.PlayerDead);
    }

    public bool TryActivate(byte slot)
    {
        if (!IsBarActive)
            return false;

        var state = GetSlotState(slot);
        var session = ui.Current;
        if (!state.CanActivate || session is null || RotationOverlayRenderer.IsClickBlockedByCooldown(state.CooldownMs))
            return false;

        var hotkey = new CustomHotkeyDefinition($"tank_support.slot.{slot}", state.BaseActionId,
            data?.GetActionName(state.ActionId) ?? string.Empty, CustomHotkeyTargetKind.PartySlot, slot, CombatOnly: false);
        var accepted = dispatcher.Dispatch(hotkey, session.SessionKey).Accepted;
        if (accepted)
        {
            _activatedUntil[slot - TankSupportBarSettings.FirstSlot] = clock.ElapsedMs + ActivationFeedbackMs;
            if (state.Mode == TankSupportMode.Cover)
                SetMode(TankSupportMode.Primary);
        }
        return accepted;
    }

    public string ResolveActionName(TankSupportMode mode)
    {
        var id = ResolveActionId(mode);
        if (id == 0)
            return string.Empty;
        var name = data?.GetActionName(id);
        return string.IsNullOrWhiteSpace(name) ? $"#{id}" : name;
    }

    public uint ResolveActionId(TankSupportMode mode)
    {
        if (frames.PlayerJob is not { } job || !TankSupportActions.TryResolve(job, mode, out var selection))
            return 0;

        return ActualActionId(selection.BaseActionId);
    }

    private uint ActualActionId(uint baseId)
    {
        var changed = actions.CheckActionChange(baseId);
        return changed == 0 ? baseId : changed;
    }

    private static bool IsOutOfRange(Vector3 player, Vector3 target, float maxDistance)
    {
        var distance = Vector3.Distance(player, target);
        return !float.IsFinite(distance) || distance > maxDistance;
    }
}

/// <summary>单个支援技能的每帧共享快照（供 7 个小队槽位复用，零堆分配）。</summary>
public readonly record struct TankSupportActionSnapshot(
    uint BaseActionId,
    uint ActionId,
    TankSupportMode Mode,
    float CooldownMs,
    float NextChargeMs,
    float DisplayCooldownMs,
    bool CoolingDown,
    uint Charges,
    int MaxCharges,
    bool Unlocked,
    bool LevelEnough,
    bool ResourceSufficient,
    float Range,
    bool PlayerDead,
    bool HasSession,
    bool HostAllowsDispatch);
