using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Game.Text;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4.CombatRoutine;

// CombatRoutine 模块：顶部状态与浮层开关条 + 3 页签（概览与时间轴 / 当前 ACR / 开发者）。
[Module]
public sealed class CombatRoutineModule : IModule
{
    public const int TabOverview = 0;
    public const int TabCurrentAcr = 1;
    public const int TabDeveloper = 2;

    private readonly ICombatRoutineService _combatRoutine;
    private readonly RotationPanel _rotationPanel;
    private readonly ILocalization? _localization;
    private readonly IChatGui? _chatGui;
    private readonly TimelineInterpreter? _timeline;
    private readonly string[] _tabLabels = new string[RotationPanel.MainTabKeys.Length];
    private int _activeTab;

    public CombatRoutineModule(ICombatRoutineService combatRoutine, RotationManager rotationManager,
        IRotationUiService uiService, IBindingDispatcher bindingDispatcher,
        Configuration configuration, IDalamudPluginInterface pluginInterface, HotkeyCapture hotkeyCapture,
        IMemApiIcon icons, IClock? clock = null,
        RuntimePathLayout? pathLayout = null,
        ILocalization? localization = null, TimelineInterpreter? timeline = null,
        HudEditModeService? hudEditMode = null,
        IChatGui? chatGui = null)
    {
        _combatRoutine = combatRoutine;
        _localization = localization;
        _chatGui = chatGui;
        _timeline = timeline;
        _rotationPanel = new RotationPanel(combatRoutine, rotationManager, bindingDispatcher,
            configuration, pluginInterface, hotkeyCapture, icons, uiService, clock, pathLayout,
            localization, hudEditMode: hudEditMode);
    }

    public ModuleInfo Info { get; } = new("combat", "module.combat", ModuleOrder.CombatRoutine, "");

    /// <summary>切换主模块页签。</summary>
    public void SelectTab(int tab) => _activeTab = Math.Clamp(tab, 0, RotationPanel.MainTabKeys.Length - 1);

    /// <summary>向「当前 ACR」页签注入搜索词（供全局搜索直达联动）。</summary>
    public void SetAcrSearchQuery(string query) => _rotationPanel.SetAcrSearchQuery(query);

    public void Update() { }

    public void DrawContent()
    {
        PageScaffold.DrawHeader(App.Loc("module.combat")); // 战斗循环
        _rotationPanel.DrawHeaderCard();
        UiLayout.Spacer();

        var tabKeys = RotationPanel.MainTabKeys;
        for (var i = 0; i < _tabLabels.Length; i++)
            _tabLabels[i] = App.Loc(tabKeys[i]); // 主页签：概览与时间轴 / 当前 ACR / 开发者

        SegmentedTabs.Draw("##combat-module-tabs", _tabLabels, ref _activeTab);
        // 切页签时下面的内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##combat-module-page", _activeTab);
        UiLayout.Spacer();

        switch (_activeTab)
        {
            case TabOverview:
                _rotationPanel.DrawOverview();
                break;
            case TabCurrentAcr:
                _rotationPanel.DrawCurrentAcrTab();
                break;
            default:
                _rotationPanel.DrawDeveloper(_combatRoutine.Snapshot);
                break;
        }
    }

    public void OnSelected() { }

    public void OnDeselected() { }

    public bool WantsChatMessage(int chatType)
        => IsNpcDialogueChatType(chatType) || IsEchoChatType(chatType);

    /// <summary>接收 NPC 对话/播报台词（驱动时间轴 <c>VoiceLine.Text</c>）以及 <c>/e</c> 频道的临时队内站位指令。</summary>
    public void OnChatMessage(int chatType, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        if (IsNpcDialogueChatType(chatType))
        {
            _timeline?.NotifyVoiceLine(message);
            return;
        }

        if (IsEchoChatType(chatType))
            TryApplyEchoPartyPosition(message);
    }

    /// <summary>解析 <c>/e</c>（Echo）消息并临时切换本场队内站位（不修改职业偏好）。</summary>
    internal bool TryApplyEchoPartyPosition(string message)
    {
        if (!PartyPositionExtensions.TryParse(message.AsSpan(), out var parsed))
            return false;

        _combatRoutine.PartyPositionOverride = parsed;
        if (_chatGui is not null)
            HostChatFormatter.Print(_chatGui, Translate("command.pos_set", parsed.ToShortCode())); // 已临时切换队内位置为：{0}
        return true;
    }

    private string Translate(string key, params object?[] args)
        => _localization is not null ? _localization.Translate(key, args) : App.Loc(key, args);

    internal static bool IsNpcDialogueChatType(int chatType)
        => (XivChatType)chatType is XivChatType.NPCDialogue or XivChatType.NPCDialogueAnnouncements;

    internal static bool IsEchoChatType(int chatType)
        => (XivChatType)chatType == XivChatType.Echo;
}
