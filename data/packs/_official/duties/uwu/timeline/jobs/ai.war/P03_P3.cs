using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Warrior;

public sealed class P03_P3Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31699, 44024);
        plan.AllowBurstWindow("p3", 44024, 59024);
        plan.AllowBurstWindow("p3", 70830, 78830);
        plan.AllowBurstWindow("p3", 130830, 138492);

        plan.OnMechanic("p3_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 怒震 · 雪仇", "[MT] Tumult - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 大地之怒 · 雪仇", "[ST] Earthen Fury - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11288_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 怒震 · 雪仇", "[ST] Tumult - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 怒震 · 摆脱", "[MT] Tumult - mit.party.shake_it_off")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11110_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 大地粉碎 · 摆脱", "[ST] Geocrush - mit.party.shake_it_off")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11106_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 碎岩 · 换T挑衅（tank_swap=on）", "[MT] Rock Buster - Provoke swap in (tank_swap=on)")
            .Run(TryProvokeForSwap);
        plan.OnMechanic("p3_11106_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 碎岩 · 换T退避给 MT（tank_swap=on）", "[ST] Rock Buster - Shirk to MT (tank_swap=on)")
            .Run(TryShirkForSwap);
        plan.OnMechanic("p3_11107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 山崩 · 铁壁", "[MT] Mountain Buster - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 山崩 · 铁壁", "[MT] Mountain Buster - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11106_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 碎岩 · 戮罪/复仇", "[MT] Rock Buster - mit.self.vengeance")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11107_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 山崩 · 原初的血气/直觉 (Lv82+)", "[MT] Mountain Buster - mit.self.bloodwhetting (Lv82+)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11107_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 山崩 · 原初的勇猛支援搭档 (Lv76+)", "[ST] Mountain Buster - mit.ally.nascent_flash on cotank (Lv76+)")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_11107_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 山崩 · 原初的血气/直觉 (Lv82+)", "[MT] Mountain Buster - mit.self.bloodwhetting (Lv82+)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11107_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 山崩 · 原初的勇猛支援搭档 (Lv76+)", "[ST] Mountain Buster - mit.ally.nascent_flash on cotank (Lv76+)")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
    }

    private static void TryProvokeForSwap(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals(OptTankSwap, OptOn))
            return;

        ctx.InvokeCommand(CmdProvoke);
    }

    private static void TryShirkForSwap(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals(OptTankSwap, OptOn))
            return;

        ctx.InvokeCommand(CmdShirk);
    }
}
