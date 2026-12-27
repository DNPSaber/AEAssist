using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Machinist;

public sealed class P03_p3_p4Script : ITimelineJobScript
{
    private const uint HyperchargedStatusId = 3864;
    private const uint WaterPrisonDataId = 19292;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p4");

        plan.DeclareOption("delayPrison", "水牢延后爆发", "on", "on", "off");
        plan.DeclareFlag("burstObserved", false);
        plan.DeclareFlag("prisonHoldArmed", false);
        plan.DeclareInt("prisonHoldStartMs", 0);

        plan.AllowBurstWindow("p3", 55_497, 70_497);
        plan.AllowBurstWindow("p4", 22_397, 37_397);
        plan.AllowBurstWindow("p4", 142_397, 157_397);

        plan.OnMechanic("p3", "p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 惊涛骇浪（全团击退）· 亲疏自行防击退", "[D3] P3 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 火浪回切 — 全团魔法高伤，提前 3s 策动减伤", "[D3] P3 Cutback Blaze (Magical Raidwide / High) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 深海冲击 — 致命物理死刑，提前 3s 武装解除降伤", "[D3] P3 Deep Impact (Physical Tankbuster / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", 46570, occurrence: 1, TimelineAnchor.Start, leadMs: 7_000, windowMs: 15_000)
            .Note("P3 水牢前等待机工 Hypercharged 状态", "Wait for Bard Army's Paeon before P3 Gaol")
            .Poll(WaitForJobBurstStatus);

        plan.OnMechanic("p3", 46570, occurrence: 1, TimelineAnchor.Start, leadMs: 2_000, windowMs: 10_000)
            .Note("P3 水牢出现且 Hypercharged 激活时暂缓爆发 56s", "Hold burst 56s when P3 Gaol appears during Army's Paeon")
            .Poll(HoldBurstWhenPrisonVisible);

        plan.OnPhaseFrame("p4")
            .Note("P4 水牢转阶段消失且满 10s 后释放爆发", "Release burst 10s after P4 Water Gaol ends")
            .Poll(ReleaseBurstWhenPrisonGone);

        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 极限火蛇夺浪 — 致命双蛇全团高伤，提前 3s 策动减伤", "[D3] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 立式水浪 — 终盘致命死刑，提前 3s 武装解除降伤", "[D3] P4 Vertical Plunge (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [finale]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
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

        if (frame.HasPlayerStatus(HyperchargedStatusId))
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
            ctx.SetInt("prisonHoldStartMs", frame.Header.SampledAtMs);
            return true;
        }

        return false;
    }

    private static bool ReleaseBurstWhenPrisonGone(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetFlag("prisonHoldArmed"))
            return true;

        if (frame.Header.SampledAtMs - ctx.GetInt("prisonHoldStartMs") >= 10_000
            && !frame.HasTargetableEnemy(WaterPrisonDataId))
        {
            ctx.ReleaseBurst();
            return true;
        }

        return false;
    }
}
