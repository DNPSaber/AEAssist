using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4;

// 宿主（Loader / Simulator）传入的原始 Dalamud 服务袋。
// Core 在此基础上构建 DI 容器（见 Framework/Di/），并派生 MemApi 封装层。
// 业务代码不直接使用此接口——通过 DI 构造注入单个 Dalamud 服务（IClientState / IFramework 等）。
public interface IDalamudHost
{
    IDalamudPluginInterface PluginInterface { get; }
    IUiBuilder UiBuilder { get; }
    ICommandManager CommandManager { get; }
    IFramework Framework { get; }
    IClientState ClientState { get; }
    IPlayerState PlayerState { get; }
    IDataManager DataManager { get; }
    ITextureProvider TextureProvider { get; }
    IPluginLog Log { get; }
    IObjectTable ObjectTable { get; }
    IPartyList PartyList { get; }
    ITargetManager TargetManager { get; }
    ICondition Condition { get; }
    IJobGauges JobGauges { get; }
    IChatGui ChatGui { get; }
    IToastGui ToastGui { get; }
    IBuddyList BuddyList { get; }
    // 键盘按键状态；热键的唯一输入源。
    // 放进来是为了让热键判定离开 ImGui IO：ImGui 只在窗口有焦点、且每一帧都有人 `NewFrame()` 时才答得出
    // "哪个键按下了"，而热键要在框架线程上判、还要在无窗口的环境（模拟器、无头测试）里判得出来。
    IKeyState KeyState { get; }
    IGameInteropProvider GameInteropProvider { get; }
    IDutyState DutyState { get; }
    IDtrBar DtrBar { get; }
    IGameConfig GameConfig { get; }
    ISigScanner SigScanner { get; }
}
