using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Paladin;

public sealed class P03_P3Script : ITimelineJobScript
{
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
            .Note("[MT] P3 神罚射线（Magical/TankBuster/Lethal）· 干预(COTANK) · 支援副T", "[MT] P3 Chastening Heat (Magical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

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
            .Note("[ST] P3 神罚射线（Magical/TankBuster/Lethal）· 干预(COTANK) · 支援主T", "[ST] P3 Chastening Heat (Magical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 神罚射线（Magical/TankBuster/Lethal）· 盾阵/圣盾阵 · 可选无敌连吃神罚+圣炎", "[ST] P3 Chastening Heat (Magical TankBuster / Lethal) - Sheltron - optional invuln for Chastening+Divine Spear")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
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
}
