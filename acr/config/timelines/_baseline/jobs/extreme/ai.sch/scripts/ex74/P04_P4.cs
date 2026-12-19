using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Scholar;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");
    private static readonly ActionCatalogKey SacredSoilKey = new("sacred-soil");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 5088);

        plan.OnMechanic("p4_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 · 高压物理全屏AOE，视豆子余量放野战治疗阵-10%减伤并覆HoT", "P4 Derailment Siege (Physical Raidwide / High) - Sacred Soil if Aetherflow ready (10% party mitigation & regen)")
            .Run(TrySacredSoil);
        plan.OnMechanic("p4_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 · 致命魔法死刑（2段），慢杀分支视资源挂深谋远虑之策兜底", "P4 Lightning Burst (Magical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [slow-kill branch, 2 hits]")
            .Run(TryExcogitation);
    }

    private static void TryExcogitation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 } && IsActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation");
    }

    private static void TrySacredSoil(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 } && IsActionReady(in frame, SacredSoilKey))
            ctx.InvokeCommand("mit.party.sacred_soil");
    }

    private static bool IsActionReady(in CombatFrame frame, ActionCatalogKey key) =>
        FrameQuery.Action(in frame, key) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0 } state
        && (state.IsUsable == true || (state.IsOffCooldown == true && state.IsResourceSufficient != false))
        && (state.CooldownRemainingMs ?? 0) <= 0;
}
