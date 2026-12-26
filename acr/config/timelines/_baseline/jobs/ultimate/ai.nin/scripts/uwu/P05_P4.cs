using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Ninja;

public sealed class P05_P4Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25_384, 45_521);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .Note("[D1/D2] 究极 · 残影（避开结印）", "[D1/D2] Ultima - Shade Shift (avoid Mudra)")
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
