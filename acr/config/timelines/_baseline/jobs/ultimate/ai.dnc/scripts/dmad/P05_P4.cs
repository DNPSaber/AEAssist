using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dancer;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 93898);
        plan.AllowBurstWindow("p4", 133898, 141898);
        plan.AllowBurstWindow("p4", 193898, 213898);
        plan.AllowBurstWindow("p4", 253898, 261898);

        plan.OnMechanic("p4_47858_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P4 狂乱全屏AOE #1（卡奥斯艾克斯迪斯开场高伤交治疗之华尔兹抬血）", "P4 _rsv_47858_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / High) - Curing Waltz (party heal) [opener]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命多段分摊（一运阶段高伤多段交防守之桑巴）", "P4 _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Shield Samba (party mitigation) [8 hits]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P4 狂乱全屏AOE #2（中段致命AOE交治疗之华尔兹抬血）", "P4 _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 二运致命多段（高伤多段机制交防守之桑巴）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Shield Samba (party mitigation) [3 hits]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47875_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P4 尾段致命全屏AOE（收尾连续大伤害前交治疗之华尔兹抬血）", "P4 _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Curing Waltz (party heal) [finale]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
