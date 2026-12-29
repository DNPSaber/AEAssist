using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4;

// Dalamud 标准插件路径下 IDalamudHost 的实现；IUiBuilder 由插件接口派生，其余 22 项服务由 Plugin 构造注入。
internal sealed class DalamudServiceHost : IDalamudHost
{
    public IDalamudPluginInterface PluginInterface { get; }
    public IUiBuilder UiBuilder { get; }
    public ICommandManager CommandManager { get; }
    public IFramework Framework { get; }
    public IClientState ClientState { get; }
    public IPlayerState PlayerState { get; }
    public IDataManager DataManager { get; }
    public ITextureProvider TextureProvider { get; }
    public IPluginLog Log { get; }
    public IObjectTable ObjectTable { get; }
    public IPartyList PartyList { get; }
    public ITargetManager TargetManager { get; }
    public ICondition Condition { get; }
    public IJobGauges JobGauges { get; }
    public IChatGui ChatGui { get; }
    public IToastGui ToastGui { get; }
    public IBuddyList BuddyList { get; }
    public IKeyState KeyState { get; }
    public IGameInteropProvider GameInteropProvider { get; }
    public IDutyState DutyState { get; }
    public IDtrBar DtrBar { get; }
    public IGameConfig GameConfig { get; }
    public ISigScanner SigScanner { get; }

    public DalamudServiceHost(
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
        PluginInterface = pluginInterface;
        UiBuilder = pluginInterface.UiBuilder;
        CommandManager = commandManager;
        Framework = framework;
        ClientState = clientState;
        PlayerState = playerState;
        DataManager = dataManager;
        TextureProvider = textureProvider;
        Log = log;
        ObjectTable = objectTable;
        PartyList = partyList;
        TargetManager = targetManager;
        Condition = condition;
        JobGauges = jobGauges;
        ChatGui = chatGui;
        ToastGui = toastGui;
        BuddyList = buddyList;
        KeyState = keyState;
        GameInteropProvider = gameInteropProvider;
        DutyState = dutyState;
        DtrBar = dtrBar;
        GameConfig = gameConfig;
        SigScanner = sigScanner;
    }
}
