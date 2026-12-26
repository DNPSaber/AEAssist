using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Warrior;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 49163);
        plan.AllowBurstWindow("p3", 91778, 99778);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 戮罪40%大减", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Damnation")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 戮罪40%大减", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Damnation")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 无控急行 (物理全屏/致命) · 雪仇团减", "[MT] P3 Unlimited Express (Physical Raidwide/Lethal) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 无控急行 (物理全屏/致命) · 摆脱团盾", "[ST] P3 Unlimited Express (Physical Raidwide/Lethal) - Shake It Off")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 原初的血气", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 铁壁20%减伤", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 原初的勇猛援护MT", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Nascent Flash (cotank)")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("nascent-flash", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 铁壁20%减伤", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 以太射线 (魔法死刑/轻伤) · 原初的血气", "[MT] P3 Aetherial Ray (Magical TB/Low) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 以太射线 (魔法死刑/轻伤) · 原初的血气", "[ST] P3 Aetherial Ray (Magical TB/Low) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 无尽狂奔 (物理全屏/致命) · 摆脱团盾", "[MT] P3 Runaway Train (Physical Raidwide/Lethal) - Shake It Off")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 无尽狂奔 (物理全屏/致命) · 雪仇团减", "[ST] P3 Runaway Train (Physical Raidwide/Lethal) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 冲击波 (魔法全屏/高伤) · 雪仇团减", "[MT] P3 Shockwave (Magical Raidwide/High) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 1000, windowMs: 1000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 原初的血气", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 铁壁20%减伤", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 原初的血气", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 铁壁20%减伤", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
