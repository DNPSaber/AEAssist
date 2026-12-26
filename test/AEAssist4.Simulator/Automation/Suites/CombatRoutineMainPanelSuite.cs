using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ImGuiEx.Automation;

namespace AEAssist4.Simulator.Automation.Suites;

// 验证战斗循环的三态控制栏、ACR 选择、调度策略、仓库和开发者页。
internal sealed class CombatRoutineMainPanelSuite : IUiTestSuite
{
    private const string MainWin = "AEAssist4##MainWindow";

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

            // 手选成功后，下拉列表里的当前职业记忆项应带「已记住」标记。
            session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("combat.select_rotation")).Click();
            var remembered = session.Locate(role: UiWidgetRole.Selectable).InPopup()
                .WithLabelContains(App.Loc("combat.rotation_remembered_mark"));
            remembered.ExpectCount(1);
            remembered.ExpectVisible();
            remembered.Click();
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

        session.RecordStep("Interact with Overview policy controls and capture overview", () =>
        {
            var cr = session.Configuration.CombatRoutine;
            session.Locate(MainWin, UiWidgetRole.Tab, label: App.Loc("combat.tab_overview")).Click(); // 概览与时间轴
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.proactive_attack")).ExpectCount(0); // 主动攻击
            // 界面相关设置已迁至主窗口左侧「界面」菜单
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.simulate_hotbar_press")).ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.show_melee_positional_indicator")).ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("combat.melee_positional_appearance")).ExpectCount(0);

            var tripleBefore = cr.AllowTripleWeave;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.allow_triple_weave")).Click();
            Require(cr.AllowTripleWeave == !tripleBefore, "AllowTripleWeave did not flip");

            var pvpDisable = session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: "##sr-sw-pol-pvp");
            pvpDisable.ExpectChecked(true);
            pvpDisable.Click();
            pvpDisable.ExpectChecked(false);
            Require(!session.Configuration.DisableInPvp, "Disable in PvP should turn off");
            pvpDisable.Click();
            pvpDisable.ExpectChecked(true);
            Require(session.Configuration.DisableInPvp, "Disable in PvP should turn back on");

            var safety = session.Locate(MainWin, UiWidgetRole.SliderFloat, idContains: "##sr-sf-pol-safety");
            safety.SetSlider("120");
            Require(safety.ExpectVisible().ValueText == "120", "Expected weave safety margin of 120 ms");

            // 副本模式下拉：Auto -> HighEnd -> Casual -> Auto 双向切换并校验持久化设置跟随。
            var dutyModeCombo = session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##sr-cb-pol-duty-mode");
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

            // 当前队内位置（临时）与当前职业偏好（持久化）双向联动并恢复默认值。
            var currentPosCombo = session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##sr-cb-pol-party-pos");
            currentPosCombo.ExpectVisible();
            currentPosCombo.SelectCombo("D4");
            Require(session.CombatRoutine.PartyPositionOverride == PartyPosition.D4,
                $"Expected PartyPositionOverride=D4 after combo select, got {session.CombatRoutine.PartyPositionOverride}");
            currentPosCombo.SelectCombo(App.Loc("combat.party_position.default_option", "D3"));
            Require(session.CombatRoutine.PartyPositionOverride is null && session.CombatRoutine.PartyPosition == PartyPosition.D3,
                $"Expected PartyPositionOverride cleared, got {session.CombatRoutine.PartyPositionOverride} / {session.CombatRoutine.PartyPosition}");

            var prefPosCombo = session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##sr-cb-pol-job-pos");
            prefPosCombo.ExpectVisible();
            prefPosCombo.SelectCombo("D4");
            Require(session.CombatRoutine.GetPreferredPartyPosition(JobId.Bard) == PartyPosition.D4,
                $"Expected Bard preferred position=D4, got {session.CombatRoutine.GetPreferredPartyPosition(JobId.Bard)}");
            prefPosCombo.SelectCombo(App.Loc("combat.party_position.pref_builtin", "D3"));
            Require(!session.CombatRoutine.HasCustomPreferredPartyPosition(JobId.Bard) && session.CombatRoutine.GetPreferredPartyPosition(JobId.Bard) == PartyPosition.D3,
                $"Expected Bard preferred position restored to built-in D3, got {session.CombatRoutine.GetPreferredPartyPosition(JobId.Bard)}");

            session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##combat-party-position-all").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##combat-party-position-reset-all").ExpectVisible();

            Require(!cr.AutoPotion, "AutoPotion should default to false");
            var autoPotionCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.auto_potion"));
            autoPotionCheckbox.Click();
            Require(cr.AutoPotion, "AutoPotion did not turn on after checkbox click");
            autoPotionCheckbox.Click();
            Require(!cr.AutoPotion, "AutoPotion did not turn back off after second click");

            Require(cr.DungeonSaveBurst, "DungeonSaveBurst should default to true");
            var dungeonSaveBurstCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.dungeon_save_burst"));
            dungeonSaveBurstCheckbox.Click();
            Require(!cr.DungeonSaveBurst, "DungeonSaveBurst did not turn off after checkbox click");
            dungeonSaveBurstCheckbox.Click();
            Require(cr.DungeonSaveBurst, "DungeonSaveBurst did not turn back on after second click");

            session.CaptureWindow(MainWin, "07_combat_overview.png");
        });

        session.RecordStep("Inspect Repositories tab", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Tab, label: App.Loc("combat.tab_repositories")).Click(); // 仓库管理
            session.StepFrame(24);
            var refresh = session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("combat.repo_refresh_all")); // 全部刷新
            refresh.ExpectVisible();
            var externalAcr = session.Locate(MainWin, UiWidgetRole.Tab, label: App.Loc("combat.repo_subtab_acr")); // 外部 ACR
            externalAcr.Click();
            session.StepFrame(24); // 等页签高亮弹簧回弹完再截图
            externalAcr.ExpectChecked(true);
            refresh.ExpectVisible();
            session.CaptureWindow(MainWin, "08_combat_repositories.png");
        });

        session.RecordStep("Expand Developer tree nodes and capture developer tab", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Tab, label: App.Loc("combat.tab_dev")).Click();
            session.StepFrame(24); // 等页签高亮弹簧回弹完再截图

            var acrInfo = session.Locate(MainWin, UiWidgetRole.TreeNode, label: App.Loc("combat.dev_acr_info")); // ACR 信息
            acrInfo.Click();
            acrInfo.ExpectChecked(true);
            var runtimeState = session.Locate(MainWin, UiWidgetRole.TreeNode, label: App.Loc("combat.dev_runtime_state")); // 运行状态
            runtimeState.Click();
            runtimeState.ExpectChecked(true);
            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("combat.enqueue_sprint")).ExpectVisible();

            session.CaptureWindow(MainWin, "09_combat_developer.png");

            // 切回概览页签以供后续套件使用
            session.Locate(MainWin, UiWidgetRole.Tab, label: App.Loc("combat.tab_overview")).Click(); // 概览与时间轴
        });
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
