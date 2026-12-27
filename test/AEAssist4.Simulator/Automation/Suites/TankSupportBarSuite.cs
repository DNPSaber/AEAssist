using System.Linq;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.Jobs;
using AEAssist4.Config;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;
using Newtonsoft.Json;

namespace AEAssist4.Simulator.Automation.Suites;

// 套件：四坦统一支援减热键栏的渲染、状态与设置页。
internal sealed class TankSupportBarSuite : IUiTestSuite
{
    private const string MainWin = "AEAssist4##MainWindow";
    private const string TankBarWin = "###ae-tank-support-bar";
    private static readonly uint[] SupportActionIds = [7382, 27, 16464, 7393, 16161, 25758];

    public string Key => "tank";
    public string Title => "Tank Support Mitigation Bar (4 Tanks)";

    public void Run(UiTestSession session)
    {
        var settings = session.Configuration.TankSupportBar;
        var visibility = session.Configuration.OverlayVisibility;
        var savedVisibility = visibility.TankSupportBar;
        var savedEnabled = settings.Enabled;
        var savedLocked = settings.Locked;
        var savedX = settings.X;
        var savedY = settings.Y;
        var savedIconSize = settings.IconSize;
        var savedAlpha = settings.BackgroundAlpha;
        var savedBindings = Enumerable.Range(0, TankSupportBarSettings.SlotCount)
            .Select(i => settings.GetChord(i))
            .ToArray();
        var savedPlayer = session.World.Player;
        var savedParty = session.World.Party.ToArray();
        var savedEncounter = session.World.Encounter;
        var savedTarget = session.World.CurrentTargetObjectId;
        var savedMainOpen = session.MainWindow.IsOpen;

        try
        {
            // 截图时关掉主窗口，避免半透明浮层后面透出设置页文字。
            session.MainWindow.IsOpen = false;

            session.RecordStep("Tank support bar renders uniformly for all four tanks", () =>
            {
                settings.Enabled = true;
                settings.Locked = true;
                settings.X = 120f;
                settings.Y = 70f;
                settings.IconSize = 44f;
                settings.BackgroundAlpha = 0.72f;
                // 截图里给 2–8 号位配一套示例键位（F2–F8），展示热键角标。
                for (var i = 0; i < TankSupportBarSettings.SlotCount; i++)
                    settings.SetBinding(i, new HotkeyChord(0x71 + i));

                session.World.SetEncounter(new EncounterSnapshot
                {
                    DutyState = DutyState.InProgress,
                    InCombat = true,
                    IsHighEndDuty = false,
                    IsPvp = false,
                    TerritoryId = 1193u,
                });
                SetTankWorld(session, JobId.Paladin);
                session.AdvanceWorld(ticks: 2, stepMs: 50);
                session.StepFrame(6);

                Require(session.RequireWindow(TankBarWin).Visible, "Support bar should be visible for Paladin");
                ExpectSevenSlots(session);
                ClearHover(session);
                session.CaptureWindow(TankBarWin, "30_tank_support_pld_intervention.png");

                foreach (var (job, file) in new[]
                         {
                             (JobId.Warrior, "31_tank_support_war.png"),
                             (JobId.DarkKnight, "32_tank_support_drk.png"),
                             (JobId.Gunbreaker, "33_tank_support_gnb.png"),
                         })
                {
                    SetTankWorld(session, job);
                    session.AdvanceWorld(ticks: 2, stepMs: 50);
                    session.StepFrame(4);
                    Require(session.RequireWindow(TankBarWin).Visible, $"Support bar should be visible for {job}");
                    ExpectSevenSlots(session);
                    ClearHover(session);
                    session.CaptureWindow(TankBarWin, file);
                }

                SetTankWorld(session, JobId.Paladin);
                session.AdvanceWorld(ticks: 2, stepMs: 50);
                session.StepFrame(4);
                var cover = session.Locate(TankBarWin, UiWidgetRole.HotkeyTile, idContains: "ts-mode-cover");
                cover.Click();
                session.StepFrame(3);
                cover.ExpectChecked(true);
                ExpectSevenSlots(session);
                ClearHover(session);
                session.CaptureWindow(TankBarWin, "34_tank_support_pld_cover.png");
                session.Locate(TankBarWin, UiWidgetRole.HotkeyTile, idContains: "ts-mode-primary").Click();
                session.StepFrame(3);
            });

            session.RecordStep("Tank support visibility follows duty state across jobs", () =>
            {
                visibility.TankSupportBar = OverlayVisibilityMode.DutyOnly;
                session.World.SetEncounter(session.World.Encounter with { DutyState = DutyState.None });
                session.StepFrame(4);
                Require(session.TryFindWindow(TankBarWin) is not { Visible: true }, "Duty-only support bar appeared outside duty");
                SetTankWorld(session, JobId.Warrior);
                session.AdvanceWorld(ticks: 2, stepMs: 50);
                Require(session.TryFindWindow(TankBarWin) is not { Visible: true }, "Changing jobs lost the duty filter");
                session.World.SetEncounter(session.World.Encounter with { DutyState = DutyState.InProgress, InCombat = false });
                session.StepFrame(4);
                Require(settings.Enabled && session.RequireWindow(TankBarWin).Visible, "Support bar should reappear before combat");
                visibility.TankSupportBar = savedVisibility;
                session.World.SetEncounter(session.World.Encounter with { InCombat = true });
            });

            session.RecordStep("Tank support bar states and non-tank visibility", () =>
            {
                settings.Enabled = true;
                var player = session.World.Player;
                session.World.SetPlayer(player with
                {
                    Job = JobId.Paladin,
                    Level = 100,
                    PositionYalms = Vector3.Zero,
                    CurrentHp = 100_000,
                    MaxHp = 100_000,
                    IsDead = false,
                });
                session.World.SetParty([
                    Member(1, player.ObjectId, JobId.Paladin, 0f, 0f),
                    Member(2, 9202UL, JobId.Warrior, 2f, 0f),
                    Member(3, 9203UL, JobId.DarkKnight, 2f, 2f, dead: true),
                    Member(4, 9204UL, JobId.Gunbreaker, 100f, 0f),
                ]);
                session.AdvanceWorld(ticks: 2, stepMs: 50);
                session.StepFrame(4);
                Require(session.RequireWindow(TankBarWin).Visible, "Support bar should stay visible with mixed states");
                ExpectSevenSlots(session);
                ClearHover(session);
                session.CaptureWindow(TankBarWin, "35_tank_support_states.png");

                session.World.SetPlayer(session.World.Player with { Job = JobId.Bard });
                session.AdvanceWorld(ticks: 2, stepMs: 50);
                session.StepFrame(4);
                Require(session.TryFindWindow(TankBarWin) is not { Visible: true },
                    "Support bar should hide for non-tank jobs");

                SetTankWorld(session, JobId.Paladin);
                session.AdvanceWorld(ticks: 2, stepMs: 50);
                session.StepFrame(4);
                Require(session.RequireWindow(TankBarWin).Visible, "Support bar should reappear for tanks");
            });

            session.RecordStep("HUD editing temporarily unlocks the tank support bar and saves its position",
                () => CheckHudDrag(session));

            session.RecordStep("Tank support settings live in Interface overlay tab", () =>
            {
                session.MainWindow.IsOpen = true;
                session.StepFrame(3);
                session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.interface")).Click();
                session.ArrangeWindow(MainWin, 40f, 10f, 920f, Math.Min(870f, session.Options.ViewportHeight - 20f));
                session.StepFrame(16);
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##interface-tabs-1").Click();
                session.StepFrame(16);

                session.Locate(MainWin, UiWidgetRole.Card, idContains: "interface-tank-support").ExpectVisible();
                session.StepFrame(4);
                var enable = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("interface.tank_support_enable"));
                enable.ExpectVisible();
                var before = settings.Enabled;
                enable.Click();
                Require(settings.Enabled != before, "Support bar enable checkbox did not flip configuration");
                enable.Click();
                Require(settings.Enabled == before, "Support bar enable checkbox did not restore configuration");

                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##ts-record-2").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##ts-clear-8").ExpectVisible();
                session.CaptureWindow(MainWin, "36_tank_support_settings.png");
            });

            session.RecordStep("Reset all positions restores visible and disabled tank support bars", () =>
            {
                var edit = App.Resolve<HudEditModeService>();
                var wasEditing = edit.IsActive;
                var ui = session.Rotations.Snapshot.CurrentRotation?.Ui;
                var layout = ui?.OverlayLayout;
                var plugin = App.Resolve<IDalamudPluginInterface>();
                var bindings = Enumerable.Range(0, TankSupportBarSettings.SlotCount).Select(settings.GetChord).ToArray();
                try
                {
                    session.MainWindow.IsOpen = false;
                    edit.Enter();
                    visibility.TankSupportBar = OverlayVisibilityMode.DutyOnly;
                    settings.X = settings.Y = null;
                    session.StepFrame(6);
                    var defaultPosition = session.RequireWindow(TankBarWin).Pos;
                    var reset = session.Locate(null, UiWidgetRole.Button, idContains: "##hud-edit-reset");
                    foreach (var (enabled, locked) in new[] { (true, true), (false, false), (true, false) })
                    {
                        settings.Enabled = enabled;
                        settings.Locked = locked;
                        settings.X = 520f;
                        settings.Y = 70f;
                        session.Configuration.Save(plugin);
                        session.StepFrame(3);
                        if (enabled)
                            Require(session.RequireWindow(TankBarWin).Pos != defaultPosition, "Custom tank bar position was not applied");

                        reset.Click();
                        session.StepFrame(3);
                        Require(settings.X is null && settings.Y is null, "Reset all left custom tank bar coordinates");
                        Require((session.TryFindWindow(TankBarWin) is { Visible: true }) == enabled, "Reset changed tank bar visibility");
                        var saved = JsonConvert.DeserializeObject<Configuration>(File.ReadAllText(plugin.ConfigFile.FullName));
                        Require(saved?.TankSupportBar is { X: null, Y: null } bar && bar.Enabled == enabled && bar.Locked == locked
                            && saved.OverlayVisibility.TankSupportBar == OverlayVisibilityMode.DutyOnly
                            && bindings.SequenceEqual(Enumerable.Range(0, bindings.Length).Select(bar.GetChord)),
                            "Reset must persist only the tank bar position change");
                        settings.Enabled = true;
                        session.StepFrame(3);
                        Require(session.RequireWindow(TankBarWin).Pos == defaultPosition, "Tank bar did not return to its default position");
                    }

                    session.ArrangeWindow(TankBarWin, 520f, 70f);
                    session.StepFrame(3);
                    Require(settings.X is null && settings.Y is null && session.RequireWindow(TankBarWin).Pos != defaultPosition,
                        "Expected a displaced bar without saved coordinates");
                    reset.Click();
                    session.StepFrame(3);
                    Require(session.RequireWindow(TankBarWin).Pos == defaultPosition, "Reset ignored the unsaved tank bar position");
                }
                finally
                {
                    edit.SetActive(wasEditing);
                    if (ui is not null && layout is not null)
                        ui.ApplyOverlayLayout(layout);
                }
            });
        }
        finally
        {
            visibility.TankSupportBar = savedVisibility;
            settings.Enabled = savedEnabled;
            settings.Locked = savedLocked;
            settings.X = savedX;
            settings.Y = savedY;
            settings.IconSize = savedIconSize;
            settings.BackgroundAlpha = savedAlpha;
            for (var i = 0; i < TankSupportBarSettings.SlotCount; i++)
            {
                if (savedBindings[i].KeyCode > 0)
                    settings.SetBinding(i, savedBindings[i]);
                else
                    settings.ClearBinding(i);
            }
            session.World.SetEncounter(savedEncounter);
            session.World.SetPlayer(savedPlayer);
            session.World.SetParty(savedParty);
            session.World.SetCurrentTarget(savedTarget);
            session.Configuration.Save(App.Resolve<IDalamudPluginInterface>());
            session.Input.MoveMouse(new Vector2(1400f, 880f));
            session.MainWindow.IsOpen = savedMainOpen;
            session.StepFrame(3);
        }
    }

    private static void CheckHudDrag(UiTestSession session)
    {
        var edit = App.Resolve<HudEditModeService>();
        var plugin = App.Resolve<IDalamudPluginInterface>();
        var settings = session.Configuration.TankSupportBar;
        var io = ImGui.GetIO();
        var originalScale = io.FontGlobalScale;
        var originalHud = (edit.IsActive, edit.SnapToGrid, edit.GridStep);
        var originalBar = (settings.Enabled, settings.Locked, settings.X, settings.Y);

        void ExpectSaved(Vector2 expected, bool locked = true)
        {
            var position = session.RequireWindow(TankBarWin).Pos;
            Require(position == expected, $"Tank support bar at {position}, expected {expected}");
            Require(settings.Locked == locked && settings.X == position.X && settings.Y == position.Y,
                "Dragging must update the position without changing the lock");
            var saved = JsonConvert.DeserializeObject<Configuration>(File.ReadAllText(plugin.ConfigFile.FullName))?.TankSupportBar;
            Require(saved is not null && saved.Locked == locked && saved.X == position.X && saved.Y == position.Y,
                "Saved tank support position or lock differs from the displayed bar");
        }

        try
        {
            edit.Exit();
            edit.SnapToGrid = true;
            edit.GridStep = 16f;
            io.FontGlobalScale = 1.25f;
            settings.Locked = true;
            settings.X = 520f;
            settings.Y = 70f;
            session.StepFrame(12);

            var start = session.RequireWindow(TankBarWin).Pos;
            var delta = new Vector2(43f, 33f);
            DragBar(session, delta);
            Require(session.RequireWindow(TankBarWin).Pos == start, "Locked bar moved outside HUD editing");

            edit.Enter();
            session.StepFrame(16);
            var cover = session.Locate(TankBarWin, UiWidgetRole.HotkeyTile, idContains: "ts-mode-cover");
            cover.Click();
            cover.ExpectChecked(true);
            session.Locate(TankBarWin, UiWidgetRole.HotkeyTile, idContains: "ts-mode-primary").Click();
            cover.ExpectChecked(false);
            DragBar(session, Vector2.Zero);
            Require(session.RequireWindow(TankBarWin).Pos == start, "Clicking the bar snapped it without dragging");
            DragBar(session, delta);
            ExpectSaved(new Vector2(560f, 100f));
            ClearHover(session);
            session.CaptureWindow(TankBarWin, "35a_tank_support_hud.png");

            var snap = session.Locate(null, UiWidgetRole.Button, idContains: "##hud-edit-snap");
            snap.Click();
            DragBar(session, new Vector2(19f, 11f));
            ExpectSaved(new Vector2(579f, 111f));
            snap.Click();
            settings.Enabled = false;
            session.StepFrame(2);
            Require(session.TryFindWindow(TankBarWin) is not { Visible: true }, "HUD editing showed a disabled bar");
            settings.Enabled = true;
            session.StepFrame(3);
            ExpectSaved(new Vector2(579f, 111f));

            var viewport = new Vector2(session.Options.ViewportWidth, session.Options.ViewportHeight);
            DragBar(session, viewport - new Vector2(72f, 130f) - session.RequireWindow(TankBarWin).Pos);
            var bar = session.RequireWindow(TankBarWin);
            Require(bar.Pos.X > viewport.X / 2f && bar.Pos.X + bar.Size.X <= viewport.X
                && bar.Pos.Y >= 0f && bar.Pos.Y + bar.Size.Y <= viewport.Y,
                $"Tank support bar outside {viewport}: {bar.Pos} + {bar.Size}");
            ExpectSaved(bar.Pos);

            session.Locate(null, UiWidgetRole.Button, idContains: "##hud-edit-done").Click();
            Require(!edit.IsActive, "HUD editing did not end");
            DragBar(session, -delta);
            ExpectSaved(bar.Pos);

            settings.Locked = false;
            edit.Enter();
            session.StepFrame(3);
            edit.Exit();
            session.StepFrame(3);
            DragBar(session, -delta);
            ExpectSaved(bar.Pos - delta, locked: false);
        }
        finally
        {
            io.FontGlobalScale = originalScale;
            edit.SetActive(originalHud.IsActive);
            edit.SnapToGrid = originalHud.SnapToGrid;
            edit.GridStep = originalHud.GridStep;
            (settings.Enabled, settings.Locked, settings.X, settings.Y) = originalBar;
            session.Configuration.Save(plugin);
            ClearHover(session);
        }
    }

    private static void DragBar(UiTestSession session, Vector2 delta)
    {
        var grab = session.RequireWindow(TankBarWin).Pos + new Vector2(16f, 80f);
        session.Input.MoveMouse(grab);
        session.StepFrame(2);
        session.Input.MouseButton(ImGuiMouseButton.Left, true);
        session.StepFrame(2);
        session.Input.MoveMouse(grab + delta);
        session.StepFrame(3);
        session.Input.MouseButton(ImGuiMouseButton.Left, false);
        session.StepFrame();
    }

    private static void SetTankWorld(UiTestSession session, JobId job)
    {
        var player = session.World.Player;
        session.World.SetPlayer(player with
        {
            Job = job,
            Level = 100,
            PositionYalms = Vector3.Zero,
            CurrentHp = 100_000,
            MaxHp = 100_000,
            IsDead = false,
        });
        if (JobCatalog.For(job) is { } definition)
        {
            foreach (var spec in definition.World.ActionsForLevel(100))
            {
                if (SupportActionIds.Contains(spec.ActionId) || SupportActionIds.Contains(spec.CanonicalId))
                    session.World.Declare(spec);
            }
        }
        session.World.SetParty([
            Member(1, player.ObjectId, job, 0f, 0f),
            Member(2, 9102UL, JobId.Warrior, 2f, 2f),
            Member(3, 9103UL, JobId.DarkKnight, -2f, 2f),
            Member(4, 9104UL, JobId.Gunbreaker, 2f, -2f),
            Member(5, 9105UL, JobId.WhiteMage, -2f, -2f),
            Member(6, 9106UL, JobId.Sage, 4f, 0f),
            Member(7, 9107UL, JobId.Dancer, 0f, 4f),
            Member(8, 9108UL, JobId.Viper, 0f, -4f),
        ]);
    }

    private static PartyMemberSnapshot Member(byte slot, ulong objectId, JobId job, float x, float z, bool dead = false) =>
        new(slot, objectId, job, 100, 100_000, 100_000, 10_000, 10_000, dead)
        {
            PositionYalms = new Vector3(x, 0f, z),
            HitboxRadiusYalms = 0.5f,
            IsNpcBuddy = true,
        };

    private static void ExpectSevenSlots(UiTestSession session)
    {
        for (byte slot = 2; slot <= 8; slot++)
            session.Locate(TankBarWin, UiWidgetRole.HotkeyTile, idContains: $"ts-slot-{slot}").ExpectVisible();
    }

    private static void ClearHover(UiTestSession session)
    {
        session.Input.MoveMouse(new Vector2(1400f, 880f));
        session.StepFrame(3);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
