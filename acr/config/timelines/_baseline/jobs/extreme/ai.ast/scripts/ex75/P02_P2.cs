using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 74895, 82270);

        plan.OnMechanic("p2", "p2_49982_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 1500)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] 虚无大冲击 (魔法击退/中伤) · 沉稳咏唱防击退", "[H1/H2] P2 Looming Emptiness (Magical Knockback/Med) - Surecast (KB immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_50023_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 恶魔之瞳 (小怪阶段背对/死刑窗口) · 耀星威光单减(MT)", "[H1] P2 Demon Eye (Magical TB/Low; adds gaze + interrupt Drain Touch) - Exaltation (MT)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_50023_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 恶魔之瞳 (小怪阶段背对/死刑窗口) · 耀星威光单减(ST)", "[H2] P2 Demon Eye (Magical TB/Low; adds gaze + interrupt Drain Touch) - Exaltation (ST)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
    }
}
