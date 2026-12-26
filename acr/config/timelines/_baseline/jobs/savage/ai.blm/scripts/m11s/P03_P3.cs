using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.BlackMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 39312);
        plan.AllowBurstWindow("p3", 139312, 159312);
        plan.AllowBurstWindow("p3", 259312, 279312);
        plan.AllowBurstWindow("p3", 379312, 396312);

        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 大火 #2 · 昏乱（魔法团减）", "[D4] P3 Fearsome Fireball #2 - Addle (magic mit)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 大火 #2 · 魔罩护盾", "[D4] P3 Fearsome Fireball #2 - Manaward")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 重陨石 · 昏乱（魔法团减）", "[D4] P3 Massive Meteor - Addle (magic mit)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 重陨石 · 魔罩护盾", "[D4] P3 Massive Meteor - Manaward")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46163_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 遮天陨石 · 昏乱（魔法团减）", "[D4] P3 Mammoth Meteor - Addle (magic mit)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 天顶的主宰 #3 · 魔罩护盾", "[D4] P3 Crown of Arcadia #3 - Manaward")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }
}
