using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46317, 54317);
        plan.AllowBurstWindow("p2", 73845, 88845);
        plan.AllowBurstWindow("p2", 106317, 114317);

        plan.OnMechanic("p2_26382_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 黑暗高跳（Physical/TankBuster/Medium）· 圣盾阵", "[MT] P2 Dark High Jump (Physical TankBuster / Medium) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_26388_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 暴君之瞳（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 追魂炮（Magical/TankBuster/Lethal）· 警戒(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[MT] P2 Soul Tether (Magical TankBuster / Lethal) - Sentinel (no Lv92 Guardian trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 追魂炮（Magical/TankBuster/Lethal）· 警戒(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[ST] P2 Soul Tether (Magical TankBuster / Lethal) - Sentinel (no Lv92 Guardian trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 追魂炮（Magical/TankBuster/Lethal）· 圣盾阵", "[MT] P2 Soul Tether (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 追魂炮（Magical/TankBuster/Lethal）· 圣盾阵", "[ST] P2 Soul Tether (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
