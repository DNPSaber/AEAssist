using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Machinist;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19_312, 34_312);
        plan.AllowBurstWindow("p3", 139_312, 154_312);
        plan.AllowBurstWindow("p3", 259_312, 274_312);
        plan.AllowBurstWindow("p3", 379_312, 394_312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 举世无双的霸王 — 转场致命物理全团，提前 3s 策动减伤", "P3 One and Only (Physical Raidwide / Lethal) - Tactician (party mitigation) [intermission]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 火焰流 — 致命魔法死刑（2 连），提前 3s 武装解除降伤", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 绝命分断击 — 致命物理全团，提前 3s 策动减伤", "P3 Flatliner (Physical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 重陨石 — 8 连致命全团陨石（接爆炸），提前 3s 武装解除降伤", "P3 Massive Meteor (Magical Multi-Hit / Lethal) - Dismantle (party mitigation) [8 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 天顶的主宰 #1 — 致命物理全团，提前 3s 策动减伤", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46169_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 王者陨石震 — 4 连魔法全团高伤，转好后提前 2.5s 武装解除降伤", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Dismantle (party mitigation) [4 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 天顶的主宰 #3 — 终盘致命物理全团，提前 3s 策动减伤", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Tactician (party mitigation) [finale]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
