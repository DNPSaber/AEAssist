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
