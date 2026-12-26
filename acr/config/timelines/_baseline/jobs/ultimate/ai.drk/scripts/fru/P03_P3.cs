using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 68172);
        plan.AllowBurstWindow("p3", 105432, 113432);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[ST] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑暗爆炎（Magical/TankBuster/Lethal）· 弃明投暗", "[MT] P3 Dark Fire III (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 黑暗爆炎（Magical/TankBuster/Lethal）· 弃明投暗", "[ST] P3 Dark Fire III (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40277_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑暗神圣（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P3 Dark Unholy (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑色光环（Physical/TankBuster/Lethal）· 铁壁", "[MT] P3 Black Halo (Physical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑色光环（Physical/TankBuster/Lethal）· 暗影卫", "[MT] P3 Black Halo (Physical TankBuster / Lethal) - Shadowed Vigil")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑色光环（Physical/TankBuster/Lethal）· 奉献", "[MT] P3 Black Halo (Physical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑色光环（Physical/TankBuster/Lethal）· 至黑之夜 · 魔力充足时叠加黑盾", "[MT] P3 Black Halo (Physical TankBuster / Lethal) - The Blackest Night - poll until MP ready")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 黑色光环（Physical/TankBuster/Lethal）· 铁壁", "[ST] P3 Black Halo (Physical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 黑色光环（Physical/TankBuster/Lethal）· 奉献(COTANK) · 支援主T", "[ST] P3 Black Halo (Physical TankBuster / Lethal) - Oblation [target=cotank] - support MT")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 黑色光环（Physical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援主T黑盾", "[ST] P3 Black Halo (Physical TankBuster / Lethal) - The Blackest Night [target=cotank] - support MT")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 脉冲星震波（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[MT] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 脉冲星震波（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 记忆终结（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P3 Memory's End (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 记忆终结（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[ST] P3 Memory's End (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
