using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace AEAssist4.Framework.MemApi;

/// <summary>Reads the local player's movement restrictions before automated control.</summary>
internal sealed class MovementControlLock(IDataManager? dataManager, ICondition? condition)
{
    private ExcelSheet<Status>? _statuses;

    public bool IsLocked(IPlayerCharacter? player)
    {
        if (condition is null || condition[ConditionFlag.BeingMoved] || condition[ConditionFlag.Unconscious]
            || player is null || player.IsDead || !NativeBattleStatuses.TryRead(player.Address, out var manager))
            return true;

        _statuses ??= dataManager?.GameData?.GetExcelSheet<Status>();
        if (_statuses is null)
            return true;

        // Permanent effects can have zero remaining time. Action locks alone allow walking.
        foreach (ref readonly var effect in manager.Status)
        {
            if (effect.StatusId != 0 && (!_statuses.TryGetRow(effect.StatusId, out var row)
                || row.LockMovement || row.LockControl))
                return true;
        }
        return false;
    }
}
