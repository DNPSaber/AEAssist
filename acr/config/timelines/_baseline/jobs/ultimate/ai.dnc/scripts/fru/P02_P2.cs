using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Dancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17047, 25047);
        plan.AllowBurstWindow("p2", 77047, 97047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 224787);
        plan.AllowBurstWindow("p2", 257047, 265047);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘（开场致命AOE交防守之桑巴）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [opener]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P2 神圣射线（镜子阶段致命AOE交治疗之华尔兹抬血）", "P2 Hallowed Ray (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控（一运致命AOE交防守之桑巴）", "P2 Light Rampant (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P2 绝对零度（转场狂暴致命AOE交治疗之华尔兹抬血）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Curing Waltz (party heal) [intermission]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（光之泛滥结束致命AOE交防守之桑巴）", "P2 Junction (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
