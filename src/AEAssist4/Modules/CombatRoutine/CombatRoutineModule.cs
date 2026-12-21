using AEAssist4.CombatRoutine.Repository;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Game.Text;
using Dalamud.Plugin;

namespace AEAssist4.CombatRoutine;

// CombatRoutine 模块：顶部状态与弹窗快捷发射器 + 单层 3 页签（概览与时间轴 / ACR 仓库 / 开发者）。
[Module]
public sealed class CombatRoutineModule : IModule
{
    private readonly ICombatRoutineService _combatRoutine;
    private readonly RotationPanel _rotationPanel;
    private readonly TimelineInterpreter? _timeline;
    private readonly string[] _tabLabels = new string[RotationPanel.MainTabKeys.Length];

    public CombatRoutineModule(ICombatRoutineService combatRoutine, RotationManager rotationManager,
        IRotationUiService uiService, IBindingDispatcher bindingDispatcher,
        Configuration configuration, IDalamudPluginInterface pluginInterface, HotkeyCapture hotkeyCapture,
        IMemApiIcon icons, AcrRepositoryService repositoryService, IClock? clock = null,
        RuntimePathLayout? pathLayout = null, TimelineRepositoryService? timelineRepositoryService = null,
        ILocalization? localization = null, TimelineInterpreter? timeline = null)
    {
        _combatRoutine = combatRoutine;
        _timeline = timeline;
        _rotationPanel = new RotationPanel(combatRoutine, rotationManager, bindingDispatcher,
            configuration, pluginInterface, hotkeyCapture, icons, repositoryService, uiService, clock, pathLayout,
            timelineRepositoryService, localization);
    }

    public ModuleInfo Info { get; } = new("combat", "module.combat", ModuleOrder.CombatRoutine, "");

    public void Update() { }

    public void DrawContent()
    {
        _rotationPanel.DrawHeaderCard();
        UiLayout.Spacer();

        var tabKeys = RotationPanel.MainTabKeys;
        for (var i = 0; i < _tabLabels.Length; i++)
            _tabLabels[i] = App.Loc(tabKeys[i]); // 主页签：概览与时间轴 / 时间轴仓库 / ACR 仓库 / 开发者

        var activeTab = SegmentedTabs.Draw("##combat-module-tabs", _tabLabels);
        // 切页签时下面的内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##combat-module-page", activeTab);
        UiLayout.Spacer();

        if (activeTab == 0)
            _rotationPanel.DrawOverview();
        else if (activeTab == 1)
            _rotationPanel.DrawTimelineRepositories();
        else if (activeTab == 2)
            _rotationPanel.DrawRepositories();
        else
            _rotationPanel.DrawDeveloper(_combatRoutine.Snapshot);
    }

    public void OnSelected() { }

    public void OnDeselected() { }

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
