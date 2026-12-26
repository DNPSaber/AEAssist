using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.OnPhaseEnter("p1")
            .Note("进入战斗：关闭自动治疗与地星绑定，由时间轴精确安排减伤", "On combat start: disable auto-heal & Earthly Star so timeline controls mitigation")
            .Run(DisableAutoHealAndStar);

        plan.AllowBurstWindow("p1", 4500, 24500);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 冲击波（Magical/TankBuster/Lethal） · 擢升(mt)", "[H1] P1 Blaster (Magical TankBuster / Lethal) - Exaltation [target=mt]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 冲击波（Magical/TankBuster/Lethal） · 擢升(mt)", "[H2] P1 Blaster (Magical TankBuster / Lethal) - Exaltation [target=mt]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 冲击波（Magical/TankBuster/Lethal） · 天星交错(st)", "[H1] P1 Blaster (Magical TankBuster / Lethal) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 冲击波（Magical/TankBuster/Lethal） · 天星交错(st)", "[H2] P1 Blaster (Magical TankBuster / Lethal) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 大功率波动炮P（Magical/Raidwide/High） · 中间学派", "[H1] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 大功率波动炮P（Magical/Raidwide/High） · 中间学派", "[H2] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31502_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 跟踪导弹P（Magical/TankBuster/High） · 天星交错(boss_target)", "[H1] P1 Guided Missile Kyrios (Magical TankBuster / High) - Celestial Intersection [target=boss_target]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31502_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 跟踪导弹P（Magical/TankBuster/High） · 天星交错(boss_target)", "[H2] P1 Guided Missile Kyrios (Magical TankBuster / High) - Celestial Intersection [target=boss_target]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31505_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 波动炮P（Magical/MultiHit/Medium） · 命运之轮", "[H1] P1 Wave Cannon Kyrios (Magical MultiHit / Medium) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31505_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 波动炮P（Magical/MultiHit/Medium） · 命运之轮", "[H2] P1 Wave Cannon Kyrios (Magical MultiHit / Medium) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }

    private static void DisableAutoHealAndStar(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.ApplyMutation("mut.heal.off");
        ctx.ApplyMutation("mut.divination_star.off");
    }
}
