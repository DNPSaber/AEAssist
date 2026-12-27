using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 49163);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 雷电爆发 (魔法2连死刑/致命) · 水流幕15%单减(MT)", "[H1] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 雷电爆发 (魔法2连死刑/致命) · 水流幕15%单减(ST)", "[H2] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 无控急行 (物理全屏/致命) · 节制10%团减+20%增疗", "[H1] P3 Unlimited Express (Physical Raidwide/Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 无控急行 (物理全屏/致命) · 全大赦", "[H2] P3 Unlimited Express (Physical Raidwide/Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 雷电爆发 (魔法2连死刑/致命) · 神祝祷单盾(MT)", "[H1] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Divine Benison (MT)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 雷电爆发 (魔法2连死刑/致命) · 神祝祷单盾(ST)", "[H2] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Divine Benison (ST)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 以太射线 (魔法死刑/轻伤) · 水流幕15%单减(MT)", "[H1] P3 Aetherial Ray (Magical TB/Low) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 以太射线 (魔法死刑/轻伤) · 水流幕15%单减(ST)", "[H2] P3 Aetherial Ray (Magical TB/Low) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 无尽狂奔 (物理全屏/致命) · 全大赦", "[H1] P3 Runaway Train (Physical Raidwide/Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 无尽狂奔 (物理全屏/致命) · 节制10%团减+20%增疗", "[H2] P3 Runaway Train (Physical Raidwide/Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 冲击波 (魔法全屏/高伤) · 节制10%团减+20%增疗", "[H1] P3 Shockwave (Magical Raidwide/High) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 雷电爆发 (魔法2连死刑/致命) · 水流幕15%单减(MT)", "[H1] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 雷电爆发 (魔法2连死刑/致命) · 水流幕15%单减(ST)", "[H2] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
