using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 神罚射线（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌连吃神罚+圣炎", "[MT] P3 Chastening Heat (Magical TankBuster / Lethal) - Rampart - optional invuln for Chastening+Divine Spear")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 神罚射线（Magical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援副T", "[MT] P3 Chastening Heat (Magical TankBuster / Lethal) - The Blackest Night [target=cotank] - support co-tank")
            .Run(TryTbnCoTank);

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 神罚射线（Magical/TankBuster/Lethal）· 弃明投暗 · 可选无敌连吃神罚+圣炎", "[MT] P3 Chastening Heat (Magical TankBuster / Lethal) - Dark Mind - optional invuln for Chastening+Divine Spear")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 神罚射线（Magical/TankBuster/Lethal）· 退避 · 换T退避给ST（受 tank_swap 控制）", "[MT] P3 Chastening Heat (Magical TankBuster / Lethal) - Shirk - tank swap Shirk to ST (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 神罚射线（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（full-swap，受 tank_swap 控制）", "[ST] P3 Chastening Heat (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (full-swap; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 神罚射线（Magical/TankBuster/Lethal）· 弃明投暗 · 可选无敌连吃神罚+圣炎", "[ST] P3 Chastening Heat (Magical TankBuster / Lethal) - Dark Mind - optional invuln for Chastening+Divine Spear")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 神罚射线（Magical/TankBuster/Lethal）· 至黑之夜 · 可选无敌连吃神罚+圣炎", "[ST] P3 Chastening Heat (Magical TankBuster / Lethal) - The Blackest Night - optional invuln for Chastening+Divine Spear")
            .Run(TryTbnSelf);
    }

    private static void TrySwapProvoke(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("util.provoke");
    }

    private static void TrySwapShirk(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("ShirkOtherTank");
    }

    private static void TryTbnSelf(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp >= 3000 && FrameQuery.ActionReady(in frame, TbnKey))
            ctx.InvokeCommand("mit.self.blackest_night");
    }

    private static void TryTbnCoTank(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp >= 3000 && FrameQuery.ActionReady(in frame, TbnKey))
            ctx.InvokeCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"));
    }
}
