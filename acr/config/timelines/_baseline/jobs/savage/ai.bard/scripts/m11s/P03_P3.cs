using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Bard;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19_312, 39_312);
        plan.AllowBurstWindow("p3", 139_312, 159_312);
        plan.AllowBurstWindow("p3", 259_312, 279_312);
        plan.AllowBurstWindow("p3", 379_312, 396_312);

        plan.OnMechanic("p3", "p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 举世无双的霸王（P2转场高危全屏AOE交行吟）", "P3 One and Only (Physical Raidwide / Lethal) - Troubadour (party mitigation) [intermission]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 大火（第2次高危连续全屏AOE交大地神增疗）", "P3 Fearsome Fireball (Magical Raidwide / Lethal) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 绝命分断击（高危全屏物理AOE交行吟）", "P3 Flatliner (Physical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 重陨石（高危多段魔法分摊交大地神增疗）", "P3 Massive Meteor (Magical Multi-Hit / Lethal) - Nature's Minne (party healing boost) [8 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 天顶的主宰（第1次终盘全屏AOE交行吟）", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Troubadour (party mitigation) [finale]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 王者陨石震（多段高伤AOE交大地神增疗）", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Nature's Minne (party healing boost) [4 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 天顶的主宰（第3次终盘全屏AOE交行吟）", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Troubadour (party mitigation) [finale]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
