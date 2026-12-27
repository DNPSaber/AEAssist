using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey LiturgyKey = new("liturgy-of-the-bell");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 83430);

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 神罚射线（Magical/TankBuster/Lethal）· 神祝祷(MT)", "[H1] P4 Chastening Heat (Magical TankBuster / Lethal) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 神罚射线（Magical/TankBuster/Lethal）· 神祝祷(ST)", "[H2] P4 Chastening Heat (Magical TankBuster / Lethal) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 圣炎（Magical/TankBuster/Lethal）· 水流幕(MT) · Lv86技能，Lv80同步不可用", "[H1] P4 Divine Spear (Magical TankBuster / Lethal) - Aquaveil [target=mt] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 圣炎（Magical/TankBuster/Lethal）· 水流幕(ST) · Lv86技能，Lv80同步不可用", "[H2] P4 Divine Spear (Magical TankBuster / Lethal) - Aquaveil [target=st] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 阿尔法之剑（Physical/Knockback/High）· 防击退 · 运动会防击退（按数字号时机微调）", "[H1] P4 Alpha Sword (Physical Knockback / High) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 阿尔法之剑（Physical/Knockback/High）· 防击退 · 运动会防击退（按数字号时机微调）", "[H2] P4 Alpha Sword (Physical Knockback / High) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_19025_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 净化射线（Magical/Raidwide/High）· 全大赦", "[H2] P4 Incinerating Heat (Magical Raidwide / High) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 百万神圣（Magical/Raidwide/Lethal）· 礼仪之铃 · Lv90技能，Lv80同步不可用", "[H1] P4 Mega Holy (Magical Raidwide / Lethal) - Liturgy of the Bell - Lv90 skill, N/A synced Lv80")
            .Run(TryLiturgy);

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 百万神圣（Magical/Raidwide/Lethal）· 节制", "[H1] P4 Mega Holy (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 百万神圣（Magical/Raidwide/Lethal）· 全大赦", "[H1] P4 Mega Holy (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 百万神圣（Magical/Raidwide/Lethal）· 礼仪之铃 · Lv90技能，Lv80同步不可用", "[H2] P4 Mega Holy (Magical Raidwide / Lethal) - Liturgy of the Bell - Lv90 skill, N/A synced Lv80")
            .Run(TryLiturgy);

        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 百万神圣（Magical/Raidwide/Lethal）· 节制", "[H2] P4 Mega Holy (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, LiturgyKey))
            ctx.InvokeCommand("mit.party.liturgy");
    }
}
