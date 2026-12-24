using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Machinist;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8_217);
        plan.AllowBurstWindow("p5", 113_217, 128_217);
        plan.AllowBurstWindow("p5", 233_217, 248_217);
        plan.AllowBurstWindow("p5", 353_217, 363_552);

        plan.OnMechanic("p5", "p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑 #1（潘多拉开场致命AOE交策动）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Tactician (party mitigation) [opener]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼 #1（首轮双T死刑交武装解除）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Dismantle (party mitigation) [tank swap]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（高伤全屏AOE交策动）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_40314_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼 #2（次轮双T死刑交武装解除）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑 #3（末段致命全屏AOE交策动）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
