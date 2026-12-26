using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Warrior;

public sealed class P03_P3Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.DeclareOption(OptTankSwap, "自动换T (挑衅/退避)", OptOn, OptOn, "off");

        plan.AllowBurstWindow("p3", 19312, 34312);
        plan.AllowBurstWindow("p3", 79312, 87312);
        plan.AllowBurstWindow("p3", 139312, 154312);
        plan.AllowBurstWindow("p3", 199312, 207312);
        plan.AllowBurstWindow("p3", 259312, 274312);
        plan.AllowBurstWindow("p3", 319312, 327312);
        plan.AllowBurstWindow("p3", 379312, 394312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 举世无双的霸王 · 摆脱群盾", "[MT] P3 One and Only - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 举世无双的霸王 · 雪仇团减", "[ST] P3 One and Only - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火焰流 #1 · 换T挑衅接管（选项 tank_swap=on；可选无敌单吃）", "[ST] P3 Great Wall of Fire #1 - Provoke swap in (tank_swap=on; optional invuln)")
            .Run(TryProvokeForSwap);
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火焰流 #1 · 铁壁（可选死斗单吃）", "[ST] P3 Great Wall of Fire #1 - Rampart (optional Holmgang)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 火焰流 #1 · 换T退避给 ST（选项 tank_swap=on）", "[MT] P3 Great Wall of Fire #1 - Shirk to ST (tank_swap=on)")
            .Run(TryShirkForSwap);
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 火焰流 #1 · 原初的勇猛支援搭档", "[MT] P3 Great Wall of Fire #1 - Nascent Flash on co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 大火 #2 · 雪仇团减", "[MT] P3 Fearsome Fireball #2 - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 大火 #2 · 摆脱群盾", "[ST] P3 Fearsome Fireball #2 - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夺命链 #1 · 原初的勇猛支援搭档", "[MT] P3 Foregone Fatality #1 - Nascent Flash on co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夺命链 #1 · 原初的血气", "[ST] P3 Foregone Fatality #1 - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夺命链 #2 · 戮罪/复仇大减", "[ST] P3 Foregone Fatality #2 - Damnation (major mit)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 绝命分断击 · 摆脱群盾", "[MT] P3 Flatliner - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 绝命分断击 · 雪仇团减", "[ST] P3 Flatliner - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 王者陨石震 #1 · 摆脱群盾", "[ST] P3 Majestic Meteowrath #1 - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 重陨石 · 雪仇团减", "[MT] P3 Massive Meteor - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 天顶的主宰 #1 · 摆脱群盾", "[MT] P3 Crown of Arcadia #1 - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 天顶的主宰 #1 · 雪仇团减", "[ST] P3 Crown of Arcadia #1 - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 火焰流 #2 · 换T挑衅换回（选项 tank_swap=on）", "[MT] P3 Great Wall of Fire #2 - Provoke swap back (tank_swap=on)")
            .Run(TryProvokeForSwap);
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 火焰流 #2 · 铁壁", "[MT] P3 Great Wall of Fire #2 - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火焰流 #2 · 换T退避给 MT（选项 tank_swap=on）", "[ST] P3 Great Wall of Fire #2 - Shirk to MT (tank_swap=on)")
            .Run(TryShirkForSwap);
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火焰流 #2 · 原初的勇猛支援搭档", "[ST] P3 Great Wall of Fire #2 - Nascent Flash on co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 天顶的主宰 #2 · 雪仇团减", "[MT] P3 Crown of Arcadia #2 - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 天顶的主宰 #2 · 摆脱群盾", "[ST] P3 Crown of Arcadia #2 - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46164_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 融解轰击 #2 · 战栗抬血上限", "[MT] P3 Atomic Impact #2 - Thrill of Battle")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 轰击 · 戮罪/复仇大减", "[MT] P3 Cosmic Kiss - Damnation (major mit)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 轰击 · 原初的血气", "[MT] P3 Cosmic Kiss - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 轰击 · 原初的勇猛支援搭档", "[ST] P3 Cosmic Kiss - Nascent Flash on co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 天顶的主宰 #3 · 摆脱群盾", "[MT] P3 Crown of Arcadia #3 - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 天顶的主宰 #3 · 雪仇团减", "[ST] P3 Crown of Arcadia #3 - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46174_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 碎心踢 #1 · 铁壁（可选死斗单吃五连）", "[MT] P3 Heartbreak Kick #1 - Rampart (optional Holmgang)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46174_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 碎心踢 #1 · 原初的血气", "[MT] P3 Heartbreak Kick #1 - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 碎心踢 #2 · 铁壁接力碎心踢", "[ST] P3 Heartbreak Kick #2 - Rampart (kick #2 relay)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 碎心踢 #2 · 原初的血气", "[ST] P3 Heartbreak Kick #2 - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryProvokeForSwap(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetOptionEquals(OptTankSwap, OptOn))
        {
            ctx.InvokeCommand(CmdProvoke);
        }
    }

    private static void TryShirkForSwap(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetOptionEquals(OptTankSwap, OptOn))
        {
            ctx.InvokeCommand(CmdShirk);
        }
    }
}
