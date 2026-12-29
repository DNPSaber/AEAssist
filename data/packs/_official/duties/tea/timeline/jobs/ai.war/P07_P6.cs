using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Warrior;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 81785);
        plan.AllowBurstWindow("p6", 134579, 142579);
        plan.AllowBurstWindow("p6", 197913, 212913);
        plan.AllowBurstWindow("p6", 317913, 332913);
        plan.AllowBurstWindow("p6", 374579, 382579);

        plan.OnMechanic("p6_18573_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 群体断罪（Magical/MultiHit/Low）· 雪仇 · 错峰雪仇", "[MT] P6 Collective Reprobation (Magical MultiHit / Low) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18573_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 群体断罪（Magical/MultiHit/Low）· 摆脱 · 错峰90s团减", "[MT] P6 Collective Reprobation (Magical MultiHit / Low) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 连带神判（Magical/Raidwide/High）· 摆脱 · 错峰90s团减", "[ST] P6 Plaint of Solidarity (Magical Raidwide / High) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 加重诛罚（Magical/TankBuster/High）· 铁壁", "[MT] P6 Ordained Capital Punishment (Magical TankBuster / High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 加重诛罚（Magical/TankBuster/High）· 原初的血气 · Lv80为原初的直觉", "[MT] P6 Ordained Capital Punishment (Magical TankBuster / High) - Bloodwhetting - Lv80: Raw Intuition")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 加重诛罚（Magical/TankBuster/High）· 原初的血气 · Lv80为原初的直觉", "[ST] P6 Ordained Capital Punishment (Magical TankBuster / High) - Bloodwhetting - Lv80: Raw Intuition")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 诛罚（Magical/TankBuster/Lethal）· 复仇/戮罪", "[MT] P6 Ordained Punishment (Magical TankBuster / Lethal) - Vengeance/Damnation")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 诛罚（Magical/TankBuster/Lethal）· 退避 · 换T退避给ST（受 tank_swap 控制）", "[MT] P6 Ordained Punishment (Magical TankBuster / Lethal) - Shirk - tank swap Shirk to ST (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 3200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 诛罚（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（full-swap，受 tank_swap 控制）", "[ST] P6 Ordained Punishment (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (full-swap; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 诛罚（Magical/TankBuster/Lethal）· 铁壁", "[ST] P6 Ordained Punishment (Magical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 诛罚（Magical/TankBuster/Lethal）· 复仇/戮罪", "[ST] P6 Ordained Punishment (Magical TankBuster / Lethal) - Vengeance/Damnation")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 连带神判（Magical/Raidwide/High）· 摆脱 · 错峰90s团减", "[MT] P6 Plaint of Solidarity (Magical Raidwide / High) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 加重诛罚（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌逃课 #2", "[MT] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Rampart - optional invuln #2")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 加重诛罚（Magical/TankBuster/Lethal）· 原初的血气 · 可选无敌逃课 #2 · Lv80为原初的直觉", "[MT] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Bloodwhetting - optional invuln #2 - Lv80: Raw Intuition")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 加重诛罚（Magical/TankBuster/Lethal）· 原初的血气 · 可选无敌逃课 #2 · Lv80为原初的直觉", "[ST] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Bloodwhetting - optional invuln #2 - Lv80: Raw Intuition")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18577_2", TimelineAnchor.Impact, leadMs: 2900, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 诛罚（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（full-swap，受 tank_swap 控制）", "[MT] P6 Ordained Punishment (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (full-swap; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p6_18577_2", TimelineAnchor.Impact, leadMs: 1300, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 诛罚（Magical/TankBuster/Lethal）· 退避 · 换T退避给MT（受 tank_swap 控制）", "[ST] P6 Ordained Punishment (Magical TankBuster / Lethal) - Shirk - tank swap Shirk to MT (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 株连（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P6 Irresistible Grace (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 株连（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[ST] P6 Irresistible Grace (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 加重诛罚（Magical/TankBuster/Lethal）· 复仇/戮罪 · 可选无敌逃课 #3", "[MT] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Vengeance/Damnation - optional invuln #3")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 加重诛罚（Magical/TankBuster/Lethal）· 原初的血气 · 可选无敌逃课 #3 · Lv80为原初的直觉", "[MT] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Bloodwhetting - optional invuln #3 - Lv80: Raw Intuition")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 加重诛罚（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌逃课 #3", "[ST] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Rampart - optional invuln #3")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 加重诛罚（Magical/TankBuster/Lethal）· 复仇/戮罪 · 可选无敌逃课 #3", "[ST] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Vengeance/Damnation - optional invuln #3")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 加重诛罚（Magical/TankBuster/Lethal）· 原初的血气 · 可选无敌逃课 #3 · Lv80为原初的直觉", "[ST] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Bloodwhetting - optional invuln #3 - Lv80: Raw Intuition")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18577_3", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 诛罚（Magical/TankBuster/Lethal）· 退避 · 换T退避给ST（受 tank_swap 控制）", "[MT] P6 Ordained Punishment (Magical TankBuster / Lethal) - Shirk - tank swap Shirk to ST (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p6_18577_3", TimelineAnchor.Impact, leadMs: 3200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 诛罚（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（full-swap，受 tank_swap 控制）", "[ST] P6 Ordained Punishment (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (full-swap; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 株连（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[MT] P6 Irresistible Grace (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 株连（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P6 Irresistible Grace (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }

    private static void TrySwapProvoke(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("util.provoke");
    }

    private static void TrySwapShirk(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("ShirkOtherTank");
    }
}
