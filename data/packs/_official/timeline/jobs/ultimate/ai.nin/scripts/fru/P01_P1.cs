using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496u;
    private const uint TenChiJinStatusId = 1186u;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 125_000, 140_000);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 光焰圆光（Magical/Raidwide/Lethal）· 残影", "[D1] P1 Burnished Glory (Magical Raidwide / Lethal) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 光焰圆光（Magical/Raidwide/Lethal）· 残影", "[D2] P1 Burnished Glory (Magical Raidwide / Lethal) - Shade Shift")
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
