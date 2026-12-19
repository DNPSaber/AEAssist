using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Pictomancer;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 42397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 162397);

        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限火蛇夺浪：致命双全屏，开启昏乱", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
        plan.OnMechanic("p4_46511_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限水蛇夺浪：高伤害双全屏，叠加守护之涂鸦", "P4 Xtreme Watersnaking (Magical Raidwide / High) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa");
    }
}
