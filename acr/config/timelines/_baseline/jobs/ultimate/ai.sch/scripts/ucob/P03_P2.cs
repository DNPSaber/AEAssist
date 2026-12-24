using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Scholar;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 4355);
        plan.AllowBurstWindow("p2", 109355, 124355);

        plan.OnMechanic("p2", "p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束 #1（全屏AOE交野战治疗阵）", "P2 Thermionic Beam (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_9927_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 雷光链 #3（死刑/单保交深谋远虑之策）", "P2 Chain Lightning (Magical Tankbuster / Low) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_9909_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 巴哈姆特之爪 #2（死刑连击交生命回生法）", "P2 Bahamut's Claw (Physical Tankbuster / Low) - Protraction (max HP & healing boost) [5 hits]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 凶鸟尖喙（高伤死刑交深谋远虑之策）", "P2 Ravensbeak (Physical Tankbuster / High) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_9920_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 陨石流（连击前召唤炽天铺慰藉盾）", "P2 Meteor Stream (Physical Multi-Hit / High) - Summon Seraph (party Consolation shields) [4 hits]")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
    }
}
