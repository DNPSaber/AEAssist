using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using AEAssist4.Movement;

namespace AEAssist4.CombatRoutine;

// 管理绑定到当前战斗会话的移动承诺、位移租约与身位计划通道。
[Service]
public sealed class CombatCollaborationHub(
    IWorldHintsProvider? worldHintsProvider = null,
    IEnumerable<ICombatFrameConsumer>? frameConsumers = null,
    IEnumerable<IPreTargetFrameConsumer>? preTargetFrameConsumers = null,
    IncomingDamageForecastTracker? damageForecast = null,
    ICasterMoveCommitmentChannel? moveCommitment = null,
    IMicroMovementSource? microMovement = null,
    MovementArbiter? movementArbiter = null,
    MechanicsActuationCoordinator? mechanicsActuation = null,
    MeleePositionalSnapshotChannel? positionalChannel = null,
    IMobilityLeaseChannel? mobilityLeaseChannel = null,
    IMeleePositionalPlanChannel? positionalPlanChannel = null,
    IOutlookCastPreviewChannel? outlookPreview = null)
{
    internal IWorldHintsProvider? WorldHints { get; } = worldHintsProvider;
    internal IPreTargetFrameConsumer[] PreTargetConsumers { get; } = preTargetFrameConsumers?.ToArray() ?? [];
    internal ICombatFrameConsumer[] FrameConsumers { get; } = frameConsumers?.ToArray() ?? [];
    internal IncomingDamageForecastTracker? DamageForecast { get; } = damageForecast;
    internal ICasterMoveCommitmentChannel? MoveCommitment { get; } = moveCommitment;
    internal IMicroMovementSource? MicroMovement { get; } = microMovement;
    internal MovementArbiter? MovementArbiter { get; } = movementArbiter;
    internal MechanicsActuationCoordinator? Actuation { get; } = mechanicsActuation;
    internal MeleePositionalSnapshotChannel? Positionals { get; } = positionalChannel;
    internal IMobilityLeaseChannel? MobilityLease { get; } = mobilityLeaseChannel;
    internal IMeleePositionalPlanChannel? PositionalPlan { get; } = positionalPlanChannel;
    internal IOutlookCastPreviewChannel? Outlook { get; } = outlookPreview;

    internal void ClearCommitments()
    {
        MoveCommitment?.Clear();
        PositionalPlan?.Clear();
        MobilityLease?.ClearAcrLease();
        Outlook?.Clear();
    }
}
