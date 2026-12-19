using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Dragoon;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 88430);

        plan.OnMechanic("p4_18812_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 落地后Boss平A（物理高压死刑，若牵制冷却就绪则交牵制）", "P4 Attack (Physical Tankbuster / High) - Feint (when ready / avoiding Mudra) [post-retarget, tank swap, 2 hits]")
            .Run(TryUseFeint);
        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 断绝激光战轮（击退前开亲疏自行）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
    }

    private static void TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.HasAttackableTarget(in frame)
            && FrameQuery.Action(in frame, FeintKey) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsOffCooldown: true } state
            && (state.CooldownRemainingMs ?? 0) <= 0)
        {
            ctx.InvokeCommand("mit.party.feint");
        }
    }
}
