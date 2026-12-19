using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 73845, 88845);

        plan.OnMechanic("p2", "p2_26382_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 堕天龙炎冲（高跳死刑交生命回生法）", "P2 Dark High Jump (Physical Tankbuster / Medium) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p2", "p2_26388_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 暴君之瞳 #1（全屏AOE交野战治疗阵）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p2", "p2_26388_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 暴君之瞳 #2（四塔前召唤炽天铺慰藉盾）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p2", "p2_26396_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 追魂炮（麻将后双T死刑交深谋远虑之策）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [2 hits]")
            .UseCommand("mit.ally.excogitation");
        plan.OnMechanic("p2", "p2_26416_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 尾段平A（死刑交生命回生法）", "P2 attack (Magical Tankbuster / Low) - Protraction (max HP & healing boost) [finale]")
            .UseCommand("mit.ally.protraction");
    }
}
