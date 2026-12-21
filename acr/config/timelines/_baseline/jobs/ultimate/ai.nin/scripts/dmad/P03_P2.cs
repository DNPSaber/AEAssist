using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Ninja;

public sealed class P03_P2Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;
    private static readonly ActionCatalogKey FeintKey = new("feint");
    private static readonly ActionCatalogKey ShadeShiftKey = new("shade-shift");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46_417, 61_417);
        plan.AllowBurstWindow("p2", 106_417, 114_417);
        plan.AllowBurstWindow("p2", 166_417, 168_746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 终末双腕（开场致命物理死刑避开结印交残影）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Shade Shift (avoiding Mudra window) [opener, avoid Mudra]")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 终末双腕（尾段致命物理死刑避开结印交残影）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Shade Shift (avoiding Mudra window) [finale, avoid Mudra]")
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
