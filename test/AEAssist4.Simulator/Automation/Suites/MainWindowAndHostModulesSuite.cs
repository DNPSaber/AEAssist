using AEAssist4.Config;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.Simulator.Mocks;

namespace AEAssist4.Simulator.Automation.Suites;

// 套件 1：全面验证 AEAssist4 主窗口左导航与所有宿主模块（Home / Actions / TargetSelector / Automation / OnlineData）及独立设置窗口 ConfigWindow。
internal sealed class MainWindowAndHostModulesSuite : IUiTestSuite
{
    private const string MainWin = "AEAssist4##MainWindow";

    public string Key => "host";
    public string Title => "MainWindow & Host Modules + ConfigWindow";

    public void Run(UiTestSession session)
    {
        session.ArrangeWindow(MainWin, 40f, 40f, 920f, 620f);
        session.StepFrame(2);

        session.RecordStep("Upgrade shows only new releases once; manual history includes older versions", () =>
        {
            session.StepFrame(18);
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("main.release_notes_since", "1.0.1", "1.0.3")).ExpectVisible(); // 升级范围
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "release-notes-1.0.3").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "release-notes-1.0.2").ExpectCount(1);
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "release-notes-1.0.1").ExpectCount(0);
            Require(session.Configuration.LastSeenReleaseVersion == "1.0.3", "Displayed notes must be acknowledged");
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("main.release_notes_feature")).ExpectVisible(); // 新增功能
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("main.release_notes_job")).At(0).ExpectVisible(); // 职业调整
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("main.release_notes_fix")).At(0).ExpectVisible(); // 问题修复
            session.CaptureWindow(MainWin, "00_release_notes.png");

            session.MainWindow.IsOpen = false;
            session.MainWindow.OnClose(); // MockWindowHost 不派发窗口生命周期事件。
            session.StepFrame(2);
            session.MainWindow.IsOpen = true;
            session.StepFrame(3);
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "home-combat-status").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("main.release_notes")).Click(); // 更新日志
            session.StepFrame(3);
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "release-notes-1.0.1").ExpectCount(1);
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.home")).Click(); // 首页
            session.StepFrame(18);
        });

        session.RecordStep("Home dashboard is visible after closing release notes", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "home-combat-status").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "home-quick-actions").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##home-query-waymark-peers").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "home-system-health").ExpectVisible();
            var attack = session.Locate(MainWin, UiWidgetRole.PillToggle, idContains: "##proactive-attack");
            var before = session.CombatRoutine.IsProactiveAttackEnabled;
            attack.ExpectChecked(before);
            attack.Click();
            attack.ExpectChecked(!before);
            attack.Click();
            attack.ExpectChecked(before);

            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##home-link-discord").ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##home-link-github").ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##home-link-afdian").ExpectCount(0);

            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(16);
            session.CaptureWindow(MainWin, "01_home_dashboard.png");

            // 主窗导航底栏的按钮把右侧切到宿主设置页，再点一次回到模块页
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##main-footer-settings").Click();
            session.StepFrame(2);
            Require(session.MainWindow.SettingsShowing, "Footer settings button should show the host settings page");
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##main-footer-settings").Click();
            Require(!session.MainWindow.SettingsShowing, "Footer settings button should return to the module page");
            session.StepFrame(2);
        });

        session.RecordStep("ActionsModule categorized cards, checkboxes, sliders, potions, and raise-scope combo", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.actions")).Click();
            session.StepFrame(18);
            var cr = session.Configuration.CombatRoutine;

            var catAction = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-action");
            var catItems = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-items");
            var catInterrupt = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-interrupt");
            var catRecovery = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-recovery");
            var catRaise = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-raise");
            var catBmr = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-bmr");

            catAction.ExpectChecked(false);
            catItems.ExpectChecked(false);
            catInterrupt.ExpectChecked(false);
            catRecovery.ExpectChecked(false);
            catRaise.ExpectChecked(false);
            catBmr.ExpectChecked(false);
            session.CaptureWindow(MainWin, "02a_actions_overview.png");

            // 1. 动作使用与控制
            catAction.Click();
            catAction.ExpectChecked(true);

            var initialStance = cr.AutoTankStance;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_tank_stance")).Click();
            Require(cr.AutoTankStance == !initialStance, "AutoTankStance did not flip after checkbox click");

            var initialAutos = cr.AutoAutos;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_autos")).Click();
            Require(cr.AutoAutos == !initialAutos, "AutoAutos did not flip after checkbox click");

            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_peloton")).Click();
            var initialAntiKnockback = cr.AutoAntiKnockback;
            var antiKnockbackCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_anti_knockback"));
            antiKnockbackCheckbox.Click();
            Require(cr.AutoAntiKnockback == !initialAntiKnockback, "AutoAntiKnockback did not flip after checkbox click");
            antiKnockbackCheckbox.Click();
            Require(cr.AutoAntiKnockback == initialAntiKnockback, "AutoAntiKnockback did not flip back after second click");

            var initialSkipRepelling = cr.IsDashSafetySkipped(112);
            var skipRepellingCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: "##actions-bmr-skip-dash-112");
            skipRepellingCheckbox.Click();
            Require(cr.IsDashSafetySkipped(112) == !initialSkipRepelling, "BossModSkipDashSafetyActionIds(112) did not flip after checkbox click");
            skipRepellingCheckbox.Click();
            Require(cr.IsDashSafetySkipped(112) == initialSkipRepelling, "BossModSkipDashSafetyActionIds(112) did not flip back after second click");

            catAction.Click();
            catAction.ExpectChecked(false);

            // 2. 道具使用与控制（爆发药）
            catItems.Click();
            catItems.ExpectChecked(true);
            session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##actions-potion-dex")
                .SelectCombo(App.Loc("config.potion_entry", "Gemdraught of Dexterity (mock)", 710));
            Require(
                cr.PotionChoices.TryGetValue(PotionStat.Dexterity, out var pickedDexPotion)
                && pickedDexPotion == MockMemApiData.DexterityPotionItemId,
                $"Expected Dexterity potion {MockMemApiData.DexterityPotionItemId}, got {pickedDexPotion}");
            catItems.Click();
            catItems.ExpectChecked(false);

            // 3. 动作拦截与读条
            catInterrupt.Click();
            catInterrupt.ExpectChecked(true);
            var initialManual = cr.QueueManualActions;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.queue_manual")).Click();
            Require(cr.QueueManualActions == !initialManual, "QueueManualActions did not flip after checkbox click");

            var initialManualDashSafety = cr.BossModManualDashSafety;
            var manualDashSafetyCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.bmr_manual_dash_safety"));
            manualDashSafetyCheckbox.Click();
            Require(cr.BossModManualDashSafety == !initialManualDashSafety, "BossModManualDashSafety did not flip after checkbox click");
            manualDashSafetyCheckbox.Click();
            Require(cr.BossModManualDashSafety == initialManualDashSafety, "BossModManualDashSafety did not flip back after second click");

            var initialInterrupt = cr.AutoInterrupt;
            var interruptCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_interrupt"));
            interruptCheckbox.Click();
            Require(cr.AutoInterrupt == !initialInterrupt, "AutoInterrupt did not flip after checkbox click");
            interruptCheckbox.Click();
            Require(cr.AutoInterrupt == initialInterrupt, "AutoInterrupt did not flip back after second click");

            var initialCancelDead = cr.CancelCastOnDeadTarget;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.cancel_cast_on_dead_target")).Click();
            Require(cr.CancelCastOnDeadTarget == !initialCancelDead, "CancelCastOnDeadTarget did not flip after checkbox click");
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.cancel_cast_on_dead_target")).Click();
            Require(cr.CancelCastOnDeadTarget == initialCancelDead, "CancelCastOnDeadTarget did not flip back after second click");
            catInterrupt.Click();
            catInterrupt.ExpectChecked(false);

            // 4. 治疗与恢复控制
            catRecovery.Click();
            catRecovery.ExpectChecked(true);
            session.Locate(MainWin, UiWidgetRole.SliderInt, label: App.Loc("actions.second_wind_hp")).SetSlider("55");
            Require(cr.EffectiveSecondWindHpThresholdPercent == 55, $"Expected SecondWindHp=55, got {cr.EffectiveSecondWindHpThresholdPercent}");

            session.Locate(MainWin, UiWidgetRole.SliderInt, label: App.Loc("actions.lucid_dreaming_mp")).SetSlider("65");
            Require(cr.EffectiveLucidDreamingMpThresholdPercent == 65, $"Expected LucidDreamingMp=65, got {cr.EffectiveLucidDreamingMpThresholdPercent}");
            catRecovery.Click();
            catRecovery.ExpectChecked(false);

            // 5. 复活使用与控制
            catRaise.Click();
            catRaise.ExpectChecked(true);
            if (!cr.AutoRaise)
                session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_raise")).Click();
            Require(cr.AutoRaise, "AutoRaise should be enabled");

            session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("actions.raise_scope"))
                .SelectCombo(App.Loc("actions.raise_scope_all_players"));
            Require(cr.RaiseScope == RaiseTargetScope.AllPlayers, $"Expected RaiseScope=AllPlayers, got {cr.RaiseScope}");

            var initialHardcast = cr.AllowHardcastRaise;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.hardcast_raise")).Click();
            Require(cr.AllowHardcastRaise == !initialHardcast, "AllowHardcastRaise did not flip after click");
            catRaise.Click();
            catRaise.ExpectChecked(false);

            // 6. BossModReborn 联动开关与提前窗滑条
            catBmr.Click();
            catBmr.ExpectChecked(true);
            var initialBmrEnabled = cr.BossModIntegrationEnabled;
            var bmrEnabledCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.bmr_enabled"));
            bmrEnabledCheckbox.Click();
            Require(cr.BossModIntegrationEnabled == !initialBmrEnabled, "BossModIntegrationEnabled did not flip after click");
            bmrEnabledCheckbox.Click();
            Require(cr.BossModIntegrationEnabled == initialBmrEnabled, "BossModIntegrationEnabled did not flip back after second click");

            session.Locate(MainWin, UiWidgetRole.SliderFloat, label: App.Loc("actions.bmr_raidwide_lead")).SetSlider("5.0");
            Require(cr.EffectiveBossModRaidwideLeadMs == 5_000L, $"Expected BmrRaidwideLeadMs=5000, got {cr.EffectiveBossModRaidwideLeadMs}");
            session.Locate(MainWin, UiWidgetRole.SliderFloat, label: App.Loc("actions.bmr_tankbuster_lead")).SetSlider("6.0");
            Require(cr.EffectiveBossModTankbusterLeadMs == 6_000L, $"Expected BmrTankbusterLeadMs=6000, got {cr.EffectiveBossModTankbusterLeadMs}");
            session.Locate(MainWin, UiWidgetRole.SliderFloat, label: App.Loc("actions.bmr_knockback_lead")).SetSlider("4.0");
            Require(cr.EffectiveBossModKnockbackLeadMs == 4_000L, $"Expected BmrKnockbackLeadMs=4000, got {cr.EffectiveBossModKnockbackLeadMs}");

            session.Locate(MainWin, UiWidgetRole.SliderFloat, label: App.Loc("actions.bmr_raidwide_lead")).SetSlider("3.0");
            session.Locate(MainWin, UiWidgetRole.SliderFloat, label: App.Loc("actions.bmr_tankbuster_lead")).SetSlider("4.5");
            session.Locate(MainWin, UiWidgetRole.SliderFloat, label: App.Loc("actions.bmr_knockback_lead")).SetSlider("3.0");
            catBmr.Click();
            catBmr.ExpectChecked(false);

            // 展开动作与道具卡片以截取展开态效果
            catAction.Click();
            catItems.Click();
            session.StepFrame(12);
            session.CaptureWindow(MainWin, "02_actions_module.png");
        });

        session.RecordStep("TargetSelectorModule checkboxes and priority combo", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.target_selector")).Click();
            var ts = session.Configuration.TargetSelector;

            var initialEnabled = ts.Enabled;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.enabled")).Click();
            Require(ts.Enabled == !initialEnabled, "TargetSelector.Enabled did not flip");

            var initialMarkers = ts.PrioritizeAttackMarkers;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.prioritize_attack_markers")).Click();
            Require(ts.PrioritizeAttackMarkers == !initialMarkers, "PrioritizeAttackMarkers did not flip");

            var initialIgnore = ts.ExcludeIgnoreMarkedTargets;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.exclude_ignore_markers")).Click();
            Require(ts.ExcludeIgnoreMarkedTargets == !initialIgnore, "ExcludeIgnoreMarkedTargets did not flip");

            var initialDummies = ts.ExcludeTrainingDummies;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.exclude_training_dummies")).Click();
            Require(ts.ExcludeTrainingDummies == !initialDummies, "ExcludeTrainingDummies did not flip");

            var initialKeep = ts.KeepCurrentTarget;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.keep_current_target")).Click();
            Require(ts.KeepCurrentTarget == !initialKeep, "KeepCurrentTarget did not flip");

            session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("target_selector.priority"))
                .SelectCombo(App.Loc("target_selector.lowest_current_hp"));
            Require(ts.Priority == TargetSelectorPriority.LowestCurrentHp, $"Expected LowestCurrentHp, got {ts.Priority}");

            session.CaptureWindow(MainWin, "03_target_selector.png");
        });

        session.RecordStep("AutomationModule master toggles, tree expansion, and action switches", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.automation")).Click();
            var duty = session.Configuration.DutyActions;

            var initialAuto = duty.AutoUseOccultCrescentActions;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("automation.occult_crescent.enabled")).Click();
            Require(duty.AutoUseOccultCrescentActions == !initialAuto, "AutoUseOccultCrescentActions did not flip");
            // 若总开关被切换为关闭，重新打开以启用下方辅助职业列表进行子项交互测试
            if (!duty.AutoUseOccultCrescentActions)
            {
                session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("automation.occult_crescent.enabled")).Click();
                Require(duty.AutoUseOccultCrescentActions, "AutoUseOccultCrescentActions did not re-enable");
            }

            // 展开第一个辅助职业树节点并切换首个辅助动作开关
            var firstJob = OccultCrescentCatalog.Jobs[0];
            session.Locate(MainWin, UiWidgetRole.TreeNode, label: App.Loc($"automation.phantom_job.{firstJob.RowId}")).Click();
            var firstAction = firstJob.Actions[0];
            var wasEnabled = duty.IsActionEnabled(firstAction.Id);
            session.Locate(MainWin, UiWidgetRole.Checkbox).At(1).Click();
            Require(duty.IsActionEnabled(firstAction.Id) == !wasEnabled, "Phantom action enabled flag did not toggle");

            session.CaptureWindow(MainWin, "04_automation_module.png");

            // 多变技能按动作分组为折叠树，展开首项并切换其启用开关。
            var initialVariantMaster = duty.AutoUseVariantActions;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("automation.variant_dungeon.enabled")).Click();
            Require(duty.AutoUseVariantActions == !initialVariantMaster, "AutoUseVariantActions did not flip");
            if (!duty.AutoUseVariantActions)
            {
                session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("automation.variant_dungeon.enabled")).Click();
                Require(duty.AutoUseVariantActions, "AutoUseVariantActions did not re-enable");
            }

            var firstVariant = VariantActionCatalog.UiActions[0];
            session.CaptureWindow(MainWin, "04a_automation_variant_collapsed.png");
            session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: $"variant-{firstVariant.ActionId}").Click();
            var wasVariantEnabled = duty.IsVariantActionEnabled(firstVariant.SettingsId);
            session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: $"variant-enable-{firstVariant.ActionId}").Click();
            Require(duty.IsVariantActionEnabled(firstVariant.SettingsId) == !wasVariantEnabled,
                "Variant action enabled flag did not toggle");
            if (!duty.IsVariantActionEnabled(firstVariant.SettingsId))
            {
                session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: $"variant-enable-{firstVariant.ActionId}").Click();
                Require(duty.IsVariantActionEnabled(firstVariant.SettingsId), "Variant action did not re-enable");
            }

            session.CaptureWindow(MainWin, "04b_automation_variant_expanded.png");

            // 异闻的限量复活 II 默认不自动消耗，展开复活分组并切换对应的显式开关。
            var raiseVariant = System.Array.Find(VariantActionCatalog.UiActions, action => action.ActionId == 29731);
            session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: $"variant-{raiseVariant.ActionId}").Click();
            var wasLimitedRaiseII = duty.VariantRaiseUseLimitedRaiseII;
            session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: "variant-raise-limited").Click();
            Require(duty.VariantRaiseUseLimitedRaiseII == !wasLimitedRaiseII,
                "VariantRaiseUseLimitedRaiseII did not toggle");
            if (duty.VariantRaiseUseLimitedRaiseII != wasLimitedRaiseII)
            {
                session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: "variant-raise-limited").Click();
                Require(duty.VariantRaiseUseLimitedRaiseII == wasLimitedRaiseII,
                    "VariantRaiseUseLimitedRaiseII did not restore");
            }
        });

        session.RecordStep("OnlineDataModule tabs and source switcher", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.online_data")).Click();

            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##online-data-tabs-1").Click();
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##online-data-tabs-2").Click();
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##online-data-tabs-3").Click();
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##online-data-tabs-0").Click();

            session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##OnlineActionSource")
                .SelectCombo(App.Loc("online_data.tank_death_sentence"));

            session.CaptureWindow(MainWin, "05_online_data.png");
        });

        session.RecordStep("ConfigWindow probe and debug RPC toggles", () =>
        {
            if (!session.MainWindow.SettingsShowing)
                session.MainWindow.ToggleSettings();
            // 设置页分成了多张卡片，比默认窗口高：把主窗口拉高到一屏放得下，最后一张卡片里的开关才在可见范围内。
            session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);
            session.StepFrame(12);

            // 爆发药配置已迁至共通技能页，宿主设置中不再出现
            session.Locate(MainWin, UiWidgetRole.Combo, labelContains: App.Loc("config.potion_dex")).ExpectCount(0);

            session.Locate(MainWin, UiWidgetRole.SliderInt, label: App.Loc("config.dock_icon_size")).SetSlider("64"); // 悬浮图标大小
            Require(session.Configuration.DockIconSize == 64, "Dock icon size did not change");
            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("config.dock_icon_reset")).Click(); // 重置大小
            Require(session.Configuration.DockIconSize == 48, "Dock icon size did not reset to 48");
            session.CaptureWindow(MainWin, "06a_dock_icon_size.png");

            // 最后两张卡片在一屏之外：把鼠标放到内容区上滚轮滚到底（走的就是 UiScroll 的平滑滚动）。
            var mainWin = session.RequireWindow(MainWin);
            session.Input.MoveMouse(mainWin.Pos + new System.Numerics.Vector2(mainWin.Size.X * 0.6f, mainWin.Size.Y * 0.5f));
            session.StepFrame(2);
            for (var notch = 0; notch < 8; notch++)
            {
                session.Input.MouseWheel(-3f);
                session.StepFrame(18);
            }

            var probeBefore = session.Configuration.Probe.Enabled;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("config.probe_enabled")).Click();
            Require(session.Configuration.Probe.Enabled == !probeBefore, "Probe.Enabled did not flip");

            // 打开再关闭 DebugRpc 以验证端口绑定/停止状态文案变化而不残留端口
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("config.debug_rpc_enabled")).Click();
            Require(session.Configuration.DebugRpc.Enabled, "DebugRpc should be enabled after click");

            session.CaptureWindow(MainWin, "06_config_window.png");

            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("config.debug_rpc_enabled")).Click();
            Require(!session.Configuration.DebugRpc.Enabled, "DebugRpc should be disabled after second click");

            session.MainWindow.ToggleSettings();
            session.ArrangeWindow(MainWin, 40f, 40f, 920f, 620f);
            session.StepFrame(2);
        });

        session.RecordStep("About page displays logo, community links, and contributor cards", () =>
        {
            session.OpenedUrls.Clear();
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("main.about")).Click();
            session.StepFrame(18);

            session.Locate(MainWin, UiWidgetRole.Card, idContains: "about-hero").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "about-contributors").ExpectVisible();

            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##about-github").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##about-discord").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##about-afdian").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##about-contributors-all").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##about-contributor-AnotherEnd").Click();

            Require(session.OpenedUrls.Count == 5, $"Expected 5 opened URLs, got {session.OpenedUrls.Count}");
            Require(session.OpenedUrls.Contains(AboutPage.GitHubRepoUrl), "GitHub repo URL was not opened");
            Require(session.OpenedUrls.Contains(AboutPage.DiscordInviteUrl), "Discord invite URL was not opened");
            Require(session.OpenedUrls.Contains(AboutPage.AfdianSponsorUrl), "Afdian sponsor URL was not opened");
            Require(session.OpenedUrls.Contains(AboutPage.ContributorsGraphUrl), "Contributors graph URL was not opened");
            Require(session.OpenedUrls.Contains("https://github.com/AnotherEnd"), "Contributor profile URL was not opened");

            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(16);
            session.CaptureWindow(MainWin, "07_about_page.png");

            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.home")).Click();
            session.StepFrame(4);
        });
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
