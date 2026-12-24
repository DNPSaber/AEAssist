using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.OnPhaseEnter("p1").ApplyMutation("mut.heal.off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1", "p1_50179_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 恶狠狠毁荡 #1（双T死刑交深谋远虑之策）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [tank swap]")
            .Run(TryExcogitation);
        plan.OnMechanic("p1", "p1_50401_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 恶狠狠毁荡 #1后段（死刑交生命回生法）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 爆炸（多段魔法伤害交异想的幻光）", "P1 Explosion (Magical Multi-Hit / Lethal) - Fey Illumination (party magic mitigation & heal boost) [4 hits]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_47786_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 爆炸（召唤炽天铺慰藉盾）", "P1 Explosion (Magical Multi-Hit / Lethal) - Summon Seraph (party Consolation shields) [4 hits]")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 制裁之光 #1（致命全屏AOE交野战治疗阵）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_50722_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 制裁之光 #1（跑位阶段开疾风怒涛之计）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_49739_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 超驱动 #1（致命死刑交深谋远虑之策）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [tank swap, 3 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p1", "p1_50179_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 恶狠狠毁荡 #2（死刑交生命回生法）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 制裁之光 #2（致命全屏AOE交野战治疗阵）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_49739_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 超驱动 #2（致命死刑交深谋远虑之策）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [tank swap, 3 hits]")
            .Run(TryExcogitation);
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
