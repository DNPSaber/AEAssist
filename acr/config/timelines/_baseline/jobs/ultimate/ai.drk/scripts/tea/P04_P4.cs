using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.DarkKnight;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 83430);

        plan.OnMechanic("p4_18540_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 大火炎放射（Magical/MultiHit/Medium）· 暗黑布道 · 错峰90s团减", "[ST] P4 Flarethrower (Magical MultiHit / Medium) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 神罚射线（Magical/TankBuster/Lethal）· 暗影墙/暗影卫 · 可选无敌单吃", "[MT] P4 Chastening Heat (Magical TankBuster / Lethal) - Shadow Wall/Vigil - optional invuln")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 神罚射线（Magical/TankBuster/Lethal）· 弃明投暗 · 可选无敌单吃", "[MT] P4 Chastening Heat (Magical TankBuster / Lethal) - Dark Mind - optional invuln")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 神罚射线（Magical/TankBuster/Lethal）· 暗影墙/暗影卫 · 可选无敌单吃", "[ST] P4 Chastening Heat (Magical TankBuster / Lethal) - Shadow Wall/Vigil - optional invuln")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 神罚射线（Magical/TankBuster/Lethal）· 弃明投暗 · 可选无敌单吃", "[ST] P4 Chastening Heat (Magical TankBuster / Lethal) - Dark Mind - optional invuln")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 圣炎（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌覆盖三连圣炎", "[MT] P4 Divine Spear (Magical TankBuster / Lethal) - Rampart - optional invuln carryover")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 圣炎（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（full-swap，受 tank_swap 控制）", "[MT] P4 Divine Spear (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (full-swap; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 圣炎（Magical/TankBuster/Lethal）· 至黑之夜 · 可选无敌覆盖三连圣炎", "[MT] P4 Divine Spear (Magical TankBuster / Lethal) - The Blackest Night - optional invuln carryover")
            .Run(TryTbnSelf);

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 圣炎（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌覆盖三连圣炎", "[ST] P4 Divine Spear (Magical TankBuster / Lethal) - Rampart - optional invuln carryover")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 圣炎（Magical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援主T", "[ST] P4 Divine Spear (Magical TankBuster / Lethal) - The Blackest Night [target=cotank] - support co-tank")
            .Run(TryTbnCoTank);

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 圣炎（Magical/TankBuster/Lethal）· 退避 · 换T退避给MT（受 tank_swap 控制）", "[ST] P4 Divine Spear (Magical TankBuster / Lethal) - Shirk - tank swap Shirk to MT (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p4_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 阿尔法之剑（Physical/Knockback/High）· 防击退 · 运动会防击退（按数字号时机微调）", "[MT] P4 Alpha Sword (Physical Knockback / High) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 阿尔法之剑（Physical/Knockback/High）· 防击退 · 运动会防击退（按数字号时机微调）", "[ST] P4 Alpha Sword (Physical Knockback / High) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 百万神圣（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P4 Mega Holy (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 百万神圣（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s团减", "[ST] P4 Mega Holy (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 百万神圣（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s团减", "[MT] P4 Mega Holy (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 百万神圣（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P4 Mega Holy (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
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
