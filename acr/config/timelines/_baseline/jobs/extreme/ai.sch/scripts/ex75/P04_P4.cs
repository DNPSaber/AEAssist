using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Scholar;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 65030);

        plan.OnMechanic("p4_49985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("聚能波动 · 中压魔法死刑，视资源挂深谋远虑之策兜底", "P4 Passage of Naught (Magical Tankbuster / Medium) - Excogitation fallback if Aetherflow ready")
            .Run(TryExcogitation);
        plan.OnMechanic("p4_49937_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 · 中压魔法死刑（2段），生命回生法抬高最大HP并强化受疗", "P4 Attack (Magical Tankbuster / Medium) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction")
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryExcogitation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 }
            && FrameQuery.Action(in frame, ExcogitationKey) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0 } state
            && (state.IsUsable == true || (state.IsOffCooldown == true && state.IsResourceSufficient != false))
            && (state.CooldownRemainingMs ?? 0) <= 0)
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}
