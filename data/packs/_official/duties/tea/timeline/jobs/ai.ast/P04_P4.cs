using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Astrologian;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");
    private const uint MacrocosmosStatusId = 2718u;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 88430);

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 神罚射线（Magical/TankBuster/Lethal）· 天星交错(MT)", "[H1] P4 Chastening Heat (Magical TankBuster / Lethal) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 神罚射线（Magical/TankBuster/Lethal）· 天星交错(ST)", "[H2] P4 Chastening Heat (Magical TankBuster / Lethal) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 圣炎（Magical/TankBuster/Lethal）· 擢升(MT) · Lv86技能，Lv80同步不可用", "[H1] P4 Divine Spear (Magical TankBuster / Lethal) - Exaltation [target=mt] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 圣炎（Magical/TankBuster/Lethal）· 擢升(ST) · Lv86技能，Lv80同步不可用", "[H2] P4 Divine Spear (Magical TankBuster / Lethal) - Exaltation [target=st] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 阿尔法之剑（Physical/Knockback/High）· 防击退 · 运动会防击退（按数字号时机微调）", "[H1] P4 Alpha Sword (Physical Knockback / High) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 阿尔法之剑（Physical/Knockback/High）· 防击退 · 运动会防击退（按数字号时机微调）", "[H2] P4 Alpha Sword (Physical Knockback / High) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_19025_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 净化射线（Magical/Raidwide/High）· 命运之轮", "[H2] P4 Incinerating Heat (Magical Raidwide / High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 百万神圣（Magical/Raidwide/Lethal）· 大宇宙 · Lv90技能，Lv80同步不可用", "[H1] P4 Mega Holy (Magical Raidwide / Lethal) - Macrocosmos - Lv90 skill, N/A synced Lv80")
            .Run(TryMacrocosmos);

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 百万神圣（Magical/Raidwide/Lethal）· 命运之轮", "[H1] P4 Mega Holy (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 百万神圣（Magical/Raidwide/Lethal）· 中间学派", "[H2] P4 Mega Holy (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 百万神圣（Magical/Raidwide/Lethal）· 中间学派", "[H1] P4 Mega Holy (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 百万神圣（Magical/Raidwide/Lethal）· 大宇宙 · Lv90技能，Lv80同步不可用", "[H2] P4 Mega Holy (Magical Raidwide / Lethal) - Macrocosmos - Lv90 skill, N/A synced Lv80")
            .Run(TryMacrocosmos);
    }

    private static void TryMacrocosmos(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.AoeDisabled
            || FrameQuery.HasOwnedStatus(in frame, MacrocosmosStatusId)
            || !FrameQuery.ActionReadyForExplicitTarget(in frame, MacrocosmosKey))
        {
            return;
        }

        ctx.InvokeCommand("mit.party.macrocosmos");
    }
}
