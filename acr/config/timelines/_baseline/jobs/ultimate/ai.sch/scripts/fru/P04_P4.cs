using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Scholar;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 26808);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);

        plan.OnMechanic("p4", "p4_40174_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 忘却的此岸（双体开场AOE交野战治疗阵）", "P4 Edge of Oblivion (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen) [opener]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_40239_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 光与暗的龙诗（致命全屏AOE交异想的幻光）", "P4 Darklit Dragonsong (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_40284_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 真夜舞蹈 #1（致命死刑交深谋远虑之策）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready")
            .Run(TryExcogitation);
        plan.OnMechanic("p4", "p4_40285_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 真夜舞蹈 #2（致命死刑交生命回生法）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 无尽顿悟 #1（分摊AOE交野战治疗阵）", "P4 Morn Afah (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_40298_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 时间结晶（大运动会开炽天附体全队HoT+瞬发盾）", "P4 Crystallize Time (Magical Raidwide / Lethal) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_40280_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 黑暗暴风（时间结晶跑位开疾风怒涛之计）", "P4 Dark Aero III (Magical Raidwide / Lethal) - Expedient (party mitigation & sprint) [2 hits]")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_40241_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 圣龙气息（撞头死刑交深谋远虑之策）", "P4 Longing of the Lost (Magical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [2 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p4", "p4_40289_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 碎灵一击（死刑交生命回生法）", "P4 Spirit Taker (Physical Tankbuster / Medium) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_40332_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 神圣之翼（落地前召唤炽天铺慰藉盾）", "P4 Hallowed Wings (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields) [post-retarget]")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_40250_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 无尽顿悟 #2（压血收尾AOE交野战治疗阵）", "P4 Morn Afah (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [finale]")
            .UseCommand("mit.party.sacred_soil")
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
