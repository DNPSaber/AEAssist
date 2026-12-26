using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-door", "p1");

        plan.OnPhaseEnter("p1")
            .Note("进入战斗：关闭自动治疗与地星绑定，由时间轴精确安排减伤", "On combat start: disable auto-heal & Earthly Star so timeline controls mitigation")
            .Run(DisableAutoHealAndStar);

        plan.AllowBurstWindow("p1-door", 4500, 24500);
        plan.AllowBurstWindow("p1-door", 124500, 144500);
        plan.AllowBurstWindow("p1", 4500, 24500);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 172528);

        plan.OnMechanic("p1-door_25308_1", TimelineAnchor.Impact, leadMs: 2400, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1-DOOR 坚定信仰（Physical/Knockback/Medium）· 防击退 · 机制防击退", "[H1] P1-DOOR Faith Unmoving (Physical Knockback / Medium) - Anti-KB - anti-KB mechanic immunity")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1-door_25308_1", TimelineAnchor.Impact, leadMs: 2400, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1-DOOR 坚定信仰（Physical/Knockback/Medium）· 防击退 · 机制防击退", "[H2] P1-DOOR Faith Unmoving (Physical Knockback / Medium) - Anti-KB - anti-KB mechanic immunity")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1-door_25310_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1-DOOR 天火（Magical/Raidwide/High）· 命运之轮", "[H1] P1-DOOR Heavensflame (Magical Raidwide / High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 阿斯卡隆之威（Physical/TankBuster/High）· 擢升(MT)", "[H1] P1 Ascalon's Might (Physical TankBuster / High) - Exaltation [target=mt]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 阿斯卡隆之威（Physical/TankBuster/High）· 擢升(ST)", "[H2] P1 Ascalon's Might (Physical TankBuster / High) - Exaltation [target=st]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 穿天（Magical/MultiHit/Lethal）· 中间学派", "[H1] P1 Skyward Leap (Magical MultiHit / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25551_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 邪龙魔炎（Magical/Raidwide/Lethal）· 命运之轮", "[H2] P1 the Dragon's Rage (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25299_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 圣光剑舞（Physical/TankBuster/High）· 天星交错(MT)", "[H1] P1 Holy Bladedance (Physical TankBuster / High) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25299_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 圣光剑舞（Physical/TankBuster/High）· 天星交错(ST)", "[H2] P1 Holy Bladedance (Physical TankBuster / High) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 古代爆震（Magical/Raidwide/Lethal）· 大宇宙", "[H1] P1 Ancient Quaga (Magical Raidwide / Lethal) - Macrocosmos")
            .Run(TryMacrocosmos);

        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 天踵（Physical/TankBuster/Lethal）· 擢升(MT)", "[H1] P1 Heavenly Heel (Physical TankBuster / Lethal) - Exaltation [target=mt]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 天踵（Physical/TankBuster/Lethal）· 擢升(ST)", "[H2] P1 Heavenly Heel (Physical TankBuster / Lethal) - Exaltation [target=st]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);

        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 灭绝之诗（Magical/Raidwide/Lethal）· 中间学派", "[H2] P1 Final Chorus (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
    }

    private static void DisableAutoHealAndStar(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.ApplyMutation("mut.heal.off");
        ctx.ApplyMutation("mut.divination_star.off");
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 2500))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }

    private static void TryMacrocosmos(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, MacrocosmosKey))
            ctx.InvokeCommand("mit.party.macrocosmos");
    }
}
