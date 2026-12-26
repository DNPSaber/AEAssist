using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Bard;

public sealed class P03_p3_p4Script : ITimelineJobScript
{
    private const uint ArmysPaeonStatusId = 2218;
    private const uint WaterPrisonDataId = 19292;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p4");

        plan.DeclareOption("delayPrison", "水牢延后爆发", "on", "on", "off");
        plan.DeclareFlag("burstObserved", false);
        plan.DeclareFlag("prisonHoldArmed", false);

        plan.AllowBurstWindow("p3", 55_497, 75_497);
        plan.AllowBurstWindow("p4", 142_397, 162_397);

        plan.OnMechanic("p3", "p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 斗志昂扬（双体开场全屏AOE交大地神增疗）", "[D3] P3 Divers' Dare (Magical Raidwide / High) - Nature's Minne (party healing boost) [opener]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 惊涛骇浪（全团击退）· 亲疏自行防击退", "[D3] P3 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 火浪回切（全屏魔法AOE交行吟）", "[D3] P3 Cutback Blaze (Magical Raidwide / High) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", 46570, occurrence: 1, TimelineAnchor.Start, leadMs: 17_000, windowMs: 25_000)
            .Note("P3 水牢前等待诗人军神歌状态", "Wait for Bard Army's Paeon before P3 Gaol")
            .Poll(WaitForJobBurstStatus);

        plan.OnMechanic("p3", 46570, occurrence: 1, TimelineAnchor.Start, leadMs: 2_000, windowMs: 10_000)
            .Note("P3 水牢出现且已开军神歌时暂缓爆发 56s", "Hold burst 56s when P3 Gaol appears during Army's Paeon")
            .Poll(HoldBurstWhenPrisonVisible);

        plan.OnMechanic("p4", 44487, occurrence: 6, TimelineAnchor.Start, leadMs: 1_500, windowMs: 10_000)
            .Note("P4 第6次混合爆破前释放爆发", "Release burst before 6th Mixed Blast in P4")
            .Poll(ReleaseBurstAtP4Split);

        plan.OnMechanic("p4", "p4_44487_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 混合爆破（连环分摊掉血交大地神增疗）", "[D3] P4 Scathing Steam (Magical Raidwide / Medium) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 极限火蛇夺浪（高危双蛇全屏AOE交行吟）", "[D3] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46581_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 炽红返场（终盘全屏AOE交大地神增疗）", "[D3] P4 Re-entry Blast (Magical Raidwide / Medium) - Nature's Minne (party healing boost) [finale]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 惊涛骇浪（全团击退）· 亲疏自行防击退", "[D3] P4 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }

    private static bool WaitForJobBurstStatus(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("delayPrison", "on"))
            return true;

        if (frame.HasPlayerStatus(ArmysPaeonStatusId))
        {
            ctx.SetFlag("burstObserved", true);
            return true;
        }

        return false;
    }

    private static bool HoldBurstWhenPrisonVisible(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("delayPrison", "on"))
            return true;

        if (ctx.GetFlag("burstObserved") && frame.HasTargetableEnemy(WaterPrisonDataId))
        {
            ctx.HoldBurst(maxDurationMs: 56_000, phaseBound: false);
            ctx.SetFlag("prisonHoldArmed", true);
            return true;
        }

        return false;
    }

    private static bool ReleaseBurstAtP4Split(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("prisonHoldArmed"))
            ctx.ReleaseBurst();

        return true;
    }
}
