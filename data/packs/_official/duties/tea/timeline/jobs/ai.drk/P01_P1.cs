using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 流体摆动（Physical/TankBuster/High）· 铁壁", "[MT] P1 Fluid Swing (Physical TankBuster / High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 流体摆动（Physical/TankBuster/High）· 至黑之夜", "[MT] P1 Fluid Swing (Physical TankBuster / High) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 流体摆动（Physical/TankBuster/High）· 暗影墙/暗影卫", "[ST] P1 Fluid Swing (Physical TankBuster / High) - Shadow Wall/Vigil")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 流体摆动（Physical/TankBuster/High）· 至黑之夜(COTANK) · 支援主T", "[ST] P1 Fluid Swing (Physical TankBuster / High) - The Blackest Night [target=cotank] - support co-tank")
            .Run(TryTbnCoTank);

        plan.OnMechanic("p1_18470_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 倾泻（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[MT] P1 Cascade (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18864_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 流体摆动（Physical/TankBuster/High）· 至黑之夜(COTANK) · 支援副T", "[MT] P1 Fluid Swing (Physical TankBuster / High) - The Blackest Night [target=cotank] - support co-tank")
            .Run(TryTbnCoTank);

        plan.OnMechanic("p1_18864_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 流体摆动（Physical/TankBuster/High）· 铁壁 · 可选无敌单吃/防死", "[ST] P1 Fluid Swing (Physical TankBuster / High) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18864_2", TimelineAnchor.Impact, leadMs: 2800, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 流体摆动（Physical/TankBuster/High）· 挑衅 · 换T挑衅（provoke-only，受 tank_swap 控制）", "[ST] P1 Fluid Swing (Physical TankBuster / High) - Provoke - tank swap Provoke (provoke-only; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p1_18864_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 流体摆动（Physical/TankBuster/High）· 至黑之夜 · 可选无敌单吃/防死", "[ST] P1 Fluid Swing (Physical TankBuster / High) - The Blackest Night - optional invuln")
            .Run(TryTbnSelf);

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 万变水波（Magical/MultiHit/Lethal）· 暗黑布道 · 错峰90s团减", "[MT] P1 Protean Wave (Magical MultiHit / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 万变水波（Magical/MultiHit/Lethal）· 雪仇 · 错峰雪仇", "[ST] P1 Protean Wave (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 排水（Magical/TankBuster/High）· 暗影墙/暗影卫", "[MT] P1 Drainage (Magical TankBuster / High) - Shadow Wall/Vigil")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 排水（Magical/TankBuster/High）· 弃明投暗", "[MT] P1 Drainage (Magical TankBuster / High) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 排水（Magical/TankBuster/High）· 至黑之夜", "[MT] P1 Drainage (Magical TankBuster / High) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 排水（Magical/TankBuster/High）· 弃明投暗", "[ST] P1 Drainage (Magical TankBuster / High) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 排水（Magical/TankBuster/High）· 至黑之夜", "[ST] P1 Drainage (Magical TankBuster / High) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 倾泻（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P1 Cascade (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 倾泻（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s团减", "[ST] P1 Cascade (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 阿尔法之剑（Physical/Knockback/Medium）· 防击退 · 运动会防击退（按数字号时机微调）", "[MT] P1 Alpha Sword (Physical Knockback / Medium) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 阿尔法之剑（Physical/Knockback/Medium）· 防击退 · 运动会防击退（按数字号时机微调）", "[ST] P1 Alpha Sword (Physical Knockback / Medium) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1_18516_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 正义飞踢（Magical/Raidwide/High）· 暗黑布道 · 错峰90s团减", "[MT] P1 J Kick (Magical Raidwide / High) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }

    private static void TrySwapProvoke(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("util.provoke");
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
