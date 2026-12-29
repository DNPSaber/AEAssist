using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4;

// Dalamud 标准插件入口：通过构造注入接收 22 项 Dalamud 服务（禁止 [PluginService]），直接初始化 Core 宿主并管理生命周期。
public sealed class Plugin : IDalamudPlugin
{
    private readonly IDisposable _coreEntry;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IFramework framework,
        IClientState clientState,
        IPlayerState playerState,
        IDataManager dataManager,
        ITextureProvider textureProvider,
        IPluginLog log,
        IObjectTable objectTable,
        IPartyList partyList,
        ITargetManager targetManager,
        ICondition condition,
        IJobGauges jobGauges,
        IChatGui chatGui,
        IToastGui toastGui,
        IBuddyList buddyList,
        IKeyState keyState,
        IGameInteropProvider gameInteropProvider,
        IDutyState dutyState,
        IDtrBar dtrBar,
        IGameConfig gameConfig,
        ISigScanner sigScanner)
    {
        _coreEntry = CoreEntry.Initialize(
            pluginInterface,
            commandManager,
            framework,
            clientState,
            playerState,
            dataManager,
            textureProvider,
            log,
            objectTable,
            partyList,
            targetManager,
            condition,
            jobGauges,
            chatGui,
            toastGui,
            buddyList,
            keyState,
            gameInteropProvider,
            dutyState,
            dtrBar,
            gameConfig,
            sigScanner);
    }

    public void Dispose()
    {
        _coreEntry.Dispose();
    }
}
