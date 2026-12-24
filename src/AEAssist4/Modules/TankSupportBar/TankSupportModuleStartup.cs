using AEAssist4.Framework.Modules;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.TankSupportBar;

/// <summary>将支援栏读取的同一份快照注册为战斗帧消费者。</summary>
[Module]
internal sealed class TankSupportModuleStartup : IModuleStartup
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<ICombatFrameConsumer>(static sp => sp.GetRequiredService<TankSupportFrameState>());
    }
}
