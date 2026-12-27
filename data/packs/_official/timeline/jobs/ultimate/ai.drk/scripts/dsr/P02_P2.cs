using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46317, 54317);
        plan.AllowBurstWindow("p2", 73845, 88845);
        plan.AllowBurstWindow("p2", 106317, 114317);

        plan.OnMechanic("p2_26382_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 黑暗高跳（Physical/TankBuster/Medium）· 至黑之夜", "[MT] P2 Dark High Jump (Physical TankBuster / Medium) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p2_26388_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 暴君之瞳（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 追魂炮（Magical/TankBuster/Lethal）· 暗影墙(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[MT] P2 Soul Tether (Magical TankBuster / Lethal) - Shadow Wall (no Lv92 Vigil trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 追魂炮（Magical/TankBuster/Lethal）· 暗影墙(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[ST] P2 Soul Tether (Magical TankBuster / Lethal) - Shadow Wall (no Lv92 Vigil trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 追魂炮（Magical/TankBuster/Lethal）· 弃明投暗", "[MT] P2 Soul Tether (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 追魂炮（Magical/TankBuster/Lethal）· 弃明投暗", "[ST] P2 Soul Tether (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 追魂炮（Magical/TankBuster/Lethal）· 至黑之夜", "[MT] P2 Soul Tether (Magical TankBuster / Lethal) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 追魂炮（Magical/TankBuster/Lethal）· 至黑之夜", "[ST] P2 Soul Tether (Magical TankBuster / Lethal) - The Blackest Night")
            .Run(TryTbnSelf);
    }

    private static void TryTbnSelf(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp >= 3000 && FrameQuery.ActionReady(in frame, TbnKey))
            ctx.InvokeCommand("mit.self.blackest_night");
    }
}
