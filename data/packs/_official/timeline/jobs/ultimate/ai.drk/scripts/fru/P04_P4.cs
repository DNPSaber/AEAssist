using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.DarkKnight;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 26808);
        plan.AllowBurstWindow("p4", 64068, 72068);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[MT] P4 Somber Dance (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 奉献", "[MT] P4 Somber Dance (Physical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 至黑之夜 · 魔力充足时叠加黑盾", "[MT] P4 Somber Dance (Physical TankBuster / Lethal) - The Blackest Night - poll until MP ready")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 暗影卫 · 可选无敌处理", "[ST] P4 Somber Dance (Physical TankBuster / Lethal) - Shadowed Vigil - optional invuln")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 奉献(COTANK) · 支援主T", "[ST] P4 Somber Dance (Physical TankBuster / Lethal) - Oblation [target=cotank] - support MT")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援主T黑盾", "[ST] P4 Somber Dance (Physical TankBuster / Lethal) - The Blackest Night [target=cotank] - support MT")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40285_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[ST] P4 Somber Dance (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 无尽顿悟（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P4 Morn Afah (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40298_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 时间结晶（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P4 Crystallize Time (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40241_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 圣龙气息（Magical/TankBuster/High）· 弃明投暗", "[MT] P4 Holy Dragon Breath (Magical TankBuster / High) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40241_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 圣龙气息（Magical/TankBuster/High）· 弃明投暗", "[ST] P4 Holy Dragon Breath (Magical TankBuster / High) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40280_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 黑暗暴风（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[MT] P4 Dark Blizzard III (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[MT] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Run(TryAntiKb);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[ST] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Run(TryAntiKb);

        plan.OnMechanic("p4_40332_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 神圣之翼（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[ST] P4 Hallowed Wings (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 无尽顿悟（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P4 Morn Afah (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }

    private static void TryAntiKb(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("util.anti_kb");
    }
}
