using AEAssist4.Framework.Localization;
using AEAssist4.ImGuiEx.Automation;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.Simulator.Automation.Suites;

// 验证跨语言搜索及跳转到页尾、条件隐藏设置时的实际可见性。
internal static class GlobalSearchSuite
{
    private const string MainWin = "AEAssist4##MainWindow";
    private const string SearchWin = "###aeassist-global-search";

    internal static void Run(UiTestSession session)
    {
        session.RecordStep("Global search finds bilingual settings and reveals each row without changing its value", () =>
        {
            const string glass = "config.glass_effect";
            const string clickthrough = "combat.overlay_clickthrough";
            const string distance = "combat.melee_positional_gibbon_range_extra_distance";
            var localization = (LocalizationService)App.Resolve<ILocalization>();
            var chinese = localization.CurrentLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            var other = localization.SearchTable(!chinese);
            var input = session.Locate(SearchWin, UiWidgetRole.TextInput, idContains: "##global-search-input");
            var config = session.Configuration;
            var initialGlass = config.GlassEffect;
            var initialTitles = config.OverlayStyle.PaneTitles;
            var initialClickthrough = config.OverlayStyle.Clickthrough;
            var style = config.CombatRoutine.MeleePositionalStyle;
            var initialDistance = style.GibbonRangeExtraDistance;
            if (style.AttackRange.Enabled || style.GibbonRange.Enabled)
                throw new InvalidOperationException("Expected both range guides to be off before searching");

            Search(chinese ? "mouse" : other[clickthrough][..2]);
            Result(glass).ExpectCount(1);
            Result(clickthrough).ExpectCount(1);
            session.CaptureWindow(SearchWin, "08_global_search.png");
            session.Input.Key(ImGuiKey.Escape, true);
            session.StepFrame();
            session.Input.Key(ImGuiKey.Escape, false);
            session.StepFrame(2);
            input.ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.home")).ExpectChecked(true);

            Jump(glass, 0, UiWidgetRole.Checkbox);
            Jump("combat.hub_pane_titles", 1, UiWidgetRole.Checkbox);
            session.CaptureWindow(MainWin, "08_global_search_inline.png");
            Jump(clickthrough, 1, UiWidgetRole.Checkbox);
            var before = config.StatusCapsule;
            Jump("interface.capsule_gauge", 1, UiWidgetRole.Checkbox);
            Jump("interface.capsule_mechanic", 1, UiWidgetRole.Checkbox);
            Jump("interface.capsule_target_hints", 1, UiWidgetRole.Checkbox);
            Jump("interface.capsule_toggle", 1, UiWidgetRole.Combo);
            if (config.StatusCapsule != before)
                throw new InvalidOperationException("Search changed compact mode or the selected fields");
            Jump("mechanics.radar_positionals", 0, UiWidgetRole.Checkbox, "mechanics");
            Jump("mechanics.radar_roles", 0, UiWidgetRole.Checkbox, "mechanics");
            Jump("mechanics.radar_arrows", 0, UiWidgetRole.Checkbox, "mechanics");
            Jump(distance, 2, UiWidgetRole.SliderFloat);
            if (config.GlassEffect != initialGlass || config.OverlayStyle.PaneTitles != initialTitles
                || config.OverlayStyle.Clickthrough != initialClickthrough
                || style.AttackRange.Enabled || style.GibbonRange.Enabled || style.GibbonRangeExtraDistance != initialDistance)
                throw new InvalidOperationException("Search navigation modified a setting or its prerequisites");
            session.CaptureWindow(MainWin, "08_global_search_target.png");
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.home")).Click();
            session.StepFrame(4);
            session.Locate(MainWin, UiWidgetRole.SliderFloat, label: App.Loc(distance)).ExpectCount(0);

            void Search(string query)
            {
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##main-global-search").Click();
                session.StepFrame(4);
                input.Fill(query, pressEnter: false);
                session.StepFrame(4);
            }

            UiLocator Result(string key)
            {
                var result = session.Locate(SearchWin, UiWidgetRole.Selectable, label: App.Loc(key));
                return key == clickthrough ? result.WithValueText(App.Loc("config.overlay_style_section")) : result;
            }

            void Jump(string key, int tab, UiWidgetRole role, string module = "interface")
            {
                Search(other[key]);
                Result(key).Click();
                session.StepFrame(20);
                input.ExpectCount(0);
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: $"##{module}-tabs-{tab}").ExpectChecked(true);
                // ExpectVisible 会代替用户滚动，检查跳转后原始位置。
                var row = session.Locate(MainWin, role, label: App.Loc(key)).ResolveOne();
                if (!row.Visible || row.Min.Y < row.ClipMin.Y || row.Max.Y > row.ClipMax.Y)
                    throw new InvalidOperationException($"Search left {key} outside the viewport: {row.Min}..{row.Max}, clip {row.ClipMin}..{row.ClipMax}");
            }
        });
    }
}
