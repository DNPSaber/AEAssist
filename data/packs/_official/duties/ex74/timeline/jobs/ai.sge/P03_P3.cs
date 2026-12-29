using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 54163);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 雷电爆发 (魔法2连死刑/致命) · 白牛清汁(MT)", "[H1] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 雷电爆发 (魔法2连死刑/致命) · 白牛清汁(ST)", "[H2] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 无控急行 (物理全屏/致命) · 坚角清汁10%团减", "[H1] P3 Unlimited Express (Physical Raidwide/Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 无控急行 (物理全屏/致命) · 坚角清汁10%团减", "[H2] P3 Unlimited Express (Physical Raidwide/Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 雷电爆发 (魔法2连死刑/致命) · 输血单盾(MT)", "[H1] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Haima (MT)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 雷电爆发 (魔法2连死刑/致命) · 输血单盾(ST)", "[H2] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Haima (ST)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 以太射线 (魔法死刑/轻伤) · 白牛清汁(MT)", "[H1] P3 Aetherial Ray (Magical TB/Low) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 以太射线 (魔法死刑/轻伤) · 白牛清汁(ST)", "[H2] P3 Aetherial Ray (Magical TB/Low) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 无尽狂奔 (物理全屏/致命) · 坚角清汁10%团减", "[H1] P3 Runaway Train (Physical Raidwide/Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 无尽狂奔 (物理全屏/致命) · 坚角清汁10%团减", "[H2] P3 Runaway Train (Physical Raidwide/Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 雷电爆发 (魔法2连死刑/致命) · 白牛清汁(MT)", "[H1] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 雷电爆发 (魔法2连死刑/致命) · 白牛清汁(ST)", "[H2] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
