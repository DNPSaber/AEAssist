using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Monk;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 178147);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D2] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D1] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 金刚极意", "[D1] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 金刚极意", "[D2] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 真言 · 团抬增疗", "[D1] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Mantra - party healing boost")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 真言 · 团抬增疗", "[D2] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Mantra - party healing boost")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5-S 能量放出 · 臂之势防击退踩塔", "[D1] P5 Sigma Discharger - Arm's Length anti-KB")
            .UseCommand("util.anti_kb");

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5-S 能量放出 · 臂之势防击退踩塔", "[D2] P5 Sigma Discharger - Arm's Length anti-KB")
            .UseCommand("util.anti_kb");
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
            return false;
        ctx.InvokeCommand("mit.party.feint");
        return true;
    }
}
