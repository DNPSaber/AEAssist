using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ImGuiEx.Automation;
using Dalamud.Plugin;
using Newtonsoft.Json;

namespace AEAssist4.Simulator.Automation.Suites;

// 套件 2：验证 CombatRoutine 主模块顶部三态胶囊控制栏、ACR 选择下拉框、三页签切换（概览/仓库/开发者）及调度政策控件。
internal sealed class CombatRoutineMainPanelSuite : IUiTestSuite
{
    private const string MainWin = "AEAssist4##MainWindow";

    private const string PositionalWin = "###MeleePositionalSettings";

    public string Key => "combat";
    public string Title => "CombatRoutine Main Panel & State Bar";

    public void Run(UiTestSession session)
    {
        session.ArrangeWindow(MainWin, 40f, 20f, 920f, 860f);
        session.StepFrame(1);

        session.RecordStep("Select CombatRoutine module and switch to BardAI", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.combat")).Click();

            session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("combat.select_rotation")).Click();
            var options = session.Locate(role: UiWidgetRole.Selectable).InPopup();
            var available = session.Rotations.Snapshot.LoadedRotations
                .Where(r => r.SupportedJobs.Contains(JobId.Bard) && !r.Rotation.Faulted).ToArray();
            options.ExpectCount(available.Length);
            foreach (var rotation in available)
                options.WithIdEndsWith($"##{rotation.Key}").ExpectVisible();

            options.WithLabelContains("Bard").Click();

            var current = session.Rotations.Snapshot.CurrentRotation;
            Require(current is not null && string.Equals(current.FolderName, "BardAI", StringComparison.OrdinalIgnoreCase),
                $"Expected CurrentRotation BardAI, got '{current?.FolderName ?? "<null>"}'");
        });

        session.RecordStep("Cycle SegmentedStateBar Running -> Paused -> Stopped -> Running", () =>
        {
            var svc = session.CombatRoutine;
            var attack = session.Locate(MainWin, UiWidgetRole.PillToggle, idContains: "##proactive-attack");
            var stop = session.Locate(MainWin, UiWidgetRole.StateSegment, idContains: "##state-stop").ExpectVisible();
            var pill = attack.ExpectVisible();
            Require(pill.Min.X >= stop.Max.X && pill.Min.Y == stop.Min.Y && pill.Max.Y == stop.Max.Y,
                "Attack toggle must follow Stop on the same row with matching height");
            var before = svc.IsProactiveAttackEnabled;
            attack.ExpectChecked(before);

            session.Locate(MainWin, UiWidgetRole.StateSegment, idContains: "##state-pause").Click();
            Require(svc.IsEnabled && svc.IsPaused && !svc.IsStopped, "Expected Paused state");

            session.Locate(MainWin, UiWidgetRole.StateSegment, idContains: "##state-stop").Click();
            Require(!svc.IsEnabled && svc.IsStopped, "Expected Stopped state");
            attack.Click();
            attack.ExpectChecked(!before);
            Require(svc.IsStopped && !svc.IsEnabled && svc.IsProactiveAttackEnabled == !before,
                "Changing attack permission must not start the rotation");

            session.Locate(MainWin, UiWidgetRole.StateSegment, idContains: "##state-run").Click();
            Require(svc.IsEnabled && !svc.IsPaused && !svc.IsStopped, "Expected Running state");
            attack.ExpectChecked(!before);
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(16);
            session.CaptureWindow(MainWin, "06a_combat_attack_enabled.png");
            attack.Click();
            attack.ExpectChecked(before);
            Require(session.Configuration.CombatRoutine.ProactiveAttackEnabled == before && svc.IsEnabled && !svc.IsPaused,
                "Changing attack permission must not interrupt the running rotation");
        });

        session.RecordStep("Edit and reopen the independent positional settings window", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##combat-module-tabs-0").Click();
            var settings = session.Configuration.CombatRoutine;
            var indicator = session.Locate(MainWin, UiWidgetRole.Checkbox,
                label: App.Loc("combat.show_melee_positional_indicator")); // 近战身位提示器
            var open = session.Locate(MainWin, UiWidgetRole.Button,
                label: App.Loc("combat.melee_positional_appearance")); // 身位设置
            indicator.ExpectChecked(false);
            var toggle = indicator.ExpectVisible();
            var button = open.ExpectVisible();
            Require(button.Min.X >= toggle.Max.X && button.Min.Y < toggle.Max.Y && button.Max.Y > toggle.Min.Y,
                "The indicator switch and settings button should share one row");
            Require(session.TryFindWindow(PositionalWin) is not { Visible: true }, "Settings should start closed");
            session.CaptureWindow(MainWin, "06c_melee_positional_entry.png");

            open.Click();
            Require(session.RequireWindow(PositionalWin).Visible && !settings.ShowMeleePositionalIndicator,
                "Opening settings should work independently of the indicator");
            session.ArrangeWindow(PositionalWin, 940f, 70f, 470f, 755f);
            session.StepFrame(2);
            var mode = Field(UiWidgetRole.Combo, "style"); // 身位提示样式
            Require(settings.MeleePositionalStyle.Mode == MeleePositionalMode.Sector, "Expected sector fill by default");
            session.Input.MoveMouse(new System.Numerics.Vector2(930f, 840f));
            session.StepFrame(12);
            session.CaptureWindow(PositionalWin, "06d_melee_positional_defaults.png");
            mode.SelectCombo(App.Loc("combat.melee_positional_style_arc")); // 环形进度
            Require(SavedStyle().Mode == MeleePositionalMode.Arc, "Arc selection was not saved");
            mode.SelectCombo(App.Loc("combat.melee_positional_style_static")); // 无进度
            Field(UiWidgetRole.SliderFloat, "size").SetSlider("150"); // 身位提示大小
            Field(UiWidgetRole.SliderFloat, "aligned_opacity").SetSlider("50"); // 已到位透明度
            Field(UiWidgetRole.SliderFloat, "adjust_opacity").SetSlider("75"); // 需调整透明度
            Field(UiWidgetRole.SliderFloat, "thickness").SetSlider("4"); // 线条粗细
            Field(UiWidgetRole.ColorEdit, "aligned_color").SetSlider("0"); // 已到位颜色
            Field(UiWidgetRole.ColorEdit, "adjust_color").SetSlider("255"); // 需调整颜色
            var style = SavedStyle();
            Require(style is { Mode: MeleePositionalMode.Static, SizeScale: 1.5f, AlignedOpacity: 0.5f,
                AdjustOpacity: 0.75f, LineThickness: 4f } && style.Tint(true).X == 0f && style.Tint(false).X == 1f,
                "Mode, size, colors, opacities and thickness should persist separately");

            EditPen("border", s => s.Border); // 独立边框
            EditPen("attack_range", s => s.AttackRange); // 目标攻击范围
            Field(UiWidgetRole.Checkbox, "gibbon_range").ExpectCount(0); // 长臂猿范围
            Field(UiWidgetRole.Checkbox, "attack_range").Click();
            EditPen("gibbon_range", s => s.GibbonRange); // 长臂猿范围
            Field(UiWidgetRole.Checkbox, "gibbon_range").Click();
            Field(UiWidgetRole.SliderFloat, "gibbon_range_extra_distance").SetSlider("4"); // 增加距离
            Require(SavedStyle().GibbonRangeExtraDistance == 4f, "Extra distance should persist");
            Field(UiWidgetRole.Checkbox, "gibbon_range").Click();
            Require(SavedStyle() is { GibbonRange.Enabled: false, GibbonRangeExtraDistance: 4f },
                "Disabling gibbon range should keep its extra distance");
            var selfHeight = Field(UiWidgetRole.Checkbox, "range_ring_self_height"); // 以自身高度绘制范围圈
            selfHeight.ExpectChecked(true);
            selfHeight.Click();
            selfHeight.ExpectChecked(false);
            Require(!SavedStyle().RangeRingAtPlayerHeight, "Drawing range rings at player height should persist false");
            EditPen("player_point", s => s.PlayerPoint); // 玩家判定点
            var point = Field(UiWidgetRole.Checkbox, "player_point"); // 玩家判定点
            point.Click();
            var combatOnly = Field(UiWidgetRole.Checkbox, "player_point_combat_only"); // 仅在战斗中显示
            combatOnly.Click();
            var autoColor = Field(UiWidgetRole.Checkbox, "player_point_auto_color"); // 自动改变颜色
            autoColor.ExpectChecked(true);
            autoColor.Click();
            autoColor.ExpectChecked(false);
            Require(SavedStyle() is { PlayerPoint.Enabled: true, PlayerPointCombatOnly: true,
                    PlayerPointAutoColor: false, RangeRingAtPlayerHeight: false },
                "Player marker, combat-only, auto-color and player-height settings should persist");
            session.Input.MoveMouse(new System.Numerics.Vector2(930f, 840f));
            session.StepFrame(8);
            session.CaptureWindow(PositionalWin, "06b_melee_positional_style.png");

            var win = session.RequireWindow(PositionalWin);
            session.Input.MoveMouse(win.Pos + new System.Numerics.Vector2(win.Size.X - 14f, 14f));
            session.StepFrame(1);
            session.Input.MouseButton(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left, true);
            session.StepFrame(1);
            session.Input.MouseButton(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left, false);
            session.StepFrame(2);
            Require(session.TryFindWindow(PositionalWin) is not { Visible: true }, "Title bar should close the settings");
            indicator.Click();
            open.Click();
            Require(indicator.ExpectVisible().Checked == true && SavedStyle().Mode == MeleePositionalMode.Static,
                "Reopening should preserve the selected mode and indicator switch");
            Field(UiWidgetRole.Button, "reset").Click(); // 恢复默认
            var restored = SavedStyle();
            Require(settings.ShowMeleePositionalIndicator && restored is
                { Mode: MeleePositionalMode.Sector, SizeScale: 1f, AlignedOpacity: 0.24f, AdjustOpacity: 0.24f,
                    LineThickness: 2f, GibbonRangeExtraDistance: 2f, PlayerPointAutoColor: true,
                    RangeRingAtPlayerHeight: true }
                && !restored.PlayerPoint.Enabled && !restored.PlayerPointCombatOnly && !restored.HasRangeRing
                && !restored.HasGibbonRange,
                "Reset should restore default appearance and keep the indicator enabled");
            App.Resolve<AEAssist4.Framework.Windows.MeleePositionalSettingsWindow>().IsOpen = false;
            session.StepFrame(2);
            indicator.Click();
            indicator.ExpectChecked(false);

            UiLocator Field(UiWidgetRole role, string key) =>
                session.Locate(PositionalWin, role, label: App.Loc("combat.melee_positional_" + key));

            void EditPen(string key, Func<MeleePositionalStyle, MeleePositionalPen> savedPen)
            {
                var check = Field(UiWidgetRole.Checkbox, key);
                var color = Field(UiWidgetRole.ColorEdit, key + "_color");
                check.ExpectChecked(false);
                color.ExpectCount(0);
                check.Click();
                color.SetSlider("0");
                Field(UiWidgetRole.SliderFloat, key + "_opacity").SetSlider("60");
                Field(UiWidgetRole.SliderFloat, key + "_thickness").SetSlider("3");
                Require(savedPen(SavedStyle()) is { Enabled: true, Opacity: 0.6f, Thickness: 3f }
                    && savedPen(SavedStyle()).Tint().X == 0f, $"Custom pen was not saved for {key}");
                check.Click();
                color.ExpectCount(0);
                Require(savedPen(SavedStyle()) is { Enabled: false, Opacity: 0.6f, Thickness: 3f },
                    $"Disabling {key} should keep its appearance");
            }
        });

        session.RecordStep("Interact with Overview policy controls and capture overview", () =>
        {
            var cr = session.Configuration.CombatRoutine;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.proactive_attack")).ExpectCount(0); // 主动攻击

            var simulateHotbarCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox,
                label: App.Loc("combat.simulate_hotbar_press")); // 热键栏模拟按键效果
            simulateHotbarCheckbox.ExpectChecked(true);
            Require(cr.SimulateHotbarPress, "SimulateHotbarPress should default to true");

            simulateHotbarCheckbox.Click();
            simulateHotbarCheckbox.ExpectChecked(false);
            Require(!cr.SimulateHotbarPress && !SavedCombatRoutineSettings().SimulateHotbarPress,
                "SimulateHotbarPress should persist false after clicking checkbox");

            simulateHotbarCheckbox.Click();
            simulateHotbarCheckbox.ExpectChecked(true);
            Require(cr.SimulateHotbarPress && SavedCombatRoutineSettings().SimulateHotbarPress,
                "SimulateHotbarPress should persist true after clicking checkbox again");

            var tripleBefore = cr.AllowTripleWeave;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.allow_triple_weave")).Click();
            Require(cr.AllowTripleWeave == !tripleBefore, "AllowTripleWeave did not flip");

            session.Locate(MainWin, UiWidgetRole.SliderFloat, label: App.Loc("combat.policy_weave_safety_ms")).SetSlider("120");

            // 副本模式下拉：Auto -> HighEnd -> Casual -> Auto 双向切换并校验持久化设置跟随。
            var dutyModeCombo = session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("combat.duty_mode.label"));
            dutyModeCombo.ExpectVisible();
            Require(session.CombatRoutine.DutyMode == CombatDutyMode.Auto, $"Expected initial DutyMode=Auto, got {session.CombatRoutine.DutyMode}");

            dutyModeCombo.SelectCombo(App.Loc("combat.duty_mode.high_end"));
            Require(session.CombatRoutine.DutyMode == CombatDutyMode.HighEnd && cr.DutyMode == CombatDutyMode.HighEnd,
                $"Expected DutyMode=HighEnd after combo select, got {session.CombatRoutine.DutyMode}");

            dutyModeCombo.SelectCombo(App.Loc("combat.duty_mode.casual"));
            Require(session.CombatRoutine.DutyMode == CombatDutyMode.Casual && cr.DutyMode == CombatDutyMode.Casual,
                $"Expected DutyMode=Casual after combo select, got {session.CombatRoutine.DutyMode}");

            dutyModeCombo.SelectCombo(App.Loc("combat.duty_mode.auto"));
            Require(session.CombatRoutine.DutyMode == CombatDutyMode.Auto && cr.DutyMode == CombatDutyMode.Auto,
                $"Expected DutyMode=Auto after combo restore, got {session.CombatRoutine.DutyMode}");

            session.CaptureWindow(MainWin, "07_combat_overview.png");
        });

        session.RecordStep("Inspect Repositories tab", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##combat-module-tabs-1").Click();
            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("combat.repo_refresh_all")).ExpectVisible();
            session.CaptureWindow(MainWin, "08_combat_repositories.png");
        });

        session.RecordStep("Expand Developer tree nodes and capture developer tab", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Tab, label: App.Loc("combat.tab_dev")).Click();

            session.Locate(MainWin, UiWidgetRole.TreeNode, label: App.Loc("combat.dev_acr_info")).Click();
            session.Locate(MainWin, UiWidgetRole.TreeNode, label: App.Loc("combat.dev_runtime_state")).Click();
            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("combat.enqueue_sprint")).ExpectVisible();

            session.CaptureWindow(MainWin, "09_combat_developer.png");

            // 切回概览页签以供后续套件使用
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##combat-module-tabs-0").Click();
        });
    }

    // 模拟插件接口会缓存原对象，从隔离的配置文件重新读取才能验证交互是否真正落盘。
    private static CombatRoutineSettings SavedCombatRoutineSettings()
    {
        var path = App.Resolve<IDalamudPluginInterface>().ConfigFile.FullName;
        return JsonConvert.DeserializeObject<Configuration>(File.ReadAllText(path))?.CombatRoutine
            ?? throw new InvalidOperationException("Missing saved combat routine settings");
    }

    private static MeleePositionalStyle SavedStyle() => SavedCombatRoutineSettings().MeleePositionalStyle;

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
