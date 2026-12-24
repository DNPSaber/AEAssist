using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AEAssist4.Movement;

/// <summary>
/// DI registration entry for the unified movement arbitration layer.
/// Pure passive singletons: zero background threads and zero disk IO on startup.
/// </summary>
[Module]
internal sealed class MovementModuleStartup : IModuleStartup
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton<RollingWalkablePatch>();
        services.TryAddSingleton<MacroNavexController>();
        services.TryAddSingleton(static sp => new RollingPatchSampler(
            sp.GetRequiredService<IMemApiNavigation>(),
            sp.GetRequiredService<RollingWalkablePatch>()));
        services.TryAddSingleton<CombatPositioningGoalChannel>();
        services.TryAddSingleton<CombatPositioningController>();
        services.AddSingleton<ICombatFrameConsumer>(static sp => sp.GetRequiredService<CombatPositioningController>());
        services.TryAddSingleton<ICombatPositioningSource>(static sp => sp.GetRequiredService<CombatPositioningController>());
        services.TryAddSingleton<MovementArbiter>();
    }
}
