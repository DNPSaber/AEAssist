using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4.CombatRoutine.Tests;

// 为测试注入独立替身，同时复用生产环境的装配与服务生命周期。
public static class CombatRoutineTestHost
{
    public static CombatRoutineService Create(
        IMemApiAction actions,
        IMemApiAura auras,
        IMemApiClient client,
        ICombatFrameSnapshotSource source,
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        EncounterTimelineLoader timelineLoader,
        CombatTimelineService? timelineSnapshot,
        IWorldProbe probe,
        ICombatFrameTargetSelector? targetSelector = null,
        IMemApiTargetOutline? targetOutline = null,
        OnlineDataCenter? onlineData = null,
        EnemyAoeRecorder? aoeRecorder = null,
        IMemApiDamageVfx? damageVfx = null,
        IMemApiManualActions? manualActions = null,
        IMemApiData? data = null,
        FrameworkDispatcher? frameworkDispatcher = null,
        IClock? clock = null,
        RuntimePathLayout? pathLayout = null,
        TimelineSessionCoordinator? timelineCoordinator = null,
        TargetOutlineController? targetOutlineController = null,
        IMemApiDuty? duty = null,
        IDutyState? dutyState = null,
        IMemApiTarget? targets = null,
        IMemApiCombatEventCapture? eventCapture = null,
        IRotationUiService? rotationUi = null,
        IMemApiWorldProjection? worldProjection = null,
        IToastGui? toastGui = null,
        IMemApiCombat? combat = null,
        IWorldHintsProvider? worldHintsProvider = null,
        IEnumerable<ICombatFrameConsumer>? frameConsumers = null,
        IncomingDamageForecastTracker? damageForecast = null,
        ICasterMoveCommitmentChannel? moveCommitment = null,
        AEAssist4.Movement.IMicroMovementSource? microMovement = null,
        AEAssist4.Movement.MovementArbiter? movementArbiter = null,
        MechanicsActuationCoordinator? mechanicsActuation = null,
        IEnumerable<IPreTargetFrameConsumer>? preTargetFrameConsumers = null,
        MeleePositionalSnapshotChannel? positionalChannel = null,
        IMobilityLeaseChannel? mobilityLeaseChannel = null,
        IMeleePositionalPlanChannel? positionalPlanChannel = null,
        IMemApiStatus? statusApi = null,
        IOutlookCastPreviewChannel? outlookPreview = null,
        IMemApiMovement? movement = null)
    {
        var api = new CombatActionServices(actions, auras, client, data, manualActions, targets, statusApi, combat, movement, duty);
        var inputs = new CombatFrameInputs(source, probe,
            targetOutlineController ?? new TargetOutlineController(targetOutline),
            targetSelector, eventCapture, worldProjection, onlineData, aoeRecorder, damageVfx);
        var collaboration = new CombatCollaborationHub(worldHintsProvider, frameConsumers, preTargetFrameConsumers,
            damageForecast, moveCommitment, microMovement, movementArbiter, mechanicsActuation, positionalChannel,
            mobilityLeaseChannel, positionalPlanChannel, outlookPreview);
        var timeline = timelineCoordinator ?? new TimelineSessionCoordinator(timelineLoader, pluginInterface,
            timelineSnapshot, frameworkDispatcher, clock, pathLayout, configuration, targetSelector, toastGui);
        return new CombatRoutineService(api, inputs, collaboration, configuration, pluginInterface, timeline,
            timelineSnapshot, dutyState, rotationUi);
    }
}
