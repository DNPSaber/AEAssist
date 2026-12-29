using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Monk;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 54849);
        plan.AllowBurstWindow("p3", 94849, 102849);
        plan.AllowBurstWindow("p3", 154849, 174849);
        plan.AllowBurstWindow("p3", 214849, 222849);
        plan.AllowBurstWindow("p3", 274849, 294849);
        plan.AllowBurstWindow("p3", 334849, 342849);
        plan.AllowBurstWindow("p3", 394849, 414849);
        plan.AllowBurstWindow("p3", 454849, 462849);
        plan.AllowBurstWindow("p3", 514849, 534849);
        plan.AllowBurstWindow("p3", 574849, 582849);
        plan.AllowBurstWindow("p3", 634849, 654849);
        plan.AllowBurstWindow("p3", 694849, 700849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 境中奇焰 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] Arcadia Aflame (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1] 强力魔法 (MultiHit/Magical/High) · 真言群疗增效（D1/D2通用）", "[D1] Mighty Magic (Magical MultiHit / High) - Mantra (party heal boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 魔力爆发 (MultiHit/Magical/High) · 金刚极意个人减伤", "[D1/D2] Mana Burst (Magical MultiHit / High) - Riddle of Earth (personal mit)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1] 境中奇焰 (Raidwide/Magical/Lethal) · 真言群疗增效（D1/D2通用）", "[D1] Arcadia Aflame (Magical Raidwide / Lethal) - Mantra (party heal boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 境中奇焰 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] Arcadia Aflame (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 双重飞踢 (TankBuster/Physical/Lethal) · 牵制（10%物理死刑，D1轴）", "[D1] Double Sobat (Physical TankBuster / Lethal) - Feint (10% physical TB, D1 rotation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 境中奇梦 (Raidwide/Magical/Lethal) · 金刚极意个人减伤", "[D1/D2] Idyllic Dream (Magical Raidwide / Lethal) - Riddle of Earth (personal mit)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 真言群疗增效（D1/D2通用）", "[D1] Lindwurm's Meteor (Magical Raidwide / Lethal) - Mantra (party heal boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] Lindwurm's Meteor (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 林德布鲁姆闪耀 (MultiHit/Magical/High) · 金刚极意个人减伤", "[D1/D2] Lindwurm's Glare (Magical MultiHit / High) - Riddle of Earth (personal mit)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 境中奇梦 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D1轴）", "[D1] Idyllic Dream (Magical Raidwide / Lethal) - Feint (5% magic mit, D1 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1] 境中奇梦 (Raidwide/Magical/Lethal) · 真言群疗增效（D1/D2通用）", "[D1] Idyllic Dream (Magical Raidwide / Lethal) - Mantra (party heal boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }
}
