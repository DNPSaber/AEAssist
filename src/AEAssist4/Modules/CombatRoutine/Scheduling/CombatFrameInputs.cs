using AEAssist4.Config;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.TargetSelector;

namespace AEAssist4.CombatRoutine;

// 聚合帧快照采集、选敌与观察者依赖，与调度器共享同一套拒绝记录。
[Service]
public sealed class CombatFrameInputs(
    ICombatFrameSnapshotSource source,
    IWorldProbe probe,
    TargetOutlineController targetOutlineController,
    ICombatFrameTargetSelector? targetSelector = null,
    IMemApiCombatEventCapture? eventCapture = null,
    IMemApiWorldProjection? worldProjection = null,
    OnlineDataCenter? onlineData = null,
    EnemyAoeRecorder? aoeRecorder = null,
    IMemApiDamageVfx? damageVfx = null)
{
    internal ICombatFrameSnapshotSource Source { get; } = source;
    internal IWorldProbe Probe { get; } = probe;
    internal TargetOutlineController TargetOutlineController { get; } = targetOutlineController;
    internal ICombatFrameTargetSelector? TargetSelector { get; } = targetSelector;
    internal IMemApiCombatEventCapture? EventCapture { get; } = eventCapture;
    internal IMemApiWorldProjection? WorldProjection { get; } = worldProjection;
    internal OnlineDataCenter? OnlineData { get; } = onlineData;
    internal EnemyAoeRecorder? AoeRecorder { get; } = aoeRecorder;

    internal DamageMarkerTracker? CreateDamageMarkers()
        => OnlineData is not null && damageVfx is not null ? new(damageVfx, OnlineData.ClassifyDamageVfx) : null;

    internal CombatFramePublisher CreatePublisher(Configuration configuration, TargetRejectionMemory rejections,
        Func<IReadOnlySet<uint>?> invincibleStatus)
        => new(Source, new TargetMemory(), rejections: rejections, settings: configuration.CombatRoutine)
        {
            InvincibleStatus = invincibleStatus
        };
}
