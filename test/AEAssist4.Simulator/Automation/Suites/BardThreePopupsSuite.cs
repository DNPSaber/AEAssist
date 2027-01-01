using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Game.ClientState.Keys;

namespace AEAssist4.Simulator.Automation.Suites;

// 套件 3：端到端测试 BardAI 的快捷发射器与三大独立弹窗（Popup 1 图标热键栏 / Popup 2 无圆点胶囊开关栏 / Popup 3 ACR 总览与独立调试窗），
// 并产出单窗特写截图与全工作区组合截图。
internal sealed class BardThreePopupsSuite : IUiTestSuite
{
    private const string MainWin = "AEAssist4##MainWindow";
    private const string Popup1Win = "###acr-overlay-hotkeys";
    private const string Popup2Win = "###acr-overlay-controls";
    private const string Popup3Win = "###acr-hub-ai.bard";
    private const string DebugPopoutWin = "###acr-panel-ai.bard-bard.debug";

    public string Key => "bard";
    public string Title => "BardAI Three Popups & Standalone Debug Panel";

    public void Run(UiTestSession session)
    {
        EnsureBardSelected(session);

        session.RecordStep("First-time non-combat controls onboarding popup customizes overlay once", () =>
        {
            var ui = CurrentBardSession(session);
            var savedEncounter = session.World.Encounter;
            session.Configuration.OverlayControlsOnboardingCompleted = false;
            session.World.SetEncounter(savedEncounter with { InCombat = false });
            SetPaneVisible(ui, "controls", true);
            session.StepFrame(3);
            Require(session.RequireWindow(OverlayControlsOnboardingPopup.WindowId).Visible,
                "Onboarding popup should appear out of combat when not yet completed");
            session.CaptureWindow(OverlayControlsOnboardingPopup.WindowId, "09_controls_onboarding.png");

            session.World.SetEncounter(savedEncounter with { InCombat = true });
            session.StepFrame(2);
            Require(session.TryFindWindow(OverlayControlsOnboardingPopup.WindowId) is not { Visible: true },
                "Onboarding popup must hide during combat");
            Require(!session.Configuration.OverlayControlsOnboardingCompleted,
                "Combat suppression must not mark onboarding as completed");

            session.World.SetEncounter(savedEncounter with { InCombat = false });
            session.StepFrame(2);
            Require(session.RequireWindow(OverlayControlsOnboardingPopup.WindowId).Visible,
                "Onboarding popup should reappear once out of combat");

            session.Locate(OverlayControlsOnboardingPopup.WindowId, UiWidgetRole.Button, idContains: "##onboarding-done").Click();
            session.StepFrame(3);
            Require(session.Configuration.OverlayControlsOnboardingCompleted,
                "Clicking keep-current should mark onboarding completed");
            Require(session.ReadSavedConfiguration()?.OverlayControlsOnboardingCompleted == true,
                "Completed onboarding flag must flush to persisted plugin configuration");
            Require(session.TryFindWindow(OverlayControlsOnboardingPopup.WindowId) is not { Visible: true },
                "Onboarding popup should close after confirmation");
            session.World.SetEncounter(savedEncounter);
        });

        session.RecordStep("Combat and duty transitions filter overlays independently", () =>
        {
            var ui = CurrentBardSession(session);
            var layout = ui.OverlayLayout;
            var encounter = session.World.Encounter;
            var settings = session.Configuration.OverlayVisibility;
            var edit = App.Resolve<HudEditModeService>();
            var editing = edit.IsActive;
            try
            {
                ui.ApplyOverlayLayout(layout with { CapsuleVisible = true, CapsuleCompact = false });
                SetPaneVisible(ui, "controls", true);
                SetPaneVisible(ui, "hotkeys", true);
                session.Configuration.OverlayVisibility = new OverlayVisibilitySettings
                {
                    Controls = OverlayVisibilityMode.CombatOnly,
                    Hotkeys = OverlayVisibilityMode.DutyOnly,
                    Capsule = OverlayVisibilityMode.CombatOrDuty,
                };

                void Check(bool combat, DutyState duty, bool controls, bool hotkeys, bool capsule)
                {
                    session.World.SetEncounter(encounter with { InCombat = combat, DutyState = duty, IsDutyStarted = false });
                    session.StepFrame(24);
                    bool Visible(string id) => session.TryFindWindow(id) is { Visible: true };
                    var state = $"combat={combat}, duty={duty}, editing={edit.IsActive}";
                    Require(Visible(Popup2Win) == controls, $"Wrong controls visibility for {state}");
                    Require(Visible(Popup1Win) == hotkeys, $"Wrong hotkeys visibility for {state}");
                    Require(Visible(CombatRoutine.StatusCapsule.WindowId) == capsule, $"Wrong capsule visibility for {state}");
                }

                edit.Exit();
                Check(false, DutyState.None, false, false, false);
                Check(true, DutyState.None, true, false, true);
                Check(true, DutyState.InProgress, true, true, true);
                Check(false, DutyState.InProgress, false, true, true);
                session.Locate(CombatRoutine.StatusCapsule.WindowId, UiWidgetRole.Button, idContains: "##capsule-settings").Click();
                session.StepFrame(18);
                Require(session.RequireWindow(SettingsDrawer.WindowId).Visible, "Settings should open before leaving duty");
                Check(false, DutyState.None, false, false, false);
                Require(session.TryFindWindow(SettingsDrawer.WindowId) is not { Visible: true }, "Settings must hide with the capsule");
                Require(FindPane(ui.OverlayLayout, "controls").Visible && FindPane(ui.OverlayLayout, "hotkeys").Visible
                    && ui.OverlayLayout.CapsuleVisible, "Automatic hiding changed saved visibility");
                edit.Enter();
                Check(false, DutyState.None, true, true, true);
                Require(session.TryFindWindow(SettingsDrawer.WindowId) is not { Visible: true }, "A hidden drawer must not reopen");
                SetPaneVisible(ui, "hotkeys", false);
                Check(false, DutyState.None, true, false, true);
                edit.Exit();
                Check(true, DutyState.InProgress, true, false, true);
            }
            finally
            {
                edit.SetActive(editing);
                session.Configuration.OverlayVisibility = settings;
                session.World.SetEncounter(encounter);
                ui.ApplyOverlayLayout(layout);
                session.StepFrame(24);
            }
        });

        session.RecordStep("Quick launcher strip toggles Popup 1, Popup 2, Popup 3, and Debug Panel", () =>
        {
            var ui = CurrentBardSession(session);
            // 确保三大弹窗初始均处于可控显隐基线
            ui.ApplyOverlayLayout(ui.OverlayLayout with { HubOpen = false });
            SetPaneVisible(ui, "hotkeys", false);
            SetPaneVisible(ui, "controls", false);
            session.StepFrame(2);

            var hotkeys = session.Locate(MainWin, UiWidgetRole.PillToggle, idContains: "##launch-hotkeys");
            var target = hotkeys.ExpectVisible().Center;
            session.StepFrame(1);
            var nextTarget = hotkeys.ExpectVisible().Center;
            Require(nextTarget == target, $"Hotkey launcher moved between frames from {target} to {nextTarget}");
            hotkeys.ExpectChecked(false);
            hotkeys.Click();
            hotkeys.ExpectChecked(true);
            Require(session.RequireWindow(Popup1Win).Visible, "Popup 1 HotkeyBar should open from quick launcher");

            var controls = session.Locate(MainWin, UiWidgetRole.PillToggle, idContains: "##launch-controls");
            controls.ExpectChecked(false);
            controls.Click();
            controls.ExpectChecked(true);
            Require(session.RequireWindow(Popup2Win).Visible, "Popup 2 ToggleBar should open from quick launcher");

            session.Locate(MainWin, UiWidgetRole.PillToggle, idContains: "##launch-hub").Click();
            Require(ui.OverlayLayout.HubOpen && session.RequireWindow(Popup3Win).Visible, "Popup 3 AcrHub should open from quick launcher");

            // 再测调试面板快捷发射器，打开再关闭后进入专项校验
            session.Locate(MainWin, UiWidgetRole.PillToggle, idContains: "##launch-panel-bard.debug").Click();
            Require(session.RequireWindow(DebugPopoutWin).Visible, "Standalone BardDebugPanel should pop out from launcher");
            session.Locate(MainWin, UiWidgetRole.PillToggle, idContains: "##launch-panel-bard.debug").Click();
            session.StepFrame(2);
            Require(session.TryFindWindow(DebugPopoutWin) is not { Visible: true }, "Standalone BardDebugPanel should close when toggled off");
        });

        session.RecordStep("Popup 1 HotkeyBar: 8 skill/macro tiles, dispatch, and right-click lock context menu", () =>
        {
            var ui = CurrentBardSession(session);
            SetPaneVisible(ui, "hotkeys", true);
            // 关闭总览弹窗避免遮挡
            ui.ApplyOverlayLayout(ui.OverlayLayout with { HubOpen = false });
            session.StepFrame(2);
            session.ArrangeWindow(Popup1Win, 80f, 80f);

            var expectedHotkeys = new[]
            {
                "mit.party.troubadour",
                "util.anti_kb",
                "mit.party.natures_minne",
                "util.cleanse.wardens_paean",
                "bard.potion",
                "bard.emergency_ceasefire",
                "bard.cut_song",
                "bard.restore_defaults",
            };
            foreach (var hk in expectedHotkeys)
                session.Locate(Popup1Win, UiWidgetRole.HotkeyTile, idContains: hk).ExpectVisible();

            // 触发复合宏热键：紧急停火（会写控制项或停手）然后点恢复默认，确保事件链与渲染反馈正常
            session.Locate(Popup1Win, UiWidgetRole.HotkeyTile, idContains: "bard.emergency_ceasefire").Click();
            session.Locate(Popup1Win, UiWidgetRole.HotkeyTile, idContains: "mit.party.troubadour").Click();
            session.Locate(Popup1Win, UiWidgetRole.HotkeyTile, idContains: "bard.restore_defaults").Click();

            // 默认就是锁定的（上面的热键能点就是证明）。抓拍 Popup 1 清晰特写
            Require(FindPane(ui.OverlayLayout, "hotkeys").Locked, "A new hotkeys pane should start locked");
            session.CaptureWindow(Popup1Win, "10_bard_popup1_hotkeys.png");

            // 右键上下文菜单 -> 解锁位置（进入调整位置模式）-> 解锁期间右键仍能打开菜单 -> 锁定位置
            session.Locate(Popup1Win, UiWidgetRole.HotkeyTile).At(0).RightClick();
            session.Locate(role: UiWidgetRole.Selectable, label: App.Loc("combat.overlay_ctx_unlock")).InPopup().Click();
            Require(!FindPane(ui.OverlayLayout, "hotkeys").Locked, "Hotkeys pane should be Unlocked after context menu Unlock");
            session.StepFrame(3);

            session.Locate(Popup1Win, UiWidgetRole.HotkeyTile).At(0).RightClick();
            session.Locate(role: UiWidgetRole.Selectable, label: App.Loc("combat.overlay_ctx_lock")).InPopup().Click();
            Require(FindPane(ui.OverlayLayout, "hotkeys").Locked, "Hotkeys pane should be Locked after context menu Lock");
        });

        session.RecordStep("Popup 2 ToggleBar: no-dot PillToggles flip controls state cleanly", () =>
        {
            var ui = CurrentBardSession(session);
            SetPaneVisible(ui, "controls", true);
            session.StepFrame(2);
            session.ArrangeWindow(Popup2Win, 80f, 260f);

            session.Locate(Popup2Win, UiWidgetRole.PillToggle, label: App.Loc("combat.proactive_attack")).ExpectCount(0); // 主动攻击
            var pills = new[]
            {
                (Key: "dot", Label: App.Loc("ai.bard.short.dot")),
                (Key: "hold_apex", Label: App.Loc("ai.bard.short.hold_apex")),
            };
            // 默认零界面冗余：职业专属开关初始隐藏于浮层，仅保留宿主通用开关可见。
            foreach (var (_, label) in pills)
                session.Locate(Popup2Win, UiWidgetRole.PillToggle, label: label).ExpectCount(0);
            session.Locate(Popup2Win, UiWidgetRole.PillToggle, label: App.Loc("combat.auto_mitigation_short")).ExpectVisible();
            session.Locate(Popup2Win, UiWidgetRole.PillToggle, label: App.Loc("combat.auto_potion_short")).ExpectVisible();

            // 模拟玩家在面板管理中点亮眼睛挂出两个诗人开关，再验证显示与双向翻转。
            ui.ApplyOverlayLayout(OverlayLayoutEdit.Update(ui.OverlayLayout, "controls", p => p with { Hidden = [] }));
            session.StepFrame(2);
            foreach (var (_, label) in pills)
                session.Locate(Popup2Win, UiWidgetRole.PillToggle, label: label).ExpectVisible();

            // 逐个点击诗人自有胶囊，验证 Controls 快照双向翻转
            foreach (var (key, label) in pills)
            {
                var before = ReadBoolControl(ui, key);
                session.Locate(Popup2Win, UiWidgetRole.PillToggle, label: label).Click();
                var after = ReadBoolControl(ui, key);
                Require(after == !before, $"PillToggle '{key}' did not flip control value (before={before}, after={after})");
            }

            // 校验收归宿主的「减伤」与「爆发药」胶囊在浮层可见且可双向翻转宿主开关
            var mitPill = session.Locate(Popup2Win, UiWidgetRole.PillToggle, label: App.Loc("combat.auto_mitigation_short"));
            mitPill.ExpectVisible();
            var mitBefore = session.CombatRoutine.IsAutoMitigationEnabled;
            mitPill.Click();
            Require(session.CombatRoutine.IsAutoMitigationEnabled == !mitBefore, "Host auto-mitigation PillToggle did not flip");

            var potPill = session.Locate(Popup2Win, UiWidgetRole.PillToggle, label: App.Loc("combat.auto_potion_short"));
            potPill.ExpectVisible();
            var potBefore = session.CombatRoutine.IsAutoPotionEnabled;
            potPill.Click();
            Require(session.CombatRoutine.IsAutoPotionEnabled == !potBefore, "Host auto-potion PillToggle did not flip");

            // 恢复为 dot=ON, hold_apex=OFF，宿主减伤/爆发药恢复开启态，同帧展示开启态与关闭态胶囊对比
            ui.SetControl("dot", SettingValue.FromBool(true));
            ui.SetControl("hold_apex", SettingValue.FromBool(false));
            session.CombatRoutine.IsAutoMitigationEnabled = true;
            session.CombatRoutine.IsAutoPotionEnabled = true;
            // 鼠标挪开、等翻转动效（约 0.55 秒）放完再截静态图。
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(45);

            session.CaptureWindow(Popup2Win, "11_bard_popup2_controls.png");

            // 再翻一次并在动效中途截全屏：核对扩散描边与粒子是否贴着胶囊边缘、跟着窗口走。
            session.ArrangeWindow(Popup2Win, 820f, 600f);
            session.StepFrame(2);
            ui.SetControl("hold_apex", SettingValue.FromBool(true));
            session.StepFrame(8);
            session.CaptureFullViewport("11b_bard_popup2_toggle_fx.png", auditLayout: false);
            ui.SetControl("hold_apex", SettingValue.FromBool(false));
            session.StepFrame(45);
            session.CaptureFullViewport("11c_bard_popup2_clean.png", auditLayout: false);

            // 调整位置时没有单独的抓手：按住面板上的空白处（这里是标题那一行）拖，窗口和里面的开关一起挪同样的距离；
            // 开关本身照常能点（下面单独验证），不会被拖动区挡住。
            ui.ApplyOverlayLayout(OverlayLayoutEdit.Update(ui.OverlayLayout, "controls", p => p with { Locked = false }));
            session.StepFrame(12);
            session.CaptureFullViewport("11c2_bard_popup2_unlocked.png", auditLayout: false);
            var dotPill = session.Locate(Popup2Win, UiWidgetRole.PillToggle, label: App.Loc("ai.bard.short.dot"));
            var dotRect = dotPill.ExpectVisible();
            var handleCenter = new System.Numerics.Vector2(dotRect.Center.X, dotPill.ResolveOne().Min.Y - 9f);
            var dotBefore = dotPill.ResolveOne().Checked;
            var windowBefore = session.RequireWindow(Popup2Win).Pos;
            var pillBefore = dotPill.ResolveOne().Min;
            session.Input.MoveMouse(handleCenter);
            session.StepFrame(2);
            session.Input.MouseButton(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left, true);
            session.StepFrame(2);
            session.Input.MoveMouse(handleCenter + new System.Numerics.Vector2(60f, 30f));
            session.StepFrame(3);
            session.Input.MouseButton(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left, false);
            session.StepFrame(3);
            var windowDelta = session.RequireWindow(Popup2Win).Pos - windowBefore;
            var pillDelta = session.Locate(Popup2Win, UiWidgetRole.PillToggle, label: App.Loc("ai.bard.short.dot")).ResolveOne().Min - pillBefore;
            Require(windowDelta == new System.Numerics.Vector2(60f, 30f), $"Dragging the unlocked pane moved the window by {windowDelta}, expected <60, 30>");
            Require(pillDelta == windowDelta, $"Toggles moved by {pillDelta} but the window moved by {windowDelta}");
            Require(dotPill.ResolveOne().Checked == dotBefore, "Dragging an unlocked pane flipped a toggle");
            // 调整位置开着时开关仍然点得动：点一下翻转，再点一下翻回来。
            dotPill.Click();
            session.StepFrame(3);
            Require(dotPill.ResolveOne().Checked != dotBefore, "Toggles must stay clickable while positions are being adjusted");
            dotPill.Click();
            session.StepFrame(3);
            Require(dotPill.ResolveOne().Checked == dotBefore, "Toggle did not flip back on the second click while adjusting");
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.ArrangeWindow(Popup2Win, 820f, 600f);
            session.StepFrame(2);
            // 锁定后的日常样子：没有标题栏和描边，只剩内容。
            ui.ApplyOverlayLayout(OverlayLayoutEdit.Update(ui.OverlayLayout, "controls", p => p with { Locked = true, X = 820f, Y = 600f }));
            session.StepFrame(3);
            session.CaptureFullViewport("11d_bard_popup2_locked.png", auditLayout: false);
            session.ArrangeWindow(Popup2Win, 80f, 260f);
            session.StepFrame(2);
        });

        session.RecordStep("Status capsule: state, pause/resume, drag, quick panel", () =>
        {
            var ui = CurrentBardSession(session);
            const string CapsuleWin = "###aeassist-status-capsule";
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            // 把胶囊、热键面板、开关面板摆到一块空地上，方便整体核对间距与对齐。
            var before = ui.OverlayLayout;
            static OverlayLayout Arrange(OverlayLayout layout, bool locked)
            {
                layout = OverlayLayoutEdit.Update(layout, "hotkeys", p => p with { X = 760f, Y = 590f, Locked = locked });
                layout = OverlayLayoutEdit.Update(layout, "controls", p => p with { X = 760f, Y = 700f, Locked = locked });
                return OverlayLayoutEdit.SetCapsulePosition(layout, 760f, 490f);
            }

            void DragCapsule(System.Numerics.Vector2 delta)
            {
                var grab = session.RequireWindow(CapsuleWin).Pos + new System.Numerics.Vector2(70f, 24f);
                session.Input.MoveMouse(grab);
                session.StepFrame(2);
                session.Input.MouseButton(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left, true);
                session.StepFrame(2);
                session.Input.MoveMouse(grab + delta);
                session.StepFrame(3);
                session.Input.MouseButton(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left, false);
                session.StepFrame(3);
            }

            ui.ApplyOverlayLayout(Arrange(ui.OverlayLayout, locked: false));
            session.StepFrame(4);
            var attack = session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-proactive-attack");
            var attackBefore = session.CombatRoutine.IsProactiveAttackEnabled;
            attack.ExpectChecked(attackBefore);
            attack.Click();
            attack.ExpectChecked(!attackBefore);
            Require(session.Configuration.CombatRoutine.ProactiveAttackEnabled == !attackBefore, "Capsule did not update attack permission");
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(16);
            session.Locate(MainWin, UiWidgetRole.PillToggle, idContains: "##proactive-attack").ExpectChecked(!attackBefore);
            session.CaptureFullViewport("19a_capsule_running.png", auditLayout: false);
            ui.ApplyOverlayLayout(Arrange(ui.OverlayLayout, locked: true));
            session.StepFrame(4);
            session.CaptureFullViewport("19d_islands_locked.png", auditLayout: false);
            ui.ApplyOverlayLayout(Arrange(ui.OverlayLayout, locked: false));
            session.StepFrame(2);

            // 暂停：按钮换成"继续运行"，再点一次回到运行。
            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-toggle").Click();
            session.StepFrame(3);
            session.Locate(CapsuleWin, UiWidgetRole.Button, label: App.Loc("combat.capsule_resume")).ExpectVisible();
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(3);
            attack.ExpectChecked(!attackBefore);
            attack.Click();
            attack.ExpectChecked(attackBefore);
            Require(session.CombatRoutine.IsPaused && session.CombatRoutine.IsProactiveAttackEnabled == attackBefore,
                "Changing attack permission must not resume a paused rotation");
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(16);
            session.CaptureFullViewport("19b_capsule_paused.png", auditLayout: false);

            var fold = session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-fold");
            fold.Click();
            session.StepFrame(24);
            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-stop").Click();
            session.StepFrame(4);
            attack.Click();
            attack.ExpectChecked(!attackBefore);
            Require(session.CombatRoutine.IsStopped && !session.CombatRoutine.IsEnabled,
                "Changing attack permission must not start a stopped rotation");
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(16);
            session.CaptureFullViewport("19b_capsule_stopped_compact.png", auditLayout: false);
            CheckCompactItems(session);
            CheckCompactToggle(session);
            attack.Click();
            attack.ExpectChecked(attackBefore);
            fold.Click();
            session.StepFrame(24);
            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-toggle").Click();
            session.StepFrame(3);
            session.Locate(CapsuleWin, UiWidgetRole.Button, label: App.Loc("combat.state_pause")).ExpectVisible();

            // 按住胶囊上没有按钮的地方拖：窗口跟着走，松手后位置写进布局。
            var capsuleBefore = session.RequireWindow(CapsuleWin).Pos;
            DragCapsule(new System.Numerics.Vector2(40f, 20f));
            var capsuleDelta = session.RequireWindow(CapsuleWin).Pos - capsuleBefore;
            Require(capsuleDelta == new System.Numerics.Vector2(40f, 20f), $"Dragging the capsule moved it by {capsuleDelta}, expected <40, 20>");
            var stored = CurrentBardSession(session).OverlayLayout;
            Require(stored.CapsuleX == capsuleBefore.X + 40f && stored.CapsuleY == capsuleBefore.Y + 20f,
                $"Capsule position was not saved: {stored.CapsuleX}, {stored.CapsuleY}");

            // 普通锁定状态不建立拖动区：窗口与存档坐标都不能变化；HUD 编辑是显式临时解锁，可拖动且保留锁。
            ui.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsulePositionLocked(ui.OverlayLayout, true));
            session.StepFrame(3);
            var lockedBefore = session.RequireWindow(CapsuleWin).Pos;
            DragCapsule(new System.Numerics.Vector2(40f, 20f));
            Require(session.RequireWindow(CapsuleWin).Pos == lockedBefore, "Position-locked capsule moved outside HUD editing");
            Require(ui.OverlayLayout.CapsuleX == lockedBefore.X && ui.OverlayLayout.CapsuleY == lockedBefore.Y,
                "Position-locked capsule drag changed stored coordinates");

            var hudEdit = App.Resolve<HudEditModeService>();
            var previousHud = (hudEdit.IsActive, hudEdit.SnapToGrid);
            try
            {
                hudEdit.SnapToGrid = false;
                hudEdit.Enter();
                session.StepFrame(12);
                DragCapsule(new System.Numerics.Vector2(40f, 20f));
                var expected = lockedBefore + new System.Numerics.Vector2(40f, 20f);
                Require(session.RequireWindow(CapsuleWin).Pos == expected, "HUD editing did not explicitly unlock capsule dragging");
                Require(ui.OverlayLayout.CapsulePositionLocked
                    && ui.OverlayLayout.CapsuleX == expected.X && ui.OverlayLayout.CapsuleY == expected.Y,
                    "HUD capsule drag must save coordinates without clearing the position lock");
            }
            finally
            {
                hudEdit.SetActive(previousHud.IsActive);
                hudEdit.SnapToGrid = previousHud.SnapToGrid;
                session.StepFrame(3);
            }
            ui.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsulePositionLocked(ui.OverlayLayout, false));
            session.StepFrame(2);

            // 快捷面板：出现在胶囊下方。
            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-quick").Click();
            session.StepFrame(14);
            session.CaptureFullViewport("19c_capsule_quick.png", auditLayout: false);

            // 回归：在快捷面板里把一块浮层关掉、再打开，再解锁、再锁定——每一步之后快捷面板都必须还在。
            // 它曾经是 ImGui 弹出层：重新显示浮层时新窗口抢走焦点，弹出层就被关掉了（只测了"关"，没测"开"）。
            const string QuickWin = "###aeassist-capsule-quick";
            foreach (var expectVisible in new[] { false, true })
            {
                session.Locate(null, UiWidgetRole.Button, label: App.Loc("combat.capsule_pane_hotkeys"), idContains: "##quick-pane").Click();
                session.StepFrame(14);
                Require(FindPane(CurrentBardSession(session).OverlayLayout, "hotkeys").Visible == expectVisible,
                    $"Hotkey pane visibility should be {expectVisible} after clicking its quick-panel button");
                Require(session.TryFindWindow(QuickWin) is { Visible: true },
                    $"Quick panel closed itself after setting the hotkey pane visible={expectVisible}");
            }

            foreach (var _ in new[] { 0, 1 })
            {
                session.Locate(null, UiWidgetRole.Button, idContains: "##quick-lock").Click();
                session.StepFrame(14);
                Require(session.TryFindWindow(QuickWin) is { Visible: true }, "Quick panel closed itself after toggling the position lock");
            }

            // 再点一次"快捷"收起（带淡出，等动画放完）。
            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-quick").Click();
            session.StepFrame(20);
            Require(session.TryFindWindow(QuickWin) is not { Visible: true }, "Quick panel should close when its button is clicked again");

            // 点到别处就收起：先点游戏画面空白处，再点另一扇窗口（开关面板的垫底），两种都要收。
            var hotkeysForClick = session.RequireWindow(Popup1Win);
            foreach (var elsewhere in new[]
                     {
                         new System.Numerics.Vector2(1400f, 880f),
                         hotkeysForClick.Pos + new System.Numerics.Vector2(3f, 3f),
                     })
            {
                session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-quick").Click();
                session.StepFrame(20);
                Require(session.TryFindWindow(QuickWin) is { Visible: true }, "Quick panel should open from its button");
                session.Input.MoveMouse(elsewhere);
                session.StepFrame(2);
                session.Input.MouseButton(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left, true);
                session.StepFrame(1);
                session.Input.MouseButton(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left, false);
                session.StepFrame(20);
                Require(session.TryFindWindow(QuickWin) is not { Visible: true }, $"Quick panel should close after a click elsewhere at {elsewhere}");
            }

            // 精简模式联动隐藏其他浮层：开关双向翻转且快捷面板不关闭；
            // 构造混合可见态（热键关、开关开、独立面板弹出），收成精简模式只留状态胶囊，展开后按原样恢复。
            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-quick").Click();
            session.StepFrame(20);
            foreach (var expectLinked in new[] { true, false, true })
            {
                session.Locate(null, UiWidgetRole.Button, idContains: "##quick-compact-hide").Click();
                session.StepFrame(14);
                Require(CurrentBardSession(session).OverlayLayout.CapsuleCompactHidesOverlays == expectLinked,
                    $"Compact-hides-overlays should be {expectLinked} after clicking quick panel toggle");
                Require(session.TryFindWindow(QuickWin) is { Visible: true },
                    "Quick panel closed itself after toggling compact-hides-overlays");
            }

            var mixedUi = CurrentBardSession(session);
            SetPaneVisible(mixedUi, "hotkeys", false);
            SetPaneVisible(mixedUi, "controls", true);
            var withDebug = OverlayLayoutEdit.SetStandalonePanelVisible(mixedUi.OverlayLayout, "bard.debug", true);
            withDebug = OverlayLayoutEdit.UpdateStandalonePanel(withDebug, "bard.debug", static p => p with { PoppedOut = true, Visible = true });
            mixedUi.ApplyOverlayLayout(withDebug);
            session.StepFrame(20);
            Require(session.TryFindWindow(Popup1Win) is not { Visible: true }, "Hotkeys pane should stay hidden before compact link check");
            Require(session.TryFindWindow(Popup2Win) is { Visible: true }, "Controls pane should be visible before compact link check");
            Require(session.TryFindWindow(DebugPopoutWin) is { Visible: true }, "Standalone panel should be visible before compact link check");

            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-fold").Click();
            session.StepFrame(24);
            Require(session.TryFindWindow(CapsuleWin) is { Visible: true }, "Status capsule must stay visible in compact mode");
            Require(CurrentBardSession(session).OverlayLayout.CapsuleCompact, "CapsuleCompact should be true after folding");
            Require(session.TryFindWindow(Popup2Win) is not { Visible: true }, "Controls pane should hide when collapsing with link enabled");
            Require(session.TryFindWindow(DebugPopoutWin) is not { Visible: true }, "Standalone panel should hide when collapsing with link enabled");
            var duringCompact = CurrentBardSession(session).OverlayLayout;
            Require(!FindPane(duringCompact, "hotkeys").Visible && FindPane(duringCompact, "controls").Visible,
                "Compact link must not mutate stored pane Visible flags");
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(4);
            session.CaptureFullViewport("19e_capsule_compact_hide_overlays.png", auditLayout: false);

            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-fold").Click();
            session.StepFrame(24);
            Require(!CurrentBardSession(session).OverlayLayout.CapsuleCompact, "CapsuleCompact should be false after expanding");
            Require(session.TryFindWindow(Popup1Win) is not { Visible: true }, "Hotkeys pane hidden beforehand must stay hidden after expanding");
            Require(session.TryFindWindow(Popup2Win) is { Visible: true }, "Controls pane should restore after expanding");
            Require(session.TryFindWindow(DebugPopoutWin) is { Visible: true }, "Standalone panel should restore after expanding");

            // 实时决策提示胶囊：触发示例后应出现在状态胶囊下方，快捷面板展开时避让隐藏，关闭开关后立即收起。
            const string ActivityWin = "###aeassist-activity-capsule";
            var activityUi = CurrentBardSession(session);
            activityUi.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleActivityVisible(activityUi.OverlayLayout, true));
            session.CombatRoutine.TriggerActivityPreview();
            session.StepFrame(20);
            var activityWindow = session.RequireWindow(ActivityWin);
            var anchorWindow = session.RequireWindow(CapsuleWin);
            Require(activityWindow.Visible && activityWindow.Pos.Y > anchorWindow.Pos.Y,
                "Activity capsule should appear below the status capsule after triggering preview");
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(4);
            session.CaptureFullViewport("19f_capsule_activity.png", auditLayout: false);

