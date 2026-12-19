using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Ninja;

public sealed class P07_P6Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;
    private static readonly ActionCatalogKey ShadeShiftKey = new("shade-shift");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10_607, 17_636);
        plan.AllowBurstWindow("p6", 65_472, 73_472);
        plan.AllowBurstWindow("p6", 130_607, 145_607);
        plan.AllowBurstWindow("p6", 185_472, 193_472);
        plan.AllowBurstWindow("p6", 250_607, 265_607);

        plan.OnMechanic("p6_47954_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 究极连发（前段致命死刑连击避开结印交残影）", "P6 _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Shade Shift (avoiding Mudra window) [tank swap, avoid Mudra, 2 hits]")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p6_47929_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 究极连发（尾段连续致命全屏AOE避开结印交残影）", "P6 _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Shade Shift (avoiding Mudra window) [finale, avoid Mudra]")
            .Poll(TryUseShadeShift);
    }

    private static bool TryUseShadeShift(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId)
            || frame.HasPlayerStatus(TenChiJinStatusId)
            || FrameQuery.ActionOffCooldown(in frame, ShadeShiftKey) != true)
        {
            return false;
        }

        ctx.InvokeCommand("mit.self.shade_shift");
        return true;
    }
}
