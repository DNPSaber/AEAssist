using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;
    private static readonly ActionCatalogKey ShadeShiftKey = new("shade-shift");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 神罚射线（时停后致命死刑连击避开结印交残影）", "P3 Chastening Heat (Magical Tankbuster / Lethal) - Shade Shift (avoiding Mudra window) [tank swap, avoid Mudra]")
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
