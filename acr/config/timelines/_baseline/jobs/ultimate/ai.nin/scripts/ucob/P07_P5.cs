using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Ninja;

public sealed class P07_P5Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10_606, 18_606);
        plan.AllowBurstWindow("p5", 70_606, 85_606);
        plan.AllowBurstWindow("p5", 130_606, 138_606);
        plan.AllowBurstWindow("p5", 190_606, 205_606);
        plan.AllowBurstWindow("p5", 250_606, 258_606);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 无尽顿悟（AOE避开结印）· 残影", "[D1] P5 Morn Afah (AoE, avoid Mudra) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 无尽顿悟（AOE避开结印）· 残影", "[D2] P5 Morn Afah (AoE, avoid Mudra) - Shade Shift")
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
