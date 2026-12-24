using System.Linq;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.Jobs;
using AEAssist4.Config;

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

            session.RecordStep("Tank support settings live in Interface overlay tab", () =>
            {
                session.MainWindow.IsOpen = true;
                session.StepFrame(3);
                session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.interface")).Click();
                session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);
                session.StepFrame(16);
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##interface-tabs-1").Click();
                session.StepFrame(16);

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
        }
        finally
        {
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
            session.Input.MoveMouse(new Vector2(1400f, 880f));
            session.MainWindow.IsOpen = savedMainOpen;
            session.StepFrame(3);
        }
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
