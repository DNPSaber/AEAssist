using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13525);
        plan.AllowBurstWindow("p2", 13525, 28525);

        plan.OnMechanic("p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 地狱之火炎 · 全大赦", "[H1] Hellfire - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 烈焰焚烧 · 水流幕 (MT) (Lv86+)", "[H1] Incinerate - Aquaveil (mt) (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 烈焰焚烧 · 神祝祷 (MT)", "[H1] Incinerate - Divine Benison (mt)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11099_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 灼热咆哮 · 神祝祷 (ST)", "[H1] Inferno Howl - Divine Benison (st)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 地狱之火炎 · 全大赦", "[H2] Hellfire - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 烈焰焚烧 · 水流幕 (MT) (Lv86+)", "[H2] Incinerate - Aquaveil (mt) (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 烈焰焚烧 · 神祝祷 (MT)", "[H2] Incinerate - Divine Benison (mt)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11099_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 灼热咆哮 · 神祝祷 (ST)", "[H2] Inferno Howl - Divine Benison (st)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 火神爆裂 · 沉稳咏唱防击退", "[H1] Vulcan Burst - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 火神爆裂 · 沉稳咏唱防击退", "[H2] Vulcan Burst - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
    }
}
