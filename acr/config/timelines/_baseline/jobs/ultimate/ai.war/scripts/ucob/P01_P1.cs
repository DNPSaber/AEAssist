using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.DeclareOption(OptTankSwap, "自动换T (挑衅/退避)", OptOn, OptOn, "off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 135645);

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 死刑 · 换T挑衅（受 tank_swap 控制）", "[ST] P1 Death Sentence - Swap Provoke (gated by tank_swap)")
            .Run(TryProvokeForSwap);

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 死刑 · 换T退避给 ST（受 tank_swap 控制）", "[MT] P1 Death Sentence - Swap Shirk to ST (gated by tank_swap)")
            .Run(TryShirkForSwap);

        plan.OnMechanic("p1", "p1_9897_2", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 死刑 · 换T挑衅（受 tank_swap 控制）", "[MT] P1 Death Sentence - Swap Provoke (gated by tank_swap)")
            .Run(TryProvokeForSwap);

        plan.OnMechanic("p1", "p1_9897_2", TimelineAnchor.Impact, leadMs: 200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 死刑 · 换T退避给 MT（受 tank_swap 控制）", "[ST] P1 Death Sentence - Swap Shirk to MT (gated by tank_swap)")
            .Run(TryShirkForSwap);

        plan.OnMechanic("p1", "p1_9897_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 死刑 · 换T挑衅（受 tank_swap 控制）", "[ST] P1 Death Sentence - Swap Provoke (gated by tank_swap)")
            .Run(TryProvokeForSwap);

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 火球（Magical/Raidwide/Lethal）· 雪仇团减", "[MT] P1 Fireball (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9900_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 火球（Magical/Raidwide/Lethal）· 雪仇团减", "[MT] P1 Fireball (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9900_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 火球（Magical/Raidwide/Lethal）· 摆脱群盾", "[MT] P1 Fireball (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 火球（Magical/Raidwide/Lethal）· 摆脱群盾", "[ST] P1 Fireball (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9896_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 垂直下落（Physical/TankBuster/Medium）· 铁壁20%减伤", "[MT] P1 Plummet (Physical TankBuster / Medium) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9896_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 垂直下落（Physical/TankBuster/Medium）· 铁壁20%减伤", "[ST] P1 Plummet (Physical TankBuster / Medium) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 死刑（Physical/TankBuster/Lethal）· 铁壁20%减伤", "[MT] P1 Death Sentence (Physical TankBuster / Lethal) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 死刑（Physical/TankBuster/Lethal）· 铁壁20%减伤", "[ST] P1 Death Sentence (Physical TankBuster / Lethal) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 死刑（Physical/TankBuster/High）· 复仇大减", "[MT] P1 Death Sentence (Physical TankBuster / High) - Vengeance (major personal mit)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 死刑（Physical/TankBuster/High）· 复仇大减", "[ST] P1 Death Sentence (Physical TankBuster / High) - Vengeance (major personal mit)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9896_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 垂直下落（Physical/TankBuster/High）· 战栗抬血线", "[MT] P1 Plummet (Physical TankBuster / High) - Thrill of Battle (max HP & heal boost)")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9896_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 垂直下落（Physical/TankBuster/High）· 战栗抬血线", "[ST] P1 Plummet (Physical TankBuster / High) - Thrill of Battle (max HP & heal boost)")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 死刑（Physical/TankBuster/High）· 原初的直觉（70级同步）", "[MT] P1 Death Sentence (Physical TankBuster / High) - Raw Intuition / Bloodwhetting (Lv70 synced)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 死刑（Physical/TankBuster/High）· 原初的直觉（70级同步）", "[ST] P1 Death Sentence (Physical TankBuster / High) - Raw Intuition / Bloodwhetting (Lv70 synced)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 死刑（Physical/TankBuster/High）· 原初的直觉（70级同步）", "[MT] P1 Death Sentence (Physical TankBuster / High) - Raw Intuition / Bloodwhetting (Lv70 synced)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 死刑（Physical/TankBuster/High）· 原初的直觉（70级同步）", "[ST] P1 Death Sentence (Physical TankBuster / High) - Raw Intuition / Bloodwhetting (Lv70 synced)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 死刑（Physical/TankBuster/Lethal）· 原初的直觉（70级同步）", "[MT] P1 Death Sentence (Physical TankBuster / Lethal) - Raw Intuition / Bloodwhetting (Lv70 synced)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 死刑（Physical/TankBuster/Lethal）· 原初的直觉（70级同步）", "[ST] P1 Death Sentence (Physical TankBuster / Lethal) - Raw Intuition / Bloodwhetting (Lv70 synced)")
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
