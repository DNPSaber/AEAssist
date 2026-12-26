using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Pictomancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 39312);
        plan.AllowBurstWindow("p3", 79312, 87312);
        plan.AllowBurstWindow("p3", 139312, 159312);
        plan.AllowBurstWindow("p3", 199312, 207312);
        plan.AllowBurstWindow("p3", 259312, 279312);
        plan.AllowBurstWindow("p3", 319312, 327312);
        plan.AllowBurstWindow("p3", 379312, 396312);

        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 大火 #2 · 昏乱（魔法团减）", "[D4] P3 Fearsome Fireball #2 - Addle (magic mit)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 大火 #2 · 守护之涂鸦群盾", "[D4] P3 Fearsome Fireball #2 - Tempera Grassa")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 重陨石 · 昏乱（魔法团减）", "[D4] P3 Massive Meteor - Addle (magic mit)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 重陨石 · 守护之涂鸦群盾", "[D4] P3 Massive Meteor - Tempera Grassa")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46163_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 遮天陨石 · 昏乱（魔法团减）", "[D4] P3 Mammoth Meteor - Addle (magic mit)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 天顶的主宰 #3 · 守护之涂鸦群盾", "[D4] P3 Crown of Arcadia #3 - Tempera Grassa")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
