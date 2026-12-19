using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");
    private static readonly ActionCatalogKey SacredSoilKey = new("sacred-soil");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_45716_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("unknown_b294 · 连续魔法死刑（3段），视资源挂深谋远虑之策兜底", "P1 unknown_b294 (Magical Tankbuster / Low) - Excogitation fallback if Aetherflow ready [3 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p1_45716_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("unknown_b294 · 魔法死刑，生命回生法抬高最大HP并强化受疗", "P1 unknown_b294 (Magical Tankbuster / Low) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("超增压急行 · 物理击退，沉稳咏唱防击退保读条", "P1 Dead Man's Express (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行 · 致命物理全屏AOE，视豆子余量放野战治疗阵-10%减伤并覆HoT", "P1 Unlimited Express (Physical Raidwide / Lethal) - Sacred Soil if Aetherflow ready (10% party mitigation & regen)")
            .Run(TrySacredSoil);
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
