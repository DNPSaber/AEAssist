using AEAssist4.Config;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;

namespace AEAssist4.TargetSelector;

// 目标选择器设置页；选敌运行不依赖页面可见或战斗循环启用。
[Module]
internal sealed class TargetSelectorModule(Configuration configuration, IDalamudPluginInterface pluginInterface) : IModule
{
    private static readonly TargetSelectorPriority[] Priorities = Enum.GetValues<TargetSelectorPriority>();

    public ModuleInfo Info { get; } = new("targetselector", "module.target_selector", ModuleOrder.TargetSelector);
    // 目标选择器

    public void DrawContent()
    {
        var settings = configuration.TargetSelector ??= new TargetSelectorSettings();
        var changed = ConfigCheckbox.Draw(App.Loc("target_selector.enabled"), settings.Enabled, value => settings.Enabled = value); // 自动选择敌人

        using (UiLayout.Indent())
        using (UiLayout.Disabled(!settings.Enabled))
        {
            changed |= ConfigCheckbox.Draw(App.Loc("target_selector.prioritize_attack_markers"), settings.PrioritizeAttackMarkers, value => settings.PrioritizeAttackMarkers = value); // 优先选中攻击标记目标
            changed |= ConfigCheckbox.Draw(App.Loc("target_selector.exclude_ignore_markers"), settings.ExcludeIgnoreMarkedTargets, value => settings.ExcludeIgnoreMarkedTargets = value); // 排除带禁止标记的目标
            changed |= ConfigCheckbox.Draw(App.Loc("target_selector.exclude_training_dummies"), settings.ExcludeTrainingDummies, value => settings.ExcludeTrainingDummies = value); // 排除训练假人
            changed |= ConfigCheckbox.Draw(App.Loc("target_selector.keep_current_target"), settings.KeepCurrentTarget, value => settings.KeepCurrentTarget = value); // 当前有目标时不切换
            changed |= ConfigCheckbox.Draw(App.Loc("target_selector.disable_on_death"), settings.DisableOnDeath, value => settings.DisableOnDeath = value); // 死亡时自动关闭

            UiLayout.Spacer();
            changed |= DrawPriority(settings);
        }

        UiLayout.Spacer();
        UiBanner.Info(App.Loc("target_selector.help")); // 自动选敌与 AoE 选敌说明

        UiLayout.Spacer();
        UiText.Label(App.Loc("target_selector.scenes.title")); // 各场景选敌规则
        UiText.Bullet(App.Loc("target_selector.scenes.open_world")); // 普通野外规则
        UiText.Bullet(App.Loc("target_selector.scenes.deep_dungeon")); // 深层迷宫规则
        UiText.Bullet(App.Loc("target_selector.scenes.fate_hunt")); // FATE 与狩猎规则
        UiText.Bullet(App.Loc("target_selector.scenes.duty")); // 普通副本规则

        if (changed)
            configuration.Save(pluginInterface);
    }

    private static bool DrawPriority(TargetSelectorSettings settings)
    {
        var selected = settings.Priority;
        var changed = false;
        UiLayout.Width(220f, () =>
        {
            UiSelect.Combo(App.Loc("target_selector.priority"), Label(selected), () => // 固定选敌优先级
            {
                foreach (var priority in Priorities)
                {
                    if (UiSelect.Selectable(Label(priority), priority == selected) && priority != selected)
                    {
                        settings.Priority = priority;
                        changed = true;
                    }
                }
            });
        });
        return changed;
    }

    private static string Label(TargetSelectorPriority priority) =>
        App.Loc(priority.ToLocalizationKey()); // 固定选敌优先级文案

    public void OnSelected() { }
    public void OnDeselected() { }
}
