using AEAssist4;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4.Simulator.Mocks;

// 把所有 Mock 服务组装成 IDalamudHost，并在释放时一并清理自动分配的临时配置目录。
//
// 世界由宿主建好再传进来：它同时是模拟器的时基与帧来源，得和 `SimulatorWindow` 在覆盖回调里
// 注册的那些替身是同一个实例——这里自己 new 一个就变成两份状态了。
public class MockDalamudHost : IDalamudHost, IDisposable
{
    private readonly MockPluginInterface _mockPluginInterface;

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
    public IGameInteropProvider GameInteropProvider { get; } = new MockGameInteropProvider();
    public IDutyState DutyState { get; }
    public IDtrBar DtrBar { get; } = new MockDtrBar();
    public IGameConfig GameConfig => MockGameConfig.Service;
    public MockGameConfig MockGameConfig { get; } = new();
    public ISigScanner SigScanner => MockSigScanner.Service;
    public MockSigScanner MockSigScanner { get; } = new();

    public MockFramework MockFramework { get; }
    public MockUiBuilder MockUiBuilder { get; }
    // 键盘同样以具体类型暴露：热键那条路要"按一个键"才测得出，而按键只有一个合法来源
    // ——容器里注册的必须是这一个，模拟器与测试驱动的也必须是这一个（另造一个就是第二份键盘）。
    public MockKeyState MockKeyState { get; }
    /// <summary>模拟条件服务具体类型，供测试覆写跳跃/读图/占用标志或与跳板飞行联动。</summary>
    public MockCondition MockCondition { get; }

    public MockDalamudHost(
        SimulatedCombatWorld world,
        string? configDirectory = null,
        string uiLanguage = "en",
        bool isolateRuntimeDirectory = true)
    {
        MockUiBuilder = new MockUiBuilder();
        MockFramework = new MockFramework(world.Clock);
        MockKeyState = new MockKeyState();
        MockCondition = new MockCondition(world);

        UiBuilder = MockUiBuilder;
        _mockPluginInterface = new MockPluginInterface(MockUiBuilder, configDirectory, uiLanguage, isolateRuntimeDirectory, ownedByHost: true);
        PluginInterface = _mockPluginInterface;
        CommandManager = new MockCommandManager();
        Framework = MockFramework;
        ClientState = new MockClientState(world);
        PlayerState = new MockPlayerState(world);
        DataManager = new MockDataManager();
        TextureProvider = new MockTextureProvider();
        Log = new MockPluginLog();
        ObjectTable = new MockObjectTable(world);
        PartyList = new MockPartyList(world);
        TargetManager = new MockTargetManager(world);
        Condition = MockCondition;
        DutyState = new MockDutyState(world);
        JobGauges = new MockJobGauges();
        ChatGui = new MockChatGui();
        ToastGui = new MockToastGui();
        BuddyList = new MockBuddyList();
        KeyState = MockKeyState;
    }

    ~MockDalamudHost() => _mockPluginInterface.DisposeFromHost();

    public void Dispose()
    {
        _mockPluginInterface.DisposeFromHost();
        GC.SuppressFinalize(this);
    }
}
