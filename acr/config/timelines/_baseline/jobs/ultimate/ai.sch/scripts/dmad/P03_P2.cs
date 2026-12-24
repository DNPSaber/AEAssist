using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Scholar;

public sealed class P03_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 61417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2", "p2_49740_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 终末双腕 #1（开场致命死刑交深谋远虑之策）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [opener]")
            .Run(TryExcogitation);
        plan.OnMechanic("p2", "p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 遗弃末世（致命AOE前召唤炽天铺慰藉盾）", "P2 Forsaken (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_47808_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 咏唱危机·驱动 #1（连击AOE交野战治疗阵）", "P2 Spelldriver (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_47809_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 咏唱危机·散碎 #3（高伤死刑交深谋远虑之策）", "P2 Spellscatter (Magical Tankbuster / High) - Excogitation fallback if Aetherflow ready")
            .Run(TryExcogitation);
        plan.OnMechanic("p2", "p2_47832_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 未来终结 #1（多段魔法AOE交异想的幻光）", "P2 Future's End (Magical Multi-Hit / High) - Fey Illumination (party magic mitigation & heal boost) [5 hits]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_47810_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 咏唱危机·波动 #5（死刑交生命回生法）", "P2 Spellwave (Magical Tankbuster / High) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_47808_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 咏唱危机·驱动 #3（跑位+AOE开疾风怒涛之计）", "P2 Spelldriver (Magical Raidwide / High) - Expedient (party mitigation & sprint) [2 hits]")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_47832_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 未来终结 #2（多段AOE交野战治疗阵）", "P2 Future's End (Magical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [5 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_47808_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 咏唱危机·驱动 #4（开炽天附体全队HoT+瞬发盾）", "P2 Spelldriver (Magical Raidwide / High) - Seraphism (party instant shields & HoT) [2 hits]")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_47806_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之波动 #7（单保交深谋远虑之策）", "P2 the Path of Light (Magical Tankbuster / Low) - Excogitation fallback if Aetherflow ready")
            .Run(TryExcogitation);
        plan.OnMechanic("p2", "p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 制裁之光（致命全屏AOE交野战治疗阵）", "P2 Light of Judgment (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_47823_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 破坏之翼（致命死刑交深谋远虑之策）", "P2 Wings of Destruction (Magical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [2 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p2", "p2_49740_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 终末双腕 #2（致命死刑交生命回生法）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
    }

    private static void TryExcogitation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 }
            && FrameQuery.Action(in frame, ExcogitationKey) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsUsable: true } state
            && (state.CooldownRemainingMs ?? 0) <= 0)
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}
