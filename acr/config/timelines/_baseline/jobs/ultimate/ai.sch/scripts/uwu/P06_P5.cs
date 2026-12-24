using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Scholar;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82235, 97235);

        plan.OnMechanic("p5", "p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 魔导核爆（开场AOE交异想的幻光）", "P5 Tank Purge (Magical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost) [opener]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11129_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 吸附式以太炸弹 #1（高伤死刑交生命回生法）", "P5 Viscous Aetheroplasm (Magical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 追踪射线 #1（致命死刑交深谋远虑之策）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 一运怒震（连击跑位开疾风怒涛之计）", "P5 Tumult (Magical Multi-Hit / Medium) - Expedient (party mitigation & sprint) [13 hits]")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 一运尾段寒风之啸（致命AOE交野战治疗阵）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [finale]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11130_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 引爆吸附式炸弹 #2（死刑交生命回生法）", "P5 Viscous Aetheroplasm (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_11131_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 追踪射线 #2（致命死刑交深谋远虑之策）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
    }
}
