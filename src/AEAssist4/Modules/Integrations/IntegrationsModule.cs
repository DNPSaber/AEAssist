using AEAssist4.Config;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.Integrations;

// 主窗口「插件联动」模块：展示对外提供的插件 IPC 接口与 ACR 通信桥接。
[Module]
internal sealed class IntegrationsModule : IModule
{
    private readonly Action _drawHostIpc;
    private readonly Action _drawAcrIpc;
    private readonly Card _hostIpcCard;
    private readonly Card _acrIpcCard;

    public IntegrationsModule()
    {
        _drawHostIpc = DrawHostIpcContent;
        _drawAcrIpc = DrawAcrIpcContent;
        _hostIpcCard = new Card { Id = "integrations-host-ipc", ContentsAction = _drawHostIpc };
        _acrIpcCard = new Card { Id = "integrations-acr-ipc", ContentsAction = _drawAcrIpc };
    }

    public ModuleInfo Info { get; } = new("integrations", "module.integrations", ModuleOrder.Integrations); // 插件联动

    public void OnSelected() { }

    public void OnDeselected() { }

    public void DrawContent()
    {
        PageScaffold.DrawHeader(App.Loc("module.integrations"), App.Loc("integrations.subtitle")); // 插件联动 / 副标题
        UiLayout.Spacer();
        _hostIpcCard.Draw();
        _acrIpcCard.Draw();
    }

    private void DrawHostIpcContent()
    {
        UiText.Label(App.Loc("integrations.host_ipc_card")); // 对外提供的插件 IPC 接口
        UiLayout.SameLine();
        StatusBadge.Success(App.Loc("integrations.host_ipc_badge")); // 自动注册（无需配置）
        UiLayout.Divider();
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("integrations.host_ipc_hint")); // 启动后自动注册说明
        UiLayout.Spacer();
        UiText.Bullet(App.Loc("integrations.ipc_autorotation_active")); // AEAssist4.AutorotationActive
        UiText.Bullet(App.Loc("integrations.ipc_get_positional"));      // AEAssist4.GetDesiredPositional
        UiText.Bullet(App.Loc("integrations.ipc_positional_changed"));  // AEAssist4.DesiredPositionalChanged
        UiText.Bullet(App.Loc("integrations.ipc_trigger_no_casting"));  // AEAssist4.TriggerNoCasting
        UiText.Bullet(App.Loc("integrations.ipc_end_no_casting"));      // AEAssist4.EndNoCasting
        UiText.Bullet(App.Loc("integrations.ipc_trigger_face_away"));   // AEAssist4.TriggerFaceAway
        UiText.Bullet(App.Loc("integrations.ipc_end_face_away"));       // AEAssist4.EndFaceAway
        UiText.Bullet(App.Loc("integrations.ipc_get_proactive_attack"));       // AEAssist4.GetProactiveAttackEnabled
        UiText.Bullet(App.Loc("integrations.ipc_set_proactive_attack"));       // AEAssist4.SetProactiveAttackEnabled
        UiText.Bullet(App.Loc("integrations.ipc_get_proactive_attack_state")); // AEAssist4.GetProactiveAttackState
        UiText.Bullet(App.Loc("integrations.ipc_get_target_selector"));        // AEAssist4.GetTargetSelectorEnabled
        UiText.Bullet(App.Loc("integrations.ipc_set_target_selector"));        // AEAssist4.SetTargetSelectorEnabled
        UiText.Bullet(App.Loc("integrations.ipc_get_target_selector_priority")); // AEAssist4.GetTargetSelectorPriority
        UiText.Bullet(App.Loc("integrations.ipc_set_target_selector_priority")); // AEAssist4.SetTargetSelectorPriority
        UiText.Bullet(App.Loc("integrations.ipc_get_target_selector_config"));   // AEAssist4.GetTargetSelectorConfig
        UiText.Bullet(App.Loc("integrations.ipc_set_target_selector_config"));   // AEAssist4.SetTargetSelectorConfig
        UiText.Bullet(App.Loc("integrations.ipc_get_target_selector_state"));    // AEAssist4.GetTargetSelectorState
        UiText.Bullet(App.Loc("integrations.ipc_get_mechanics"));                   // AEAssist4.GetMechanicsEnabled
        UiText.Bullet(App.Loc("integrations.ipc_set_mechanics"));                   // AEAssist4.SetMechanicsEnabled
        UiText.Bullet(App.Loc("integrations.ipc_get_mechanics_control_movement"));  // AEAssist4.GetMechanicsControlMovement
        UiText.Bullet(App.Loc("integrations.ipc_set_mechanics_control_movement"));  // AEAssist4.SetMechanicsControlMovement
        UiText.Bullet(App.Loc("integrations.ipc_get_mechanics_config"));            // AEAssist4.GetMechanicsConfig
        UiText.Bullet(App.Loc("integrations.ipc_set_mechanics_config"));            // AEAssist4.SetMechanicsConfig
        UiText.Bullet(App.Loc("integrations.ipc_get_mechanics_state"));             // AEAssist4.GetMechanicsState
    }

    private void DrawAcrIpcContent()
    {
        UiText.Label(App.Loc("integrations.acr_ipc_card")); // ACR 插件通信桥接
        UiLayout.SameLine();
        StatusBadge.Info(App.Loc("integrations.acr_ipc_badge")); // 宿主内置（无需配置）
        UiLayout.Divider();
        UiText.Wrapped(App.Loc("integrations.acr_ipc_desc")); // IHostIpc 能力说明
    }
}
