using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 流体摆动（Physical/TankBuster/High）· 自生(MT) · 就绪时自生(MT) · Lv86技能，Lv80同步不可用", "[H1] P1 Fluid Swing (Physical TankBuster / High) - Krasis [target=mt] - Krasis if ready (MT) - Lv86 skill, N/A synced Lv80")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 流体摆动（Physical/TankBuster/High）· 自生(ST) · 就绪时自生(ST) · Lv86技能，Lv80同步不可用", "[H2] P1 Fluid Swing (Physical TankBuster / High) - Krasis [target=st] - Krasis if ready (ST) - Lv86 skill, N/A synced Lv80")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p1_18470_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 倾泻（Magical/Raidwide/High）· 坚角清汁", "[H1] P1 Cascade (Magical Raidwide / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18864_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 流体摆动（Physical/TankBuster/High）· 白牛清汁(MT)", "[H1] P1 Fluid Swing (Physical TankBuster / High) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18864_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 流体摆动（Physical/TankBuster/High）· 白牛清汁(ST)", "[H2] P1 Fluid Swing (Physical TankBuster / High) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 万变水波（Magical/MultiHit/Lethal）· 泛输血", "[H1] P1 Protean Wave (Magical MultiHit / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 万变水波（Magical/MultiHit/Lethal）· 整体论", "[H2] P1 Protean Wave (Magical MultiHit / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 万变水波（Magical/MultiHit/Lethal）· 坚角清汁", "[H2] P1 Protean Wave (Magical MultiHit / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 排水（Magical/TankBuster/High）· 自生(MT) · 就绪时自生(MT) · Lv86技能，Lv80同步不可用", "[H1] P1 Drainage (Magical TankBuster / High) - Krasis [target=mt] - Krasis if ready (MT) - Lv86 skill, N/A synced Lv80")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 排水（Magical/TankBuster/High）· 自生(ST) · 就绪时自生(ST) · Lv86技能，Lv80同步不可用", "[H2] P1 Drainage (Magical TankBuster / High) - Krasis [target=st] - Krasis if ready (ST) - Lv86 skill, N/A synced Lv80")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 倾泻（Magical/Raidwide/Lethal）· 整体论", "[H1] P1 Cascade (Magical Raidwide / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 倾泻（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P1 Cascade (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 倾泻（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P1 Cascade (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 倾泻（Magical/Raidwide/Lethal）· 泛输血", "[H2] P1 Cascade (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 阿尔法之剑（Physical/Knockback/Medium）· 防击退 · 运动会防击退（按数字号时机微调）", "[H1] P1 Alpha Sword (Physical Knockback / Medium) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 阿尔法之剑（Physical/Knockback/Medium）· 防击退 · 运动会防击退（按数字号时机微调）", "[H2] P1 Alpha Sword (Physical Knockback / Medium) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1_18516_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 正义飞踢（Magical/Raidwide/High）· 坚角清汁", "[H2] P1 J Kick (Magical Raidwide / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);
    }

    private static void InvokeKrasisMtIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void InvokeKrasisStIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("st"));
    }
}
