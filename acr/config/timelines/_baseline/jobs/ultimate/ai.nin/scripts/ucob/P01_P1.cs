using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.AllowBurstWindow("p1", 125_000, 135_645);

        plan.OnMechanic("p1_9896_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 垂直下落（起手物理死刑顺劈交牵制）", "P1 Plummet (Physical Tankbuster / Medium) - Feint (party physical mitigation) [opener]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_9900_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 火球（致命全屏分摊AOE避开结印交残影）", "P1 Fireball (Magical Raidwide / Lethal) - Shade Shift (avoiding Mudra window) [avoid Mudra]")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p1_9897_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 死刑（三轮物理死刑交牵制）", "P1 Death Sentence (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_9900_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 火球（尾段高伤分摊AOE避开结印交残影）", "P1 Fireball (Magical Raidwide / High) - Shade Shift (avoiding Mudra window) [finale, avoid Mudra]")
            .Poll(TryUseShadeShift);
    }

    private static bool TryUseShadeShift(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("mit.self.shade_shift");
        return true;
    }
}
