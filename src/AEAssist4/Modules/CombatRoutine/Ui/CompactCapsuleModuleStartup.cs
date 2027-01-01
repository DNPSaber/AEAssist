using AEAssist4.Framework.Modules;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.CombatRoutine;

/// <summary>Share the bounded HUD snapshot between the combat pipeline and the overlay.</summary>
[Module]
internal sealed class CompactCapsuleModuleStartup : IModuleStartup
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<ICombatFrameConsumer>(static sp => sp.GetRequiredService<CompactCapsuleFrameState>());
    }
}
