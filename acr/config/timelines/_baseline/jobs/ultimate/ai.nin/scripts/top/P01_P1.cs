using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.HoldBurstWindow("p1-end", 0, 3_384);
        plan.AllowBurstWindow("p1-end", 3_384, 4_586);

        plan.OnMechanic("p1_31741_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（起手物理平砍死刑避开结印交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (when ready / avoiding Mudra) [opener, tank swap, avoid Mudra, 3 hits]")
            .Poll(TryUseFeint);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 冲击波（连线踩塔连击交残影）", "P1 Blaster (Magical Tankbuster / Lethal) - Shade Shift (personal shield) [2 hits]")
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
