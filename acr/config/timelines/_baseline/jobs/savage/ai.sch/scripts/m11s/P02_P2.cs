using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48497, 63497);

        plan.OnMechanic("p2_46101_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重彗星 (全场AOE/魔法) - 预铺野战治疗阵", "P2 Crushing Comet (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重打击 (全场AOE/高伤物理) - 异想的幻光 (+10%治疗助力抬血)", "P2 Heavy Weight (Physical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE/致命物理) - 召唤炽天准备慰藉双群盾", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46116_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("霸王飓风 (多段AOE/高伤魔法) - 预铺野战治疗阵", "P2 Eye of the Hurricane (Magical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_47082_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("统治的战舞 (全场AOE/高伤物理) - 炽天附体 (20s全队HoT+瞬发盾)", "P2 Dance of Domination (Physical Raidwide / High) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重打击 (全场AOE/高伤物理) - 预铺野战治疗阵", "P2 Heavy Weight (Physical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46107_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重打击连段 (全场AOE/高伤物理) - 疾风怒涛 (-10%减伤20s+移速)", "P2 Heavy Weight (Physical Raidwide / High) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
    }

    private static void TryExcogitationIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}
