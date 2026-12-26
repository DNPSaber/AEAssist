using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 75395, 82270);

        plan.OnMechanic("p2", "p2_49982_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 1500)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] 虚无大冲击 (魔法击退/中伤) · 沉稳咏唱防击退", "[H1/H2] P2 Looming Emptiness (Magical Knockback/Med) - Surecast (KB immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_50023_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 恶魔之瞳 (小怪阶段背对/死刑窗口) · 深谋远虑(MT)", "[H1] P2 Demon Eye (Magical TB/Low; adds gaze + interrupt Drain Touch) - Excogitation (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p2", "p2_50023_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 恶魔之瞳 (小怪阶段背对/死刑窗口) · 深谋远虑(ST)", "[H2] P2 Demon Eye (Magical TB/Low; adds gaze + interrupt Drain Touch) - Excogitation (ST)")
            .Run(TryExcogitationSt);
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 } && IsActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 } && IsActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"));
    }

    private static bool IsActionReady(in CombatFrame frame, ActionCatalogKey key) =>
        FrameQuery.Action(in frame, key) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsUsable: true } state
        && (state.CooldownRemainingMs ?? 0) <= 0;
}
