using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Scholar;

public sealed class P05_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");
    private static readonly ActionCatalogKey SacredSoilKey = new("sacred-soil");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 31718);
        plan.AllowBurstWindow("p5", 136718, 151718);

        plan.OnMechanic("p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 · 致命物理死刑（3段），生命回生法抬高最大HP并强化受疗", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Protraction (max HP & healing boost) [3 hits]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 · 高压物理全屏AOE（2段），视豆子余量放野战治疗阵-10%减伤并覆HoT", "P5 Plummet (Physical Raidwide / High) - Sacred Soil if Aetherflow ready (10% party mitigation & regen) [2 hits]")
            .Run(TrySacredSoil);
        plan.OnMechanic("p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 · 高压物理多段AOE（3段），疾风怒涛之计-10%全伤害减伤并提速", "P5 Plummet (Physical Multi-Hit / High) - Expedient (party mitigation & sprint) [3 hits]")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 · 致命魔法死刑（2段），视资源挂深谋远虑之策兜底", "P5 Lightning Burst (Magical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [2 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 · 致命物理死刑，生命回生法抬高最大HP并强化受疗", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45681_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷转质射线 · 高压魔法死刑，视资源挂深谋远虑之策兜底", "P5 Electray (Magical Tankbuster / High) - Excogitation fallback if Aetherflow ready")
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
