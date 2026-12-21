using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ImGuiEx.Automation;

namespace AEAssist4.Simulator.Automation.Suites;

// 套件 2：验证 CombatRoutine 主模块顶部三态胶囊控制栏、ACR 选择下拉框、三页签切换（概览/仓库/开发者）及调度政策控件。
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
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##combat-module-tabs-0").Click();
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.proactive_attack")).ExpectCount(0); // 主动攻击
            // 界面相关设置已迁至主窗口左侧「界面」菜单
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.simulate_hotbar_press")).ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.show_melee_positional_indicator")).ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("combat.melee_positional_appearance")).ExpectCount(0);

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

            // 当前队内位置（临时）与当前职业偏好（持久化）双向联动并恢复默认值。
            var currentPosCombo = session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##combat-party-position-current");
            currentPosCombo.ExpectVisible();
            currentPosCombo.SelectCombo("D4");
            Require(session.CombatRoutine.PartyPositionOverride == PartyPosition.D4,
                $"Expected PartyPositionOverride=D4 after combo select, got {session.CombatRoutine.PartyPositionOverride}");
            currentPosCombo.SelectCombo(App.Loc("combat.party_position.default_option", "D3"));
            Require(session.CombatRoutine.PartyPositionOverride is null && session.CombatRoutine.PartyPosition == PartyPosition.D3,
                $"Expected PartyPositionOverride cleared, got {session.CombatRoutine.PartyPositionOverride} / {session.CombatRoutine.PartyPosition}");

            var prefPosCombo = session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##combat-party-position-pref");
            prefPosCombo.ExpectVisible();
            prefPosCombo.SelectCombo("D4");
            Require(session.CombatRoutine.GetPreferredPartyPosition(JobId.Bard) == PartyPosition.D4,
                $"Expected Bard preferred position=D4, got {session.CombatRoutine.GetPreferredPartyPosition(JobId.Bard)}");
            prefPosCombo.SelectCombo(App.Loc("combat.party_position.pref_builtin", "D3"));
            Require(!session.CombatRoutine.HasCustomPreferredPartyPosition(JobId.Bard) && session.CombatRoutine.GetPreferredPartyPosition(JobId.Bard) == PartyPosition.D3,
                $"Expected Bard preferred position restored to built-in D3, got {session.CombatRoutine.GetPreferredPartyPosition(JobId.Bard)}");

            session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##combat-party-position-all").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##combat-party-position-reset-all").ExpectVisible();

            Require(cr.DisableAutoMitigationInHighEndDuty, "DisableAutoMitigationInHighEndDuty should default to true");
            var disableAutoMitHighEndCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.disable_auto_mitigation_in_high_end"));
            disableAutoMitHighEndCheckbox.Click();
            Require(!cr.DisableAutoMitigationInHighEndDuty, "DisableAutoMitigationInHighEndDuty did not turn off after checkbox click");
            disableAutoMitHighEndCheckbox.Click();
            Require(cr.DisableAutoMitigationInHighEndDuty, "DisableAutoMitigationInHighEndDuty did not turn back on after second click");

            Require(cr.DisableAutoInterruptInHighEndDuty, "DisableAutoInterruptInHighEndDuty should default to true");
            var disableAutoInterruptHighEndCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.disable_auto_interrupt_in_high_end"));
            disableAutoInterruptHighEndCheckbox.Click();
            Require(!cr.DisableAutoInterruptInHighEndDuty, "DisableAutoInterruptInHighEndDuty did not turn off after checkbox click");
            disableAutoInterruptHighEndCheckbox.Click();
            Require(cr.DisableAutoInterruptInHighEndDuty, "DisableAutoInterruptInHighEndDuty did not turn back on after second click");

            session.CaptureWindow(MainWin, "07_combat_overview.png");
        });

        session.RecordStep("Inspect Repositories tab", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##combat-module-tabs-1").Click();
            session.StepFrame(24); // 等页签高亮弹簧回弹完再截图
            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("combat.repo_refresh_all")).ExpectVisible();
            session.CaptureWindow(MainWin, "08_combat_repositories.png");
        });

        session.RecordStep("Expand Developer tree nodes and capture developer tab", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Tab, label: App.Loc("combat.tab_dev")).Click();
            session.StepFrame(24); // 等页签高亮弹簧回弹完再截图

            session.Locate(MainWin, UiWidgetRole.TreeNode, label: App.Loc("combat.dev_acr_info")).Click();
            session.Locate(MainWin, UiWidgetRole.TreeNode, label: App.Loc("combat.dev_runtime_state")).Click();
            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("combat.enqueue_sprint")).ExpectVisible();

            session.CaptureWindow(MainWin, "09_combat_developer.png");

            // 切回概览页签以供后续套件使用
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##combat-module-tabs-0").Click();
        });
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
