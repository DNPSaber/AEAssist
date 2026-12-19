using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");
    private static readonly ActionCatalogKey SacredSoilKey = new("sacred-soil");
    private static readonly ActionCatalogKey SummonSeraphKey = new("summon-seraph");
    private static readonly ActionCatalogKey SeraphismKey = new("seraphism");
    private static readonly ActionCatalogKey FeyIlluminationKey = new("fey-illumination");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 8125);
        plan.AllowBurstWindow("p3", 113125, 128125);

        plan.OnMechanic("p3_50030_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无光的世界 · 魔法8段连续AOE，视豆子余量放野战治疗阵-10%减伤并覆HoT", "P3 Lightless World (Magical Multi-Hit / Medium) - Sacred Soil if Aetherflow ready (10% party mitigation & regen) [8 hits]")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3_49937_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 · 魔法死刑（2段），视资源挂深谋远虑之策兜底", "P3 Attack (Magical Tankbuster / Low) - Excogitation fallback if Aetherflow ready [2 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 · 高压魔法全屏AOE，异想的幻光-5%魔伤并+10%群疗", "P3 Almagest (Magical Raidwide / High) - Fey Illumination (5% magic mitigation & 10% heal boost)")
            .Run(TryFeyIllumination);
        plan.OnMechanic("p3_49937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 · 魔法死刑（2段），生命回生法抬高最大HP并强化受疗", "P3 Attack (Magical Tankbuster / Low) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction")
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("暗影神圣 · 高压魔法全屏AOE（2段），召唤炽天铺双层慰藉盾", "P3 Shrouded Holy (Magical Raidwide / High) - Summon Seraph (dual Consolation shields) [2 hits]")
            .Run(TrySeraph);
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 · 致命魔法全屏AOE，视豆子余量放野战治疗阵-10%减伤并覆HoT", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Sacred Soil if Aetherflow ready (10% party mitigation & regen)")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3_50048_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("零次元 · 高压魔法多段AOE（3段），疾风怒涛之计-10%全伤害减伤并提速跑位", "P3 Dimension Zero (Magical Multi-Hit / High) - Expedient (party mitigation & sprint) [3 hits]")
            .UseCommand("mit.party.expedient")
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 · 中压魔法死刑（2段），视资源挂深谋远虑之策兜底", "P3 Attack (Magical Tankbuster / Medium) - Excogitation fallback if Aetherflow ready [2 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p3_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("核心熔毁 · 高压魔法8段连续分摊，视豆子余量放野战治疗阵-10%减伤并覆HoT", "P3 Meltdown (Magical Multi-Hit / High) - Sacred Soil if Aetherflow ready (10% party mitigation & regen) [8 hits]")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3_50006_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸 · 高压魔法多段AOE（3段），异想的幻光-5%魔伤并+10%群疗", "P3 Burst (Magical Multi-Hit / High) - Fey Illumination (5% magic mitigation & 10% heal boost) [3 hits]")
            .Run(TryFeyIllumination);
        plan.OnMechanic("p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强爆炸 · 中压魔法死刑，生命回生法抬高最大HP并强化受疗", "P3 Violent Burst (Magical Tankbuster / Medium) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强爆炸 · 中压魔法死刑，视资源挂深谋远虑之策兜底", "P3 Violent Burst (Magical Tankbuster / Medium) - Excogitation fallback if Aetherflow ready")
            .Run(TryExcogitation);
        plan.OnMechanic("p3_50006_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸 · 高压魔法多段AOE（4段），炽天附体瞬发群盾与20s持续HoT稳血", "P3 Burst (Magical Multi-Hit / High) - Seraphism (instant party shields & 20s HoT) [4 hits]")
            .Run(TrySeraphism);
        plan.OnMechanic("p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 · 高压魔法全屏AOE，视豆子余量放野战治疗阵-10%减伤并覆HoT", "P3 Almagest (Magical Raidwide / High) - Sacred Soil if Aetherflow ready (10% party mitigation & regen)")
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

    private static void TrySeraph(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { HasPet: true } && IsActionReady(in frame, SummonSeraphKey))
            ctx.InvokeCommand("mit.party.seraph");
    }

    private static void TrySeraphism(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { HasPet: true } && IsActionReady(in frame, SeraphismKey))
            ctx.InvokeCommand("mit.party.seraphism");
    }

    private static void TryFeyIllumination(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { HasPet: true } && IsActionReady(in frame, FeyIlluminationKey))
            ctx.InvokeCommand("mit.party.fey_illumination");
    }

    private static bool IsActionReady(in CombatFrame frame, ActionCatalogKey key) =>
        FrameQuery.Action(in frame, key) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsUsable: true } state
        && (state.CooldownRemainingMs ?? 0) <= 0;
}
