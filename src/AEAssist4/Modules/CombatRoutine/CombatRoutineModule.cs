using AEAssist4.CombatRoutine.Repository;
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

namespace AEAssist4.CombatRoutine;

// CombatRoutine 模块：顶部状态与浮层开关条 + 4 页签（概览与时间轴 / 当前 ACR / 仓库管理 / 开发者）。
[Module]
public sealed class CombatRoutineModule : IModule
{
    public const int TabOverview = 0;
    public const int TabCurrentAcr = 1;
    public const int TabRepositories = 2;
    public const int TabDeveloper = 3;

    private readonly ICombatRoutineService _combatRoutine;
    private readonly RotationPanel _rotationPanel;
    private readonly TimelineInterpreter? _timeline;
    private readonly string[] _tabLabels = new string[RotationPanel.MainTabKeys.Length];
    private int _activeTab;

    public CombatRoutineModule(ICombatRoutineService combatRoutine, RotationManager rotationManager,
        IRotationUiService uiService, IBindingDispatcher bindingDispatcher,
        Configuration configuration, IDalamudPluginInterface pluginInterface, HotkeyCapture hotkeyCapture,
        IMemApiIcon icons, AcrRepositoryService repositoryService, IClock? clock = null,
        RuntimePathLayout? pathLayout = null, TimelineRepositoryService? timelineRepositoryService = null,
        ILocalization? localization = null, TimelineInterpreter? timeline = null,
        HudEditModeService? hudEditMode = null)
    {
        _combatRoutine = combatRoutine;
        _timeline = timeline;
        _rotationPanel = new RotationPanel(combatRoutine, rotationManager, bindingDispatcher,
            configuration, pluginInterface, hotkeyCapture, icons, repositoryService, uiService, clock, pathLayout,
            timelineRepositoryService, localization, hudEditMode: hudEditMode);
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
            _tabLabels[i] = App.Loc(tabKeys[i]); // 主页签：概览与时间轴 / 当前 ACR / 仓库管理 / 开发者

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
            case TabRepositories:
                _rotationPanel.DrawCombinedRepositories();
                break;
            default:
                _rotationPanel.DrawDeveloper(_combatRoutine.Snapshot);
                break;
        }
    }

    public void OnSelected() { }

    public void OnDeselected() { }

    public bool WantsChatMessage(int chatType) => IsNpcDialogueChatType(chatType);

    /// <summary>接收 NPC 对话与播报频道台词并转发给时间轴阶段追踪器（驱动 <c>VoiceLine.Text</c> 触发）。</summary>
    public void OnChatMessage(int chatType, string message)
    {
        if (_timeline is null || string.IsNullOrWhiteSpace(message))
            return;
        if (IsNpcDialogueChatType(chatType))
            _timeline.NotifyVoiceLine(message);
    }

    internal static bool IsNpcDialogueChatType(int chatType)
        => (XivChatType)chatType is XivChatType.NPCDialogue or XivChatType.NPCDialogueAnnouncements;
}
