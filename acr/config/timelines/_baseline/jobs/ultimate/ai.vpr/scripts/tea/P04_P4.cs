using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Viper;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8_833, 68_430);
        plan.AllowBurstWindow("p4", 68_430, 88_430);

        plan.OnMechanic("p4_18812_1", TimelineAnchor.Impact, leadMs: 600, windowMs: 1500)
            .Note("P4 时空潜行后落地平A与神罚射线（物理死刑，若牵制冷却就绪则交牵制）", "P4 Attack (Physical Tankbuster / High) - Feint (when ready / avoiding Mudra) [post-retarget, tank swap, 2 hits]")
            .Run(TryUseFeint);

        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 次元断绝·激光战轮（上天击退前开亲疏自行）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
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
