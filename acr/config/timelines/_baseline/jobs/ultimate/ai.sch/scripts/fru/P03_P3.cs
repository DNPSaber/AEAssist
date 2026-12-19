using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 68172);

        plan.OnMechanic("p3", "p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 时间压缩·绝（开场致命AOE召唤炽天铺慰藉盾）", "P3 Ultimate Relativity (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields) [opener]")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p3", "p3_40276_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑暗爆炎（连线阶段单保交深谋远虑之策）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [2 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p3", "p3_40277_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑暗神圣 #1（一运分摊多段伤害交野战治疗阵）", "P3 Unholy Darkness (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3", "p3_40277_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑暗神圣 #3（连续魔法AOE交异想的幻光）", "P3 Unholy Darkness (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p3", "p3_40264_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 破盾前后平A（死刑交生命回生法）", "P3 Attack (Magical Tankbuster / Medium) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3", "p3_40282_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波 #1（致命全屏AOE交野战治疗阵）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3", "p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑色光环（致命死刑交深谋远虑之策）", "P3 Black Halo (Physical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready")
            .Run(TryExcogitation);
        plan.OnMechanic("p3", "p3_40271_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 启示录黑暗狂水（跑位分摊开疾风怒涛之计）", "P3 Dark Water III (Magical Raidwide / Medium) - Expedient (party mitigation & sprint) [2 hits]")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p3", "p3_40182_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 暗夜舞蹈（引导死刑交深谋远虑之策）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready")
            .Run(TryExcogitation);
        plan.OnMechanic("p3", "p3_40264_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 启示录后平A（死刑交生命回生法）", "P3 Attack (Magical Tankbuster / Medium) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3", "p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波 #2（致命全屏AOE交野战治疗阵）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3", "p3_40335_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 记忆终结（狂暴读条前召唤炽天铺慰藉盾）", "P3 Memory's End (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph");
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
