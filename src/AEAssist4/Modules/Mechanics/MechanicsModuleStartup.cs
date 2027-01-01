using AEAssist4.CombatRoutine;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Movement;
using AEAssist4.TargetSelector;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AEAssist4.Mechanics;

/// <summary>
/// DI startup registration for the Mechanics module.
/// Strictly lazy: factory lambdas perform zero disk IO, zero JSON parsing, and spawn zero threads.
/// </summary>
[Module]
internal sealed class MechanicsModuleStartup : IModuleStartup
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton<PartyPositionResolver>();
        services.TryAddSingleton<AutoHazardSensor>();
        services.TryAddSingleton<MechanicsUnplannedHitTracker>();
        services.TryAddSingleton<DynamicFloorGrid>();
        services.TryAddSingleton(static sp => new DynamicFloorSampler(
            sp.GetService<IMemApiCollision>(),
            sp.GetRequiredService<DynamicFloorGrid>(),
            sp.GetService<IComputeClock>()));
        services.TryAddSingleton<ArenaPhysicsValidator>();
        services.TryAddSingleton<RuntimeDeathwallLearner>();
        services.TryAddSingleton<IComputeClock>(static sp =>
            new FrameworkComputeClockBridge(sp.GetRequiredService<AEAssist4.Framework.Services.IComputeClock>()));
        services.TryAddSingleton(static sp => new EncounterHost(
            sp.GetRequiredService<Configuration>(),
            sp.GetRequiredService<PartyPositionResolver>(),
            sp.GetService<RuntimePathLayout>(),
            sp.GetService<IComputeClock>(),
            scriptCacheDirectoryOverride: null,
            sp.GetService<FrameworkDispatcher>(),
            sp.GetService<IContentPackRuntime>()));
        services.TryAddSingleton(static sp => new MechanicsSolveDispatcher(
            sp.GetRequiredService<Configuration>(),
            sp.GetRequiredService<IComputeClock>()));
        services.TryAddSingleton(static sp => new MechanicsPluginConflictGuard(
            sp.GetRequiredService<Dalamud.Plugin.IDalamudPluginInterface>(),
            sp.GetService<AEAssist4.Framework.Services.IClock>()));
        services.TryAddSingleton<MechanicsActuationCoordinator>();
        services.TryAddSingleton<EncounterPerceptionPipeline>();
        services.AddSingleton<IPreTargetFrameConsumer>(static sp => sp.GetRequiredService<EncounterPerceptionPipeline>());
        services.TryAddSingleton<IMechanicPriorityTargetSource>(static sp => sp.GetRequiredService<EncounterPerceptionPipeline>());
        services.TryAddSingleton<CombatObjectiveBuilder>();
        services.TryAddSingleton<TacticalPlannerRuntime>();
        services.TryAddSingleton<TacticalActuationBridge>();
        services.TryAddSingleton<MechanicsCoordinator>();
        services.AddSingleton<ICombatFrameConsumer>(static sp => sp.GetRequiredService<MechanicsCoordinator>());
        services.TryAddSingleton<IMicroMovementSource>(static sp => sp.GetRequiredService<MechanicsCoordinator>());
        services.TryAddSingleton<IMechanicsRadarStateSource>(static sp => sp.GetRequiredService<MechanicsCoordinator>());

        services.TryAddSingleton<IMechanicsControlService>(static sp => sp.GetRequiredService<MechanicsControlService>());
        services.TryAddSingleton(static sp => new MechanicsIpcProvider(
            sp.GetRequiredService<Dalamud.Plugin.IDalamudPluginInterface>(),
            sp.GetRequiredService<Configuration>(),
            sp.GetRequiredService<MechanicsCoordinator>(),
            sp.GetService<MovementArbiter>(),
            sp.GetService<MechanicsPluginConflictGuard>(),
            sp.GetRequiredService<MechanicsControlService>()));

        services.TryAddSingleton<MechanicsModule>();
        services.AddSingleton<IModule>(static sp => sp.GetRequiredService<MechanicsModule>());
    }

    /// <summary>将宿主计算预算时钟桥接到 <see cref="IComputeClock"/>，确保宿主、模拟器与测试共享同一时钟源。</summary>
    private sealed class FrameworkComputeClockBridge(AEAssist4.Framework.Services.IComputeClock inner) : IComputeClock
    {
        public long ElapsedMicroseconds => inner.ElapsedMicroseconds;
    }
}
