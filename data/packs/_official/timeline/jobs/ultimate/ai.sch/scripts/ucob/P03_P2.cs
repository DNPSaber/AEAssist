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
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 热离子光束 · 野战治疗阵10%减伤（Lv50）", "[H1] P2 Thermionic Beam - Sacred Soil (Lv50)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9925_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 烈火球 · 野战治疗阵10%减伤（Lv50）", "[H1] P2 Fireball - Sacred Soil (Lv50)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 热离子光束 · 野战治疗阵10%减伤（Lv50）", "[H2] P2 Thermionic Beam - Sacred Soil (Lv50)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9925_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 烈火球 · 野战治疗阵10%减伤（Lv50）", "[H2] P2 Fireball - Sacred Soil (Lv50)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 热离子光束 · 异想的幻光（Lv20）", "[H2] P2 Thermionic Beam - Fey Illumination (Lv20)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 热离子光束 · 召唤炽天（Lv80+，70级同步不可用）", "[H1] P2 Thermionic Beam - Summon Seraph (Lv80+)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 巴哈姆特之爪 · 深谋远虑之策（Lv62）", "[H1] P2 Bahamut's Claw - Excogitation [target=mt] (Lv62)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 巴哈姆特之爪 · 深谋远虑之策（Lv62）", "[H2] P2 Bahamut's Claw - Excogitation [target=st] (Lv62)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 凶鸟尖喙 · 深谋远虑之策（Lv62）", "[H1] P2 Ravensbeak - Excogitation [target=mt] (Lv62)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 凶鸟尖喙 · 深谋远虑之策（Lv62）", "[H2] P2 Ravensbeak - Excogitation [target=st] (Lv62)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 凶鸟尖喙 · 生命回生法（Lv86+，70级同步不可用）", "[H1] P2 Ravensbeak - Protraction [target=mt] (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 凶鸟尖喙 · 生命回生法（Lv86+，70级同步不可用）", "[H2] P2 Ravensbeak - Protraction [target=st] (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
