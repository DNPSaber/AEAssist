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
