using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace AEAssist4.Framework.MemApi;

// 战斗/区域状态 MemApi 适配器。
[Service(typeof(IMemApiAura))]
internal sealed unsafe class MemApiAura : IMemApiAura
{
    private readonly ICondition _condition;
    private readonly IObjectTable? _objectTable;

    public MemApiAura(ICondition condition, IObjectTable? objectTable = null)
    {
        _condition = condition;
        _objectTable = objectTable;
    }

    public bool HasActionReplacingTransformation()
    {
        var player = _objectTable?.LocalPlayer;
        if (player is null)
            return false;

        foreach (var status in player.StatusList)
        {
            if (TransformationStatusCatalog.IsTransformationStatus(status.StatusId))
                return true;
        }
        return false;
    }

    public bool IsInCombat() =>
        _condition[ConditionFlag.InCombat];

    public bool IsBetweenAreas() =>
        NativeReadinessGuard.IsBetweenAreas(_condition);

    // 这些状态里游戏不接受动作请求，或者会接受请求之后再做一件我们不想要的事（骑乘时用动作**会下坐骑**）。
    // `IsTargetable` 不在这一组：它不是 condition flag，由 `MemApiCombat.IsTargetable` 单独回答。
    //
    // 两个"读图"变体都认：IsBetweenAreas() 委托 NativeReadinessGuard.IsBetweenAreas 统一覆盖
    // BetweenAreas 与 BetweenAreas51——只认一个就会漏掉一半读图状态。
    public bool IsPlayerOccupied() =>
        _condition[ConditionFlag.OccupiedInQuestEvent]
        || _condition[ConditionFlag.OccupiedInCutSceneEvent]
        || _condition[ConditionFlag.Occupied33]
        || _condition[ConditionFlag.Occupied38]
        || _condition[ConditionFlag.Mounted]
        || _condition[ConditionFlag.RolePlaying]
        || _condition[ConditionFlag.InFlight]
        || _condition[ConditionFlag.Diving]
        || _condition[ConditionFlag.Swimming]
        || _condition[ConditionFlag.Unconscious]
        || _condition[ConditionFlag.InThisState89]
        || _condition[ConditionFlag.MeldingMateria]
        || _condition[ConditionFlag.BetweenAreas51];

    public bool IsInQuestEventOrCutscene()
    {
        if (_condition[ConditionFlag.OccupiedInQuestEvent]
            || _condition[ConditionFlag.OccupiedInCutSceneEvent]
            || _condition[ConditionFlag.WatchingCutscene]
            || _condition[ConditionFlag.WatchingCutscene78])
            return true;
        // Plain NPC dialogue sets none of these flags; the Talk addon is the visible signal.
        // Offline simulator runs this real adapter: Instance() throws off-process (MemApi AGENTS.md).
        try
        {
            var manager = RaptureAtkUnitManager.Instance();
            var talk = manager == null ? null : manager->GetAddonByName("Talk");
            return talk != null && talk->IsVisible;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public PlayerLocomotionFlags ReadLocomotionFlags()
    {
        var flags = PlayerLocomotionFlags.None;
        var normalJump = _condition[ConditionFlag.Jumping];
        var specialJump = _condition[ConditionFlag.Jumping61];
        if (normalJump)
            flags |= PlayerLocomotionFlags.IsNormalJumping | PlayerLocomotionFlags.IsJumping;
        if (specialJump)
        {
            flags |= PlayerLocomotionFlags.IsSpecialJumping;
            if (normalJump)
                flags |= PlayerLocomotionFlags.IsForcedAirborne;
        }
        if (NativeReadinessGuard.IsBetweenAreas(_condition))
            flags |= PlayerLocomotionFlags.IsBetweenAreas;
        if (IsPlayerOccupied())
            flags |= PlayerLocomotionFlags.IsOccupied;
        return flags;
    }
}
