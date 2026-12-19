using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Ninja;

public sealed class P02_P2Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;
    private static readonly ActionCatalogKey ShadeShiftKey = new("shade-shift");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13_525);
        plan.AllowBurstWindow("p2", 13_525, 28_525);
        plan.AllowBurstWindow("p2", 52_656, 60_656);

        plan.OnMechanic("p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 火神爆裂（击退前避开结印开亲疏自行）", "P2 Vulcan Burst (Magical Knockback / Medium) - Arm's Length (avoiding Mudra window) [avoid Mudra]")
            .Poll(TryUseAntiKb);

        plan.OnMechanic("p2_11102_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 地狱之火炎（觉醒全屏致命AOE避开结印交残影）", "P2 Hellfire (Magical Raidwide / Lethal) - Shade Shift (avoiding Mudra window) [avoid Mudra]")
            .Poll(TryUseShadeShift);
    }

    private static bool TryUseAntiKb(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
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
