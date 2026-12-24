using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.WhiteMage;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 4355);
        plan.AllowBurstWindow("p2", 109355, 124355);

        plan.OnMechanic("p2_9927_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 雷光链（点名传导伤害前补神祝祷）", "P2 Chain Lightning (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_9917_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 热离子光束（全屏分摊AOE交全大赦）", "P2 Thermionic Beam (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_9909_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 巴哈姆特之爪（五连爪击前交神祝祷）", "P2 Bahamut's Claw (Physical Tankbuster / Low) - Divine Benison (single-target shield) [5 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 凶鸟尖喙（死刑读条前交神祝祷）", "P2 Ravensbeak (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_9920_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 慢击杀陨石流（多段分摊前交全大赦）", "P2 Meteor Stream (Physical Multi-Hit / High) - Plenary Indulgence (party AoE heal boost) [4 hits]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }
}