            // 打开快捷面板时提示胶囊应自动避让收起，关闭快捷面板后仍在 TTL 内恢复可见。
            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-quick").Click();
            session.StepFrame(20);
            Require(session.TryFindWindow(ActivityWin) is not { Visible: true },
                "Activity capsule should hide while the quick panel is open");
            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-quick").Click();
            session.StepFrame(20);

            // 关闭显示开关后隐藏，再恢复默认开启。
            activityUi.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleActivityVisible(CurrentBardSession(session).OverlayLayout, false));
            session.StepFrame(20);
            Require(session.TryFindWindow(ActivityWin) is not { Visible: true },
                "Activity capsule should stay hidden when CapsuleActivityVisible is false");
            activityUi.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleActivityVisible(CurrentBardSession(session).OverlayLayout, true));
            session.StepFrame(2);

            // 验证状态胶囊缩放与 0% 背景不透明度：高度应随缩放单调变化，且零布局错误。
            var normalCapsuleHeight = session.RequireWindow(CapsuleWin).Size.Y;
            var scaledUi = CurrentBardSession(session);
            scaledUi.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleBackgroundAlpha(
                OverlayLayoutEdit.SetCapsuleScale(scaledUi.OverlayLayout, 1.3f),
                0f));
            session.StepFrame(4);
            var largeCapsuleHeight = session.RequireWindow(CapsuleWin).Size.Y;
            Require(largeCapsuleHeight > normalCapsuleHeight + 2f,
                $"Scaled-up capsule height ({largeCapsuleHeight}) should exceed normal ({normalCapsuleHeight})");

            scaledUi.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleScale(CurrentBardSession(session).OverlayLayout, 0.75f));
            session.StepFrame(4);
            var smallCapsuleHeight = session.RequireWindow(CapsuleWin).Size.Y;
            Require(smallCapsuleHeight < normalCapsuleHeight - 2f,
                $"Scaled-down capsule height ({smallCapsuleHeight}) should be smaller than normal ({normalCapsuleHeight})");

            scaledUi.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleBackgroundAlpha(
                OverlayLayoutEdit.SetCapsuleScale(CurrentBardSession(session).OverlayLayout, StatusCapsuleSettings.DefaultScale),
                StatusCapsuleSettings.DefaultBackgroundAlpha));
            session.StepFrame(2);

            var cleanupUi = CurrentBardSession(session);
            var cleaned = OverlayLayoutEdit.SetCapsuleCompactHidesOverlays(cleanupUi.OverlayLayout, false);
            cleaned = OverlayLayoutEdit.UpdateStandalonePanel(cleaned, "bard.debug", static p => p with { PoppedOut = false, Visible = false });
            cleanupUi.ApplyOverlayLayout(cleaned);
            session.StepFrame(2);

            // 把两块面板放回原处，后面的步骤照旧。
            var restored = CurrentBardSession(session).OverlayLayout;
            foreach (var pane in before.Panes)
                restored = OverlayLayoutEdit.Update(restored, pane.PaneKey, p => p with { Visible = pane.Visible, X = pane.X, Y = pane.Y, Locked = pane.Locked });
            CurrentBardSession(session).ApplyOverlayLayout(restored);
            session.StepFrame(2);
        });
        session.RecordStep("Quick panel opener row & settings drawer: modified marks, per-item reset, search", () =>
        {
            var ui = CurrentBardSession(session);
            const string CapsuleWin = "###aeassist-status-capsule";
            const string DrawerWin = "###aeassist-settings-drawer";
            var parked = new System.Numerics.Vector2(700f, 860f);
            var holdApex = App.Loc("ai.bard.hold_apex");
            var before = ui.OverlayLayout;
            ui.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsulePosition(ui.OverlayLayout, 420f, 120f));
            session.StepFrame(3);

            // 快捷面板的"起手"、"时间轴"与"副本模式"：先确保帧快照已反映当前副本，再校验自动高难/日常展示与三态双向切换。
            session.AdvanceWorld(ticks: 1, stepMs: 100);
            session.Locate(CapsuleWin, UiWidgetRole.Button, idContains: "##capsule-quick").Click();
            session.StepFrame(4);
            var defaultOpener = App.Loc("ai.bard.opener.3g100"); // 3G100：第 3 个 GCD 开双团辅
            var alternateOpener = App.Loc("ai.bard.opener.2g100"); // 2G100：第 2 个 GCD 开双团辅
            var quickOpener = session.Locate(null, UiWidgetRole.Button, idContains: "##quick-opener");
            quickOpener.WithLabel(UiText.MiddleEllipsis(defaultOpener, 24)).ExpectVisible();
            session.Locate(null, UiWidgetRole.Button, idContains: "##quick-timeline").ExpectVisible();
            session.Locate(null, UiWidgetRole.Button, label: App.Loc("combat.duty_mode.auto_high_end"), idContains: "##quick-duty-mode").ExpectVisible();
            session.Input.MoveMouse(parked);
            session.StepFrame(2);
            session.CaptureFullViewport("20a_quick_panel.png", auditLayout: false);

            // 自动模式下切换世界副本性质：高难 -> 日常 -> 高难，快捷面板按钮文本应实时反映识别结果。
            var savedEncounter = session.World.Encounter;
            session.World.SetEncounter(savedEncounter with { IsHighEndDuty = false });
            session.AdvanceWorld(ticks: 1, stepMs: 100);
            session.Locate(null, UiWidgetRole.Button, label: App.Loc("combat.duty_mode.auto_casual"), idContains: "##quick-duty-mode").ExpectVisible();
            session.World.SetEncounter(savedEncounter);
            session.AdvanceWorld(ticks: 1, stepMs: 100);
            session.Locate(null, UiWidgetRole.Button, label: App.Loc("combat.duty_mode.auto_high_end"), idContains: "##quick-duty-mode").ExpectVisible();

            // 快捷面板切换副本模式：自动 -> 高难 -> 日常 -> 自动。
            session.Locate(null, UiWidgetRole.Button, idContains: "##quick-duty-mode").Click();
            session.StepFrame(4);
            session.CaptureFullViewport("20b2_quick_duty_mode_options.png", auditLayout: false);
            session.Locate(null, UiWidgetRole.Selectable, label: App.Loc("combat.duty_mode.high_end")).InPopup().Click();
            session.StepFrame(3);
            Require(session.CombatRoutine.DutyMode == CombatDutyMode.HighEnd, $"Expected DutyMode=HighEnd, got {session.CombatRoutine.DutyMode}");
            session.Locate(null, UiWidgetRole.Button, label: App.Loc("combat.duty_mode.high_end"), idContains: "##quick-duty-mode").ExpectVisible();

            session.Locate(null, UiWidgetRole.Button, idContains: "##quick-duty-mode").Click();
            session.StepFrame(4);
            session.Locate(null, UiWidgetRole.Selectable, label: App.Loc("combat.duty_mode.casual")).InPopup().Click();
            session.StepFrame(3);
            Require(session.CombatRoutine.DutyMode == CombatDutyMode.Casual, $"Expected DutyMode=Casual, got {session.CombatRoutine.DutyMode}");
            session.Locate(null, UiWidgetRole.Button, label: App.Loc("combat.duty_mode.casual"), idContains: "##quick-duty-mode").ExpectVisible();

            session.Locate(null, UiWidgetRole.Button, idContains: "##quick-duty-mode").Click();
            session.StepFrame(4);
            session.Locate(null, UiWidgetRole.Selectable, label: App.Loc("combat.duty_mode.auto")).InPopup().Click();
            session.StepFrame(3);
            Require(session.CombatRoutine.DutyMode == CombatDutyMode.Auto, $"Expected DutyMode=Auto, got {session.CombatRoutine.DutyMode}");
            session.Locate(null, UiWidgetRole.Button, label: App.Loc("combat.duty_mode.auto_high_end"), idContains: "##quick-duty-mode").ExpectVisible();

            // 快捷面板切换队内位置：默认 (D3) -> D4 (临时) -> 跟随职业偏好 (D3)。
            var initialPosLabel = App.Loc("combat.party_position.default_quick", "D3");
            session.Locate(null, UiWidgetRole.Button, label: initialPosLabel, idContains: "##quick-party-position").ExpectVisible();
            session.Locate(null, UiWidgetRole.Button, idContains: "##quick-party-position").Click();
            session.StepFrame(4);
            session.Locate(null, UiWidgetRole.Selectable, label: "D4").InPopup().Click();
            session.StepFrame(3);
            Require(session.CombatRoutine.PartyPositionOverride == PartyPosition.D4 && session.CombatRoutine.PartyPosition == PartyPosition.D4,
                $"Expected PartyPositionOverride=D4, got {session.CombatRoutine.PartyPositionOverride} / {session.CombatRoutine.PartyPosition}");
            session.Locate(null, UiWidgetRole.Button, label: App.Loc("combat.party_position.override_quick", "D4"), idContains: "##quick-party-position").ExpectVisible();

            session.Locate(null, UiWidgetRole.Button, idContains: "##quick-party-position").Click();
            session.StepFrame(4);
            session.Locate(null, UiWidgetRole.Selectable, label: App.Loc("combat.party_position.default_option", "D3")).InPopup().Click();
            session.StepFrame(3);
            Require(session.CombatRoutine.PartyPositionOverride is null && session.CombatRoutine.PartyPosition == PartyPosition.D3,
                $"Expected PartyPosition restored to D3 preference, got {session.CombatRoutine.PartyPositionOverride} / {session.CombatRoutine.PartyPosition}");
            session.Locate(null, UiWidgetRole.Button, label: initialPosLabel, idContains: "##quick-party-position").ExpectVisible();

            quickOpener.Click();
            session.StepFrame(4);
            session.CaptureFullViewport("20b_quick_opener_options.png", auditLayout: false);
            session.Locate(null, UiWidgetRole.Selectable, label: defaultOpener).InPopup().ExpectVisible();
            session.Locate(null, UiWidgetRole.Selectable, label: alternateOpener).InPopup().Click();
            session.StepFrame(3);
            var picked = CurrentBardSession(session).Snapshot.Controls.Read("opener", SettingValueKind.OptionKey);
            Require(picked.Kind == SettingReadStatus.Found && picked.Value.Text == "2g100",
                $"Quick panel opener pick did not apply, got '{picked.Value.Text}'");
            quickOpener.WithLabel(UiText.MiddleEllipsis(alternateOpener, 24)).ExpectVisible();

            // "全部设置"：快捷面板收起，设置面板贴着胶囊展开——胶囊在屏幕上半部，下方放得下，于是往下展开、左边缘与胶囊对齐。
            session.Locate(null, UiWidgetRole.Button, idContains: "##quick-settings").Click();
            session.StepFrame(30);
            var drawer = session.RequireWindow(DrawerWin);
            var capsuleNow = session.RequireWindow(CapsuleWin);
            var viewportSize = Dalamud.Bindings.ImGui.ImGui.GetMainViewport().Size;
            Require(drawer.Size.X == 460f && drawer.Size.Y <= 620f && drawer.Size.Y >= 320f, $"Settings panel size is {drawer.Size}, expected 460 wide and 320..620 tall");
            Require(drawer.Pos.Y >= capsuleNow.Pos.Y + capsuleNow.Size.Y - 1f && drawer.Pos.Y <= capsuleNow.Pos.Y + capsuleNow.Size.Y + 24f,
                $"Settings panel top is {drawer.Pos.Y}, expected just below the capsule bottom {capsuleNow.Pos.Y + capsuleNow.Size.Y}");
            Require(MathF.Abs(drawer.Pos.X - capsuleNow.Pos.X) <= 24f, $"Settings panel left is {drawer.Pos.X}, expected aligned with the capsule left {capsuleNow.Pos.X}");
            Require(drawer.Pos.X >= 0f && drawer.Pos.Y >= 0f && drawer.Pos.X + drawer.Size.X <= viewportSize.X && drawer.Pos.Y + drawer.Size.Y <= viewportSize.Y,
                $"Settings panel {drawer.Pos} {drawer.Size} leaves the viewport {viewportSize}");
            session.CaptureFullViewport("20c0_settings_below_capsule.png", auditLayout: false);

            // 胶囊拖到屏幕右下角：下面放不下，面板改成往上展开，并且右对齐，仍然整个留在游戏窗口里。
            CurrentBardSession(session).ApplyOverlayLayout(OverlayLayoutEdit.SetCapsulePosition(CurrentBardSession(session).OverlayLayout, 980f, 830f));
            session.StepFrame(6);
            drawer = session.RequireWindow(DrawerWin);
            capsuleNow = session.RequireWindow(CapsuleWin);
            Require(drawer.Pos.Y + drawer.Size.Y <= capsuleNow.Pos.Y + 1f, $"Settings panel bottom {drawer.Pos.Y + drawer.Size.Y} should sit above the capsule top {capsuleNow.Pos.Y}");
            Require(drawer.Pos.X >= 0f && drawer.Pos.Y >= 0f && drawer.Pos.X + drawer.Size.X <= viewportSize.X,
                $"Settings panel {drawer.Pos} {drawer.Size} leaves the viewport {viewportSize}");
            session.CaptureFullViewport("20c1_settings_above_capsule.png", auditLayout: false);
            CurrentBardSession(session).ApplyOverlayLayout(OverlayLayoutEdit.SetCapsulePosition(CurrentBardSession(session).OverlayLayout, 420f, 120f));
            session.StepFrame(6);

            // 刚才换过的起手算"改过"：计数为 1，行上有恢复按钮。
            var modifiedLabel = App.Loc("combat.drawer_only_modified", 1); // 只看改过的 1
            var modified = session.Locate(DrawerWin, UiWidgetRole.Button, label: modifiedLabel, idContains: "##drawer-only-modified").ExpectVisible();
            var changelog = session.Locate(DrawerWin, UiWidgetRole.Tab, idContains: "##drawer-tabs-3").ExpectVisible();
            RequireSeparate(changelog, modified);
            session.Locate(DrawerWin, UiWidgetRole.Button, label: App.Loc("ai.bard.opener"), idContains: "##reset").ExpectVisible();

            // 确认恢复默认时，较长的按钮不能盖住左侧入口，点其他控件应取消确认。
            var resetAll = session.Locate(DrawerWin, UiWidgetRole.Button, idContains: "##drawer-reset-all");
            var resetLabel = App.Loc("combat.reset_defaults"); // 恢复本页默认值
            var initialReset = resetAll.WithLabel(resetLabel).ExpectVisible();
            resetAll.Click();
            var confirmReset = resetAll.WithLabel(App.Loc("combat.reset_defaults_confirm")).ExpectVisible(); // 再点一次确认恢复默认
            Require(confirmReset.Min.Y == initialReset.Min.Y, "Reset button changed rows on confirmation");
            RequireSeparate(session.Locate(DrawerWin, UiWidgetRole.Button, idContains: "##drawer-open-main").ExpectVisible(), confirmReset);
            RequireSeparate(session.Locate(DrawerWin, UiWidgetRole.Button, idContains: "##drawer-open-config").ExpectVisible(), confirmReset);
            session.CaptureWindow(DrawerWin, "20c2_drawer_confirm_reset.png");

            // 拨一个开关：计数变 2；只看改过的时只剩这一个开关。
            session.Locate(DrawerWin, UiWidgetRole.Checkbox, label: holdApex).ExpectChecked(false);
            session.Locate(DrawerWin, UiWidgetRole.Checkbox, label: holdApex).Click();
            session.StepFrame(14);
            resetAll.WithLabel(resetLabel).ExpectVisible();
            session.Locate(DrawerWin, UiWidgetRole.Checkbox, label: holdApex).ExpectChecked(true);
            session.Input.MoveMouse(parked);
            session.StepFrame(2);
            session.CaptureWindow(DrawerWin, "20c_drawer_modified.png");
            session.Locate(DrawerWin, UiWidgetRole.Button, label: App.Loc("combat.drawer_only_modified", 2)).Click();
            session.StepFrame(3);
            session.Locate(DrawerWin, UiWidgetRole.Checkbox).ExpectCount(1);
            session.Input.MoveMouse(parked);
            session.StepFrame(2);
            session.CaptureWindow(DrawerWin, "20d_drawer_only_modified.png");
            session.Locate(DrawerWin, UiWidgetRole.Button, label: App.Loc("combat.drawer_only_modified", 2)).Click();
            session.StepFrame(3);

            // 单项恢复：两项各点一次恢复按钮，值回到默认，计数归零。
            session.Locate(DrawerWin, UiWidgetRole.Button, label: holdApex, idContains: "##reset").Click();
            session.StepFrame(3);
            session.Locate(DrawerWin, UiWidgetRole.Checkbox, label: holdApex).ExpectChecked(false);
            session.Locate(DrawerWin, UiWidgetRole.Button, label: App.Loc("ai.bard.opener"), idContains: "##reset").Click();
            session.StepFrame(3);
            var restoredOpener = CurrentBardSession(session).Snapshot.Controls.Read("opener", SettingValueKind.OptionKey);
            Require(restoredOpener.Kind == SettingReadStatus.Found && restoredOpener.Value.Text == "3g100",
                $"Per-item reset did not restore opener=3g100, got '{restoredOpener.Value.Text}'");
            session.Locate(DrawerWin, UiWidgetRole.Button, label: App.Loc("combat.drawer_only_modified", 0)).ExpectVisible();
            session.Locate(DrawerWin, UiWidgetRole.Button, idContains: "##reset").ExpectCount(0);

            // 搜索：只留下标题、说明或分段里含关键字的设置。
            session.Locate(DrawerWin, UiWidgetRole.TextInput, idContains: "##drawer-search").Click();
            session.StepFrame(2);
            session.Input.TypeText(holdApex);
            session.StepFrame(3);
            session.Locate(DrawerWin, UiWidgetRole.Checkbox).ExpectCount(1);
            session.Locate(DrawerWin, UiWidgetRole.Checkbox, label: holdApex).ExpectVisible();
            session.Input.MoveMouse(parked);
            session.StepFrame(2);
            session.CaptureWindow(DrawerWin, "20e_drawer_search.png");

            // 热键、外观、日志都收在面板里：切页签时面板变宽，不另开 ACR 总览窗口，也不伸出游戏窗口。
            session.Locate(DrawerWin, UiWidgetRole.Tab, idContains: "##drawer-tabs-1").Click();
            session.StepFrame(60);
            drawer = session.RequireWindow(DrawerWin);
            Require(drawer.Size.X == 560f, $"Expected hotkey settings width 560, got {drawer.Size.X}");
            Require(drawer.Pos.X >= 0f && drawer.Pos.X + drawer.Size.X <= viewportSize.X, $"Widened settings panel {drawer.Pos} {drawer.Size} leaves the viewport {viewportSize}");
            Require(!CurrentBardSession(session).OverlayLayout.HubOpen, "Switching to the hotkeys tab must not open the ACR hub window");
            session.Locate(DrawerWin, UiWidgetRole.Card, idContains: "hub-pane-").ExpectVisible();
            session.Input.MoveMouse(parked);
            session.StepFrame(2);
            session.CaptureFullViewport("20f_settings_hotkeys_tab.png", auditLayout: false);

            session.Locate(DrawerWin, UiWidgetRole.Tab, idContains: "##drawer-tabs-2").Click();
            session.StepFrame(60);
            session.Locate(DrawerWin, UiWidgetRole.Card, idContains: "hub-style-preview-").ExpectVisible();
            session.Input.MoveMouse(parked);
            session.StepFrame(2);
            session.CaptureFullViewport("20g_settings_style_tab.png", auditLayout: false);

            session.Locate(DrawerWin, UiWidgetRole.Tab, idContains: "##drawer-tabs-3").Click();
            session.StepFrame(60);
            session.Locate(DrawerWin, UiWidgetRole.Card, idContains: "hub-changelog-").ExpectVisible();
            session.Input.MoveMouse(parked);
            session.StepFrame(2);
            session.CaptureFullViewport("20h_settings_changelog_tab.png", auditLayout: false);

            // 左下角的入口打开宿主的两扇窗口。
            session.Locate(DrawerWin, UiWidgetRole.Button, idContains: "##drawer-open-main").ExpectVisible();
            session.Locate(DrawerWin, UiWidgetRole.Button, idContains: "##drawer-open-config").Click();
            session.StepFrame(10);
            Require(session.MainWindow.SettingsShowing, "Host settings page should open in the main window from the settings panel footer");
            session.MainWindow.ToggleSettings();
            session.StepFrame(2);

            session.Locate(DrawerWin, UiWidgetRole.Tab, idContains: "##drawer-tabs-0").Click();
            session.StepFrame(60);
            drawer = session.RequireWindow(DrawerWin);
            Require(drawer.Size.X == 460f, $"Back on the rotation tab the settings panel should return to 460 wide, width is {drawer.Size.X}");

            // 关闭：滑出后窗口不再绘制。
            session.Locate(DrawerWin, UiWidgetRole.Button, idContains: "##drawer-close").Click();
            session.StepFrame(30);
            Require(session.TryFindWindow(DrawerWin) is not { Visible: true }, "Settings drawer is still visible after closing");

            CurrentBardSession(session).ApplyOverlayLayout(
                OverlayLayoutEdit.SetCapsulePosition(CurrentBardSession(session).OverlayLayout, before.CapsuleX ?? float.NaN, before.CapsuleY ?? float.NaN));
            session.StepFrame(2);
        });
        session.RecordStep("Popup 3 AcrHub: defaults to Rotation Settings, Changelog has count badge", () =>
        {
            var ui = CurrentBardSession(session);
            ui.ApplyOverlayLayout(ui.OverlayLayout with { HubOpen = true });
            session.StepFrame(2);
            session.ArrangeWindow(Popup3Win, 220f, 40f, 760f, 760f);

            // 默认页签应直接打开循环设置（Nav 1），无需先切出更新日志
            session.Locate(Popup3Win, UiWidgetRole.Combo, label: App.Loc("ai.bard.opener")).ExpectVisible();

            // Nav 0: 更新日志
            session.Locate(Popup3Win, UiWidgetRole.NavItem, idContains: "##nav-changelog").Click();
            session.Locate(Popup3Win, UiWidgetRole.Card, idContains: "hub-changelog-").ExpectVisible();
            session.CaptureWindow(Popup3Win, "12_bard_hub_changelog.png");

            // Nav 1: 循环设置 + Combo + 恢复默认两步确认
            session.Locate(Popup3Win, UiWidgetRole.NavItem, idContains: "##nav-settings").Click();
            session.Locate(Popup3Win, UiWidgetRole.Combo, label: App.Loc("ai.bard.opener"))
                .SelectCombo(App.Loc("ai.bard.opener.2g100"));
            var openerRead = ui.Snapshot.Controls.Read("opener", SettingValueKind.OptionKey);
            Require(openerRead.Kind == SettingReadStatus.Found && openerRead.Value.Text == "2g100",
                $"Expected opener=2g100, got '{openerRead.Value.Text}'");

            session.Locate(Popup3Win, UiWidgetRole.Button, label: App.Loc("combat.reset_defaults")).Click();
            session.Locate(Popup3Win, UiWidgetRole.Button, label: App.Loc("combat.reset_defaults_confirm")).Click();
            openerRead = ui.Snapshot.Controls.Read("opener", SettingValueKind.OptionKey);
            Require(openerRead.Kind == SettingReadStatus.Found && openerRead.Value.Text == "3g100",
                $"Expected reset defaults to restore opener=3g100, got '{openerRead.Value.Text}'");

            session.CaptureWindow(Popup3Win, "13_bard_hub_settings.png");
        });

        session.RecordStep("Popup 3 AcrHub: Customize Panels & inline HotkeyCapture recording", () =>
        {
            var ui = CurrentBardSession(session);
            session.Locate(Popup3Win, UiWidgetRole.NavItem, idContains: "##nav-panels").Click();

            session.Locate(Popup3Win, UiWidgetRole.Button, label: App.Loc("combat.overlay_hide_all")).Click();
            Require(ui.OverlayLayout.Panes.All(p => !p.Visible), "Hide All should hide all panes");
            session.Locate(Popup3Win, UiWidgetRole.Button, label: App.Loc("combat.overlay_show_all")).Click();
            Require(ui.OverlayLayout.Panes.All(p => p.Visible), "Show All should show all panes");

            // 录制第一条热键为 Ctrl+F8
            session.Locate(Popup3Win, UiWidgetRole.Button).WithIdEndsWith("##rec").At(0).Click();
            session.PressMockKey(VirtualKey.F8, ctrl: true);
            var firstHotkeyKey = FindPane(ui.OverlayLayout, "hotkeys").Order[0];
            var (_, capturedChord) = ui.ReadHotkey(firstHotkeyKey);
            Require(capturedChord.KeyCode == (int)VirtualKey.F8 && capturedChord.Control,
                $"Expected Ctrl+F8 recorded for '{firstHotkeyKey}', got key={capturedChord.KeyCode} ctrl={capturedChord.Control}");

            // 重设热键回默认避免残留
            ui.SetHotkey(firstHotkeyKey, true, new HotkeyChord((int)VirtualKey.KEY_1, Control: true, Alt: true));
            session.StepFrame(2);

            session.CaptureWindow(Popup3Win, "14_bard_hub_panels.png");
        });

        session.RecordStep("Popup 3 AcrHub: Add, edit target, verify on Popup 1, and remove custom hotkey", () =>
        {
            var ui = CurrentBardSession(session);
            Require(ui.CustomHotkeys.Count == 0, "Expected no custom hotkeys before test step");

            session.Locate(Popup3Win, UiWidgetRole.Combo, idContains: "##custom-hk-target")
                .SelectCombo(App.Loc("combat.custom_hotkey_target_self"));
            session.Locate(Popup3Win, UiWidgetRole.Button, idContains: "##custom-hk-add").Click();
            session.StepFrame(3);

            Require(ui.CustomHotkeys.Count == 1, $"Expected 1 custom hotkey after Add, got {ui.CustomHotkeys.Count}");
            var added = ui.CustomHotkeys[0];
            Require(added.TargetKind == CustomHotkeyTargetKind.Self, $"Expected Self target, got {added.TargetKind}");
            session.Locate(Popup1Win, UiWidgetRole.HotkeyTile, idContains: added.Key).ExpectVisible();
            session.CaptureWindow(Popup3Win, "14b_bard_hub_custom_hotkey.png");

            session.Locate(Popup3Win, UiWidgetRole.Combo, idContains: $"##custom-target-{added.Key}")
                .SelectCombo(App.Loc("combat.custom_hotkey_target_focus"));
            session.StepFrame(2);
            Require(ui.CustomHotkeys[0].TargetKind == CustomHotkeyTargetKind.FocusTarget,
                $"Expected FocusTarget after edit, got {ui.CustomHotkeys[0].TargetKind}");

            session.Locate(Popup3Win, UiWidgetRole.Button, idContains: $"##del-{added.Key}").Click();
            session.StepFrame(3);
            Require(ui.CustomHotkeys.Count == 0, $"Expected 0 custom hotkeys after remove, got {ui.CustomHotkeys.Count}");
            session.Locate(Popup1Win, UiWidgetRole.HotkeyTile, idContains: added.Key).ExpectCount(0);
        });

        session.RecordStep("Popup 3 AcrHub: Customize Style, presets, sliders, and live mini preview", () =>
        {
            var ui = CurrentBardSession(session);
            session.Locate(Popup3Win, UiWidgetRole.NavItem, idContains: "##nav-style").Click();

            session.Locate(Popup3Win, UiWidgetRole.Button, idContains: "##preset-emerald").Click();
            Require(Math.Abs(ui.OverlayLayout.AccentColor[1] - 0.72) < 0.05, "Emerald accent preset did not apply");

            var styleHint = session.Locate(Popup3Win, UiWidgetRole.Text, label: App.Loc("combat.style_shared_hint")).ExpectVisible(); // 浮窗位置与外观由全部 ACR 共用
            Require(styleHint.Max.X <= styleHint.ClipMax.X, $"Style preview hint ends at {styleHint.Max.X} beyond {styleHint.ClipMax.X}");
            session.Locate(Popup3Win, UiWidgetRole.Text, label: App.Loc("combat.hub_icon_size")).ExpectVisible(); // 热键图标尺寸
            session.Locate(Popup3Win, UiWidgetRole.Text, label: App.Loc("combat.hub_pill_height")).ExpectVisible(); // 开关胶囊高度
            session.Locate(Popup3Win, UiWidgetRole.Text, label: App.Loc("combat.hub_item_spacing")).ExpectVisible(); // 浮层项间距
            var iconSize = session.Locate(Popup3Win, UiWidgetRole.SliderFloat, idContains: "##sr-sf-hub-icon-size");
            iconSize.SetSlider("52");
            Require(Math.Abs(ui.OverlayLayout.IconSize - 52f) < 0.5f, $"Expected IconSize=52, got {ui.OverlayLayout.IconSize}");
            iconSize.SetSlider("44");
            Require(Math.Abs(ui.OverlayLayout.IconSize - 44f) < 0.5f, $"Expected IconSize=44, got {ui.OverlayLayout.IconSize}");

            session.Locate(Popup3Win, UiWidgetRole.SliderFloat, idContains: "##sr-sf-hub-pill-height").SetSlider("30");
            Require(Math.Abs(ui.OverlayLayout.PillHeight - 30f) < 0.5f, $"Expected PillHeight=30, got {ui.OverlayLayout.PillHeight}");

            // 项间距也驱动预览内边距：拉大截图后恢复默认。
            var spacing = session.Locate(Popup3Win, UiWidgetRole.SliderFloat, idContains: "##sr-sf-hub-item-spacing");
            spacing.SetSlider("14");
            Require(Math.Abs(ui.OverlayLayout.ItemSpacing - 14f) < 0.5f, $"Expected ItemSpacing=14, got {ui.OverlayLayout.ItemSpacing}");
            session.CaptureWindow(Popup3Win, "15b_bard_hub_style_spacing.png");
            spacing.SetSlider("10");
            Require(ui.OverlayLayout.ItemSpacing == 10f, "Item spacing did not return to 10");

            // 点击实时预览胶囊
            session.Locate(Popup3Win, UiWidgetRole.PillToggle, idContains: "##hub-preview-pill").Click();

            session.CaptureWindow(Popup3Win, "15_bard_hub_style.png");

            // 恢复冰蓝默认强调色，使最终截图配色统一
            session.Locate(Popup3Win, UiWidgetRole.Button, idContains: "##preset-ice-blue").Click();
        });

        session.RecordStep("Popup 3 AcrHub: Standalone BardDebugPanel inline, popout, and dock-back", () =>
        {
            var ui = CurrentBardSession(session);
            session.AdvanceWorld(ticks: 10, stepMs: 100);

            // 确保调试面板先处于总览内嵌态，以便先测试内嵌展示与截图，再测试弹出为独立浮窗
            ui.ApplyOverlayLayout(OverlayLayoutEdit.UpdateStandalonePanel(
                ui.OverlayLayout,
                "bard.debug",
                p => p with { PoppedOut = false, Visible = true }));
            session.StepFrame(2);

            session.Locate(Popup3Win, UiWidgetRole.NavItem, idContains: "##nav-panel:bard.debug").Click();
            session.Locate(Popup3Win, UiWidgetRole.PillToggle, idContains: "bard-trace-capture").ExpectVisible();
            session.CaptureWindow(Popup3Win, "16_bard_debug_inline.png");

            // 弹出为独立浮动窗口
            session.Locate(Popup3Win, UiWidgetRole.Button, label: App.Loc("combat.hub_pop_out")).Click();
            Require(session.RequireWindow(DebugPopoutWin).Visible, "BardDebugPanel did not pop out");
            session.ArrangeWindow(DebugPopoutWin, 980f, 120f, 400f, 340f);
            session.CaptureWindow(DebugPopoutWin, "17_bard_debug_popped.png");

            // 右键弹出窗口收回总览 -> 再通过总览按钮弹出，形成完整闭环
            session.Locate(DebugPopoutWin, UiWidgetRole.PillToggle, idContains: "bard-trace-capture").RightClick();
            session.Locate(role: UiWidgetRole.Selectable, label: App.Loc("combat.hub_dock_back")).InPopup().Click();
            session.StepFrame(2);
            Require(session.TryFindWindow(DebugPopoutWin) is not { Visible: true }, "Dock back should close floating BardDebugPanel");

            session.Locate(Popup3Win, UiWidgetRole.Button, label: App.Loc("combat.hub_pop_out")).Click();
            Require(session.RequireWindow(DebugPopoutWin).Visible, "BardDebugPanel should pop back out cleanly");
        });

        session.RecordStep("Full workspace composite screenshot (MainWindow + Bard 3 Popups + Popped Debug)", () =>
        {
            var ui = CurrentBardSession(session);
            SetPaneVisible(ui, "hotkeys", true);
            SetPaneVisible(ui, "controls", true);
            ui.ApplyOverlayLayout(ui.OverlayLayout with { HubOpen = true });
            session.StepFrame(2);

            session.ArrangeWindow(MainWin, 20f, 20f, 680f, 500f);
            session.ArrangeWindow(Popup1Win, 20f, 535f);
            session.ArrangeWindow(Popup2Win, 20f, 755f);
            session.ArrangeWindow(Popup3Win, 720f, 20f, 700f, 480f);
            session.ArrangeWindow(DebugPopoutWin, 720f, 520f, 460f, 360f);

            session.CaptureFullViewport("18_full_workspace_composite.png");
        });
    }

    private static void EnsureBardSelected(UiTestSession session)
    {
        for (var i = 0; i < session.Modules.Modules.Count; i++)
        {
            if (session.Modules.Modules[i] is CombatRoutine.CombatRoutineModule)
            {
                session.Modules.SelectModule(i);
                break;
            }
        }

        foreach (var rot in session.Rotations.Snapshot.LoadedRotations)
        {
            if (string.Equals(rot.FolderName, "BardAI", StringComparison.OrdinalIgnoreCase))
            {
                session.Rotations.SelectRotationByKey(rot.Key);
                break;
            }
        }

        session.World.SetPlayerLevel(100);
        session.CombatRoutine.IsStopped = false;
        session.CombatRoutine.IsPaused = false;
        session.CombatRoutine.IsEnabled = true;
        session.StepFrame(3);
    }

    private static void CheckCompactToggle(UiTestSession session)
    {
        var capsule = session.Configuration.StatusCapsule ?? throw new InvalidOperationException("Compact settings missing.");
        var ui = CurrentBardSession(session);
        var original = ui.OverlayLayout;
        var before = session.CombatRoutine.IsBurstEnabled;
        var hasGauge = session.World.TryReadGauge(out var savedGauge) && savedGauge.Kind == JobGaugeKind.Bard;
        try
        {
            session.Configuration.StatusCapsule = capsule with
            {
                CompactFields = new CompactCapsuleSettings
                {
                    ShowGauge = true,
                    Toggle = new CapsuleToggleChoice(FrameworkCombatToggle.Burst.Key)
                }
            };
            const CompactCapsuleItems items = CompactCapsuleItems.All;
            ui.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleCompactItems(original, items));
            session.StepFrame(10);
            var updated = session.Configuration.StatusCapsule;
            Require(updated?.CompactItems == items && updated.CompactFields.ShowGauge &&
                    updated.CompactFields.Toggle?.Key == FrameworkCombatToggle.Burst.Key,
                "Updating the compact icons lost the custom fields");
            if (hasGauge)
                session.World.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
                    new BardGauge(BardSong.WanderersMinuet, 30000, 3, 80, BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));
            session.AdvanceWorld(1, 50);
            session.StepFrame(15);
            const string window = CombatRoutine.StatusCapsule.WindowId;
            session.Locate(window, UiWidgetRole.Button, idContains: "##capsule-proactive-attack").ExpectVisible();
            var toggle = session.Locate(window, UiWidgetRole.Button, idContains: "##capsule-custom-toggle");
            toggle.ExpectChecked(before);
            toggle.Click();
            session.StepFrame(10);
            toggle.ExpectChecked(!before);
            Require(session.CombatRoutine.IsBurstEnabled != before, "Compact toggle did not update the host");
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(12);
            session.CaptureWindow(window, "19b_capsule_custom.png");
            ui.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleScale(ui.OverlayLayout, StatusCapsuleSettings.MaxScale));
            session.StepFrame(18);
            var fold = session.Locate(window, UiWidgetRole.Button, idContains: "##capsule-fold").ResolveOne();
            Require(fold.Visible && fold.Min.X >= fold.ClipMin.X && fold.Max.X <= fold.ClipMax.X,
                "All compact icons at maximum scale must keep the expand button visible");
            session.CaptureWindow(window, "19c_capsule_max.png");
            toggle.Click();
            session.StepFrame(8);
            Require(session.CombatRoutine.IsBurstEnabled == before && session.CombatRoutine.IsStopped,
                "Restoring a compact toggle should leave the rotation stopped");
        }
        finally
        {
            if (hasGauge)
                session.World.SetGauge(savedGauge);
            ui.ApplyOverlayLayout(original);
            session.Configuration.StatusCapsule = capsule;
            session.CombatRoutine.IsBurstEnabled = before;
            session.StepFrame(12);
        }
    }

    // 用窗口实宽验证已隐藏按钮和分隔线不再占位，且全关后仍能从胶囊恢复。
    private static void CheckCompactItems(UiTestSession session)
    {
        var ui = CurrentBardSession(session);
        var original = ui.OverlayLayout;
        const string capsule = CombatRoutine.StatusCapsule.WindowId;
        var fold = session.Locate(capsule, UiWidgetRole.Button, idContains: "##capsule-fold");
        var toggle = session.Locate(capsule, UiWidgetRole.Button, idContains: "##capsule-toggle");
        var stop = session.Locate(capsule, UiWidgetRole.Button, idContains: "##capsule-stop");
        var attack = session.Locate(capsule, UiWidgetRole.Button, idContains: "##capsule-proactive-attack");
        var quick = session.Locate(capsule, UiWidgetRole.Button, idContains: "##capsule-quick");
        var settings = session.Locate(capsule, UiWidgetRole.Button, idContains: "##capsule-settings");
        try
        {
            toggle.ExpectVisible();
            stop.ExpectVisible();
            attack.ExpectVisible();
            quick.ExpectCount(0);
            settings.ExpectCount(0);
            var defaultWidth = session.RequireWindow(capsule).Size.X;
            session.CaptureWindow(capsule, "19b_compact_default.png");

            const CompactCapsuleItems custom = CompactCapsuleItems.AcrName | CompactCapsuleItems.Quick | CompactCapsuleItems.Settings;
            ui.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleCompactItems(original, custom));
            session.StepFrame(30);
            toggle.ExpectCount(0);
            stop.ExpectCount(0);
            attack.ExpectCount(0);
            quick.ExpectVisible();
            settings.ExpectVisible();
            session.CaptureWindow(capsule, "19b_compact_custom.png");
            quick.Click();
            session.StepFrame(20);
            Require(session.TryFindWindow(CombatRoutine.StatusCapsule.QuickWindowId) is { Visible: true }, "Compact quick button did not open its panel");
            CheckSuppressedQuickButtons(session);

            ui.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleCompactItems(ui.OverlayLayout, CompactCapsuleItems.None));
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(1);
            session.Locate(null, UiWidgetRole.Button, idContains: "##quick-compact-hide").ExpectCount(0);
            session.StepFrame(30);
            Require(session.TryFindWindow(CombatRoutine.StatusCapsule.QuickWindowId) is not { Visible: true }, "Hidden quick button left its panel open");
            quick.ExpectCount(0);
            settings.ExpectCount(0);
            fold.ExpectVisible();
            var minimalWidth = session.RequireWindow(capsule).Size.X;
            Require(minimalWidth < defaultWidth * 0.5f, $"Minimal capsule width {minimalWidth} still reserves hidden controls ({defaultWidth})");
            session.CaptureWindow(capsule, "19b_compact_minimal.png");

            fold.Click();
            session.StepFrame(30);
            toggle.ExpectVisible();
            stop.ExpectVisible();
            attack.ExpectVisible();
            quick.ExpectVisible();
            settings.ExpectVisible();
            Require(session.RequireWindow(capsule).Size.X > defaultWidth, "Expanded capsule did not return to full width");
            fold.Click();
            session.StepFrame(30);
            Require(session.RequireWindow(capsule).Size.X == minimalWidth, "Folding again lost the minimal selection");
        }
        finally
        {
            ui.ApplyOverlayLayout(original);
            session.StepFrame(30);
        }
    }

    private static void CheckSuppressedQuickButtons(UiTestSession session)
    {
        var ui = CurrentBardSession(session);
        var original = ui.OverlayLayout;
        var link = session.Locate(null, UiWidgetRole.Button, idContains: "##quick-compact-hide");
        if (!original.CapsuleCompactHidesOverlays)
            link.Click();
        session.StepFrame(10);
        link.ExpectChecked(true);

        var hotkeys = session.Locate(null, UiWidgetRole.Button, label: App.Loc("combat.capsule_pane_hotkeys"), idContains: "##quick-pane");
        var controls = session.Locate(null, UiWidgetRole.Button, label: App.Loc("combat.launcher_controls"), idContains: "##quick-pane");
        var adjust = session.Locate(null, UiWidgetRole.Button, idContains: "##quick-lock");
        foreach (var button in new[] { hotkeys, controls, adjust })
        {
            var node = button.ExpectVisible();
            Require(!node.Enabled, $"Compact link left {node.Label} enabled");
            // 定位器会拒绝点击禁用项，直接注入鼠标操作以核对窗格存档确实未变化。
            session.Input.MoveMouse(node.Center);
            session.StepFrame(2);
            session.Input.MouseButton(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left, true);
            session.StepFrame(1);
            session.Input.MouseButton(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left, false);
            session.StepFrame(2);
        }

        link.Click();
        session.StepFrame(10);
        link.ExpectChecked(false);
        Require(hotkeys.ExpectVisible().Enabled && controls.ExpectVisible().Enabled && adjust.ExpectVisible().Enabled,
            "Removing the compact link must re-enable pane controls");
        foreach (var before in original.Panes)
        {
            var after = FindPane(ui.OverlayLayout, before.PaneKey);
            Require(before.Visible == after.Visible && before.Locked == after.Locked, $"Compact link changed {before.PaneKey} preferences");
        }
    }

    private static CombatRoutine.Ui.IRotationUiSession CurrentBardSession(UiTestSession session)
        => session.Rotations.Snapshot.CurrentRotation?.Ui
           ?? throw new InvalidOperationException("No active BardAI rotation session.");

    private static OverlayPaneLayout FindPane(OverlayLayout layout, string paneKey)
        => layout.Panes.First(p => string.Equals(p.PaneKey, paneKey, StringComparison.Ordinal));

    private static void SetPaneVisible(CombatRoutine.Ui.IRotationUiSession ui, string paneKey, bool visible)
        => ui.ApplyOverlayLayout(OverlayLayoutEdit.Update(ui.OverlayLayout, paneKey, p => p with { Visible = visible }));

    private static bool ReadBoolControl(CombatRoutine.Ui.IRotationUiSession ui, string key)
    {
        var read = ui.Snapshot.Controls.Read(key, SettingValueKind.Bool);
        if (read.Kind != SettingReadStatus.Found)
            throw new InvalidOperationException($"Control '{key}' not found in snapshot ({read.Kind}).");
        return read.Value.Bool;
    }

    private static void RequireSeparate(UiWidgetNode a, UiWidgetNode b)
        => Require(a.Max.X <= b.Min.X || b.Max.X <= a.Min.X || a.Max.Y <= b.Min.Y || b.Max.Y <= a.Min.Y,
            $"'{a.RawId}' {a.Min}..{a.Max} overlaps '{b.RawId}' {b.Min}..{b.Max}");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
