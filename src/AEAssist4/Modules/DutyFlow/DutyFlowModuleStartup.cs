using AEAssist4.CombatRoutine;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Movement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AEAssist4.DutyFlow;

/// <summary>
/// DI startup registration for the pure-JSON DutyFlow module.
/// Strictly lazy: zero JSON loading and zero background threads on startup.
/// </summary>
[Module]
internal sealed class DutyFlowModuleStartup : IModuleStartup
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton<DutyFlowCatalog>();
        services.TryAddSingleton<StuckWatchdog>();
        services.TryAddSingleton<DutyFlowScriptHost>();
        services.TryAddSingleton<IDutyFlowScriptResolver>(static sp => sp.GetRequiredService<DutyFlowScriptHost>());
        services.TryAddSingleton<IDutyFlowPort>(static sp =>
        {
            var config = sp.GetRequiredService<Configuration>();
            var targetSelector = sp.GetService<ICombatFrameTargetSelector>();
            var combatRoutine = sp.GetService<ICombatRoutineService>();
            return new HostDutyFlowPort(
                sp.GetRequiredService<IMemApiWorldInteraction>(),
                sp.GetRequiredService<IMemApiDutyControl>(),
                sp.GetRequiredService<IMemApiEventDialog>(),
                sp.GetRequiredService<IMemApiReturn>(),
                sp.GetService<DutyFlowTraceBuffer>(),
                sp.GetService<IClock>(),
                targetSelector is null ? null : targetSelector.SetExternalSuspendAutoTarget,
                combatRoutine is null ? null : combatRoutine.SetExternalCombatSuppressed,
                () => config.DutyFlow.MovementMode == DutyFlowMovementMode.SetPos);
        });
        services.TryAddSingleton<IDutyPrepPort, HostDutyPrepPort>();
        services.TryAddSingleton<IDutyCyclePort, HostDutyCyclePort>();
        services.TryAddSingleton<IDutyLoopPort, MemApiDutyLoop>();
        services.TryAddSingleton<DutyFlowEngine>();
        services.TryAddSingleton<PrepAndRecoveryPlanner>();
        services.TryAddSingleton<DutyCycleOrchestrator>();
        // DutyFlowService carries [Service] and implements IFrameworkUpdate; ServiceRegistrationGenerator registers both.

        services.TryAddSingleton<DutyFlowWorldSensor>();
        services.AddSingleton<ICombatFrameConsumer>(static sp => sp.GetRequiredService<DutyFlowWorldSensor>());
        services.TryAddSingleton<IMacroMovementSource>(static sp => sp.GetRequiredService<DutyFlowService>());
        services.TryAddSingleton<ICombatPositioningDutyContextSource>(static sp => sp.GetRequiredService<DutyFlowService>());

        services.TryAddSingleton<DutyFlowModule>();
        services.AddSingleton<IModule>(static sp => sp.GetRequiredService<DutyFlowModule>());
    }
}
