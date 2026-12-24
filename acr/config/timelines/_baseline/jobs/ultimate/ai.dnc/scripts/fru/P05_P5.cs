using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Dancer;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 10605);
        plan.AllowBurstWindow("p5", 113217, 133217);
        plan.AllowBurstWindow("p5", 143552, 151552);
        plan.AllowBurstWindow("p5", 203552, 211552);
        plan.AllowBurstWindow("p5", 233217, 253217);
        plan.AllowBurstWindow("p5", 263552, 271552);
        plan.AllowBurstWindow("p5", 323552, 331552);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑 #1（开场致命AOE交防守之桑巴）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Shield Samba (party mitigation) [opener]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（双光暗翼后致命AOE交防守之桑巴）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P5 光尘之剑 #2（致命全屏AOE交治疗之华尔兹抬血）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑 #3（三轮地火致命AOE交防守之桑巴）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P5 死亡轮回 #3（尾段连续分摊交治疗之华尔兹抬血）", "P5 Akh Morn (Magical Raidwide / Lethal) - Curing Waltz (party heal) [finale]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
