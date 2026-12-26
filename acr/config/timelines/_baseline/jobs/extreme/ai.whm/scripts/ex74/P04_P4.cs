using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 5088);

        plan.OnMechanic("p4", "p4_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 脱轨捶打 (物理全屏/高伤) · 礼仪之铃离体群抬", "[H2] P4 Derailment Siege (Physical Raidwide/High) - Liturgy of the Bell (if ready)")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p4", "p4_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷电爆发 (魔法2连死刑/致命) · 水流幕15%单减(MT)", "[H1] P4 Lightning Burst (Magical TB/Lethal, 2 hits) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷电爆发 (魔法2连死刑/致命) · 水流幕15%单减(ST)", "[H2] P4 Lightning Burst (Magical TB/Lethal, 2 hits) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
