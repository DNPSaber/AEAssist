using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Ninja;

public sealed class P07_P6Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31_927, 46_927);
        plan.AllowBurstWindow("p6", 116_852, 124_852);
        plan.AllowBurstWindow("p6", 151_927, 166_927);
        plan.AllowBurstWindow("p6", 176_852, 184_852);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 无尽轮回（一轮致命分摊AOE交残影）", "P6 Akh Afah (Magical Raidwide / Lethal) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId)
            || frame.HasPlayerStatus(TenChiJinStatusId)
            || !FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
        {
            return false;
        }

        ctx.InvokeCommand("mit.party.feint");
        return true;
    }
}
