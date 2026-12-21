using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Ninja;

public sealed class P04_P4Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;
    private static readonly ActionCatalogKey ShadeShiftKey = new("shade-shift");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8_833, 68_430);
        plan.AllowBurstWindow("p4", 68_430, 83_430);

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 百万神圣（二连致命全屏AOE避开结印交残影）", "P4 Mega Holy (Magical Raidwide / Lethal) - Shade Shift (avoiding Mudra window) [avoid Mudra]")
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
