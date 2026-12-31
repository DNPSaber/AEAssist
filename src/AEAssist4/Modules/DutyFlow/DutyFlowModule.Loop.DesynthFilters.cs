using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.DutyFlow;

/// <summary>分类顺序和请求的位编号与游戏的 SalvageItemCategory 一致。</summary>
internal sealed partial class DutyFlowModule
{
    private static readonly string[] DesynthSources =
    [
        "dutyflow.loop.desynth_bag", "dutyflow.loop.desynth_housing",
        "dutyflow.loop.desynth_weapons", "dutyflow.loop.desynth_armor",
        "dutyflow.loop.desynth_legs", "dutyflow.loop.desynth_neck",
        "dutyflow.loop.desynth_wrists", "dutyflow.loop.desynth_worn"
    ];

    private void DrawDesynthCategories(DutyLoopPhaseSettings settings)
    {
        var categories = settings.DesynthCategories;
        var width = ImGui.GetContentRegionAvail().X;
        var columns = 2;
        foreach (var key in DesynthSources)
        {
            var required = ImGui.CalcTextSize(App.Loc(key)).X + ImGui.GetFrameHeight() +
                           ImGui.GetStyle().ItemInnerSpacing.X + ImGui.GetStyle().CellPadding.X * 2;
            if (required <= width * 0.5f) continue;
            columns = 1;
            break;
        }
        using (var table = ImRaii.Table("##df-desynth-sources", columns,
                   ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.SizingStretchSame))
        {
            if (table)
                for (var i = 0; i < DesynthSources.Length; i++)
                {
                    ImGui.TableNextColumn();
                    var mask = 1 << i;
                    var on = LoopFlag(DesynthSources[i], (categories & mask) != 0);
                    categories = on ? categories | mask : categories & ~mask;
                }
        }
        settings.DesynthCategories = categories;
        if (categories is < 1 or > 255)
            UiBanner.Warning(App.Loc("dutyflow.loop.desynth_no_category_hint")); // 请选择至少一个类别
        else if ((categories & (1 << 7)) != 0)
            UiBanner.Warning(App.Loc("dutyflow.loop.desynth_worn_hint")); // 包含正在穿戴的装备
        else
            RuleNote(App.Loc("dutyflow.loop.desynth_categories_hint")); // 按勾选类别逐件分解
    }

    private void DrawDesynthProtection(DutyLoopPhaseSettings settings)
    {
        settings.DesynthSkillUp = LoopFlag("dutyflow.loop.desynth_skill", settings.DesynthSkillUp);
        if (settings.DesynthSkillUp)
        {
            var margin = settings.DesynthSkillUpLimit;
            if (SettingRow.SliderInt("df-desynth-skill", App.Loc("dutyflow.loop.desynth_margin"), // 熟练度差值
                    ref margin, 0, 50, widthLogical: 180f,
                    description: App.Loc("dutyflow.loop.desynth_skill_hint"))) // 熟练度与物品品级比较
            {
                settings.DesynthSkillUpLimit = Math.Clamp(margin, 0, 50);
                _changed = true;
            }
        }
        settings.DesynthProtectRecommended = LoopFlag("dutyflow.loop.desynth_recommended",
            settings.DesynthProtectRecommended, _hasDesynthRules);
        UiTooltip.ForLast(App.Loc("dutyflow.loop.desynth_recommended_hint")); // 游戏推荐不依赖套装或 Gearsetter
        InlineLoopControl(App.Loc("dutyflow.loop.desynth_sets")); // 保护套装装备
        settings.DesynthProtectGearsets = LoopFlag("dutyflow.loop.desynth_sets", settings.DesynthProtectGearsets);
        if (!settings.DesynthProtectGearsets)
        {
            settings.DesynthProtectGearsetter = false;
            UiBanner.Warning(App.Loc("dutyflow.loop.desynth_sets_off_hint")); // 套装保护已关闭
            return;
        }

        InlineLoopControl(App.Loc("dutyflow.loop.desynth_upgrades")); // 保护 Gearsetter 推荐装备
        settings.DesynthProtectGearsetter = LoopFlag("dutyflow.loop.desynth_upgrades",
            settings.DesynthProtectGearsetter, _hasGearsetter);
        if (settings.DesynthProtectGearsetter && !_hasGearsetter)
            UiBanner.Warning(App.Loc("dutyflow.loop.desynth_gearsetter_missing_hint")); // 不绕过已选择的保护
    }
}
