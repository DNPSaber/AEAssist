using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");
    private static readonly ActionCatalogKey SacredSoilKey = new("sacred-soil");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 49163);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 3000)
            .Note("雷电爆发 · 致命魔法死刑（2段），视资源挂深谋远虑之策兜底", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [2 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行 · 致命物理全屏AOE，视豆子余量放野战治疗阵-10%减伤并覆HoT", "P3 Unlimited Express (Physical Raidwide / Lethal) - Sacred Soil if Aetherflow ready (10% party mitigation & regen)")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 · 致命魔法死刑（2段），生命回生法抬高最大HP并强化受疗", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction")
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45693_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("以太射线 · 魔法死刑，视资源挂深谋远虑之策兜底", "P3 Aetherial Ray (Magical Tankbuster / Low) - Excogitation fallback if Aetherflow ready")
            .Run(TryExcogitation);
        plan.OnMechanic("p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无尽狂奔 · 致命物理全屏AOE，视豆子余量放野战治疗阵-10%减伤并覆HoT", "P3 Runaway Train (Physical Raidwide / Lethal) - Sacred Soil if Aetherflow ready (10% party mitigation & regen)")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3_45716_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("unknown_b294 · 中压魔法死刑，生命回生法抬高最大HP并强化受疗", "P3 unknown_b294 (Magical Tankbuster / Medium) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("冲击波 · 高压魔法全屏AOE，异想的幻光-5%魔伤并+10%群疗", "P3 Shockwave (Magical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 · 致命魔法死刑（2段），视资源挂深谋远虑之策兜底", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [2 hits]")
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
