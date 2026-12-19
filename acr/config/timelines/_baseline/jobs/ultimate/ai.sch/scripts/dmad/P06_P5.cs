using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Scholar;

public sealed class P06_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 32605);
        plan.AllowBurstWindow("p5-end", 10607, 17636);

        plan.OnMechanic("p5", "p5_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 开场平A（死刑交深谋远虑之策）", "P5 Attack (Physical Tankbuster / Medium) - Excogitation fallback if Aetherflow ready [opener]")
            .Run(TryExcogitation);
        plan.OnMechanic("p5", "p5_47892_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 致命AOE #1（召唤炽天铺慰藉盾）", "P5 _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p5", "p5_47904_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 连续致命AOE（交野战治疗阵）", "P5 _rsv_47904_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p5", "p5_47892_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 致命AOE #2（开炽天附体全队HoT+瞬发盾）", "P5 _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism");
        plan.OnMechanic("p5", "p5_47905_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 致命AOE连击（跑位开疾风怒涛之计）", "P5 _rsv_47905_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p5", "p5_49746_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 中段平A（死刑交深谋远虑之策）", "P5 Attack (Physical Tankbuster / Medium) - Excogitation fallback if Aetherflow ready")
            .Run(TryExcogitation);
        plan.OnMechanic("p5", "p5_49746_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 中段平A（死刑交生命回生法）", "P5 Attack (Physical Tankbuster / Medium) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p5", "p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 扑腾腾究极 #1（致命全屏AOE交野战治疗阵）", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p5", "p5_49738_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 扑腾腾究极 #2（致命全屏AOE交野战治疗阵）", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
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
