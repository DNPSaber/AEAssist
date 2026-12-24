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

        var playerDead = frames.PlayerDead;
        var id = ActualActionId(selection.BaseActionId);
        var raw = actions.GetCooldownMs(id);
        var gcd = actions.GetRemainingGCDMs();
        var cooldown = RotationOverlayRenderer.NormalizeRemainingCooldownMs(raw, gcd);
        var next = actions.GetNextChargeMs(id);
        var display = float.IsFinite(next) && next > 0
            ? RotationOverlayRenderer.NormalizeRemainingCooldownMs(next, gcd) : cooldown;
        var unlocked = actions.IsUnlocked(id);
        var level = actions.IsLevelEnough(id);
        var resource = unlocked && actions.IsResourceSufficient(id);

        var exists = frames.TryGetPartySlot(slot, out var member) && slot >= TankSupportBarSettings.FirstSlot;
        var dead = exists && member.IsDead;
        var targetable = exists && member.Targetable;
        var range = actions.GetActionRange(id);
        var outOfRange = exists && range > 0 && frames.PlayerPosition is { } player &&
            member.PositionYalms is { } target &&
            IsOutOfRange(player, target, range + frames.PlayerHitboxRadius + member.HitboxRadiusYalms);

        var reason = playerDead ? TankSupportUnavailableReason.PlayerDead
            : !exists ? TankSupportUnavailableReason.EmptySlot
            : dead ? TankSupportUnavailableReason.Dead
            : !targetable ? TankSupportUnavailableReason.Untargetable
            : outOfRange ? TankSupportUnavailableReason.OutOfRange
            : !unlocked ? TankSupportUnavailableReason.NotUnlocked
            : !level ? TankSupportUnavailableReason.LevelTooLow
            : !resource ? TankSupportUnavailableReason.NotEnoughResource
            : !HasSession ? TankSupportUnavailableReason.NoSession
            : !HostAllowsDispatch ? TankSupportUnavailableReason.HostNotRunning
            : TankSupportUnavailableReason.None;

        return new(slot, exists, dead, outOfRange, unlocked, level, resource,
            selection.BaseActionId, id, selection.Mode, cooldown, next, actions.CurrentCharges(id),
            Math.Max(1, (int)actions.MaxCharges(id)), display, RotationOverlayRenderer.IsCoolingDown(cooldown),
            reason == TankSupportUnavailableReason.None, reason, targetable, playerDead);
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
