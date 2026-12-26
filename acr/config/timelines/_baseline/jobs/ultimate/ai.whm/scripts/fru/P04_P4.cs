using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey LiturgyKey = new("liturgy-of-the-bell");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 26808);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);

        plan.OnMechanic("p4_40239_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 光与暗的龙诗（Magical/Raidwide/Lethal）· 礼仪之铃", "[H1] P4 Darklit Dragonsong (Magical Raidwide / Lethal) - Liturgy of the Bell")
            .Run(TryCastLiturgy);

        plan.OnMechanic("p4_40239_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 光与暗的龙诗（Magical/Raidwide/Lethal）· 节制", "[H2] P4 Darklit Dragonsong (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40239_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 光与暗的龙诗（Magical/Raidwide/Lethal）· 全大赦", "[H2] P4 Darklit Dragonsong (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 水流幕(MT)", "[H1] P4 Somber Dance (Physical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 神祝祷(MT)", "[H1] P4 Somber Dance (Physical TankBuster / Lethal) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 水流幕(ST)", "[H2] P4 Somber Dance (Physical TankBuster / Lethal) - Aquaveil [target=st]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 神祝祷(ST)", "[H2] P4 Somber Dance (Physical TankBuster / Lethal) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 无尽顿悟（Magical/Raidwide/Lethal）· 全大赦", "[H1] P4 Morn Afah (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40298_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 时间结晶（Magical/Raidwide/Lethal）· 节制", "[H1] P4 Crystallize Time (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40280_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 黑暗暴风（Magical/Raidwide/Lethal）· 礼仪之铃", "[H2] P4 Dark Blizzard III (Magical Raidwide / Lethal) - Liturgy of the Bell")
            .Run(TryCastLiturgy);

        plan.OnMechanic("p4_40280_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 黑暗暴风（Magical/Raidwide/Lethal）· 全大赦", "[H2] P4 Dark Blizzard III (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[H1] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Run(TryAntiKb);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[H2] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Run(TryAntiKb);

        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 无尽顿悟（Magical/Raidwide/Lethal）· 全大赦", "[H1] P4 Morn Afah (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, LiturgyKey))
            ctx.InvokeCommand("mit.party.liturgy");
    }

    private static void TryAntiKb(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("util.anti_kb");
    }
}
