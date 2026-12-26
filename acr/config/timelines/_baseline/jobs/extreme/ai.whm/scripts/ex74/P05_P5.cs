using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 31718);
        plan.AllowBurstWindow("p5", 136718, 151718);

        plan.OnMechanic("p5", "p5_45706_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 脱轨捶打 (物理3连死刑/致命) · 神祝祷单盾(MT)", "[H1] P5 Derailment Siege (Physical TB/Lethal, 3 hits) - Divine Benison (MT)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45706_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 脱轨捶打 (物理3连死刑/致命) · 神祝祷单盾(ST)", "[H2] P5 Derailment Siege (Physical TB/Lethal, 3 hits) - Divine Benison (ST)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 掉落 (物理2连全屏/高伤) · 全大赦", "[H1] P5 Plummet (Physical Raidwide/High, 2 hits) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 掉落 (物理2连全屏/高伤) · 节制10%团减+20%增疗", "[H2] P5 Plummet (Physical Raidwide/High, 2 hits) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 掉落 (物理3连多段/高伤) · 节制10%团减+20%增疗", "[H1] P5 Plummet (Physical MultiHit/High, 3 hits) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 掉落 (物理3连多段/高伤) · 全大赦", "[H2] P5 Plummet (Physical MultiHit/High, 3 hits) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 雷电爆发 (魔法2连死刑/致命) · 神祝祷单盾(MT)", "[H1] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Divine Benison (MT)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 雷电爆发 (魔法2连死刑/致命) · 神祝祷单盾(ST)", "[H2] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Divine Benison (ST)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45707_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 脱轨捶打 (物理死刑/致命) · 水流幕15%单减(MT)", "[H1] P5 Derailment Siege (Physical TB/Lethal) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45707_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 脱轨捶打 (物理死刑/致命) · 水流幕15%单减(ST)", "[H2] P5 Derailment Siege (Physical TB/Lethal) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45669_4", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 掉落 (物理多段/轻伤) · 礼仪之铃离体群抬", "[H1] P5 Plummet (Physical MultiHit/Low) - Liturgy of the Bell")
            .UseCommand("mit.party.liturgy")
            .RetryUntilWindowEnd()
            .Confirm("liturgy-of-the-bell", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45681_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 雷转质射线 (魔法死刑/高伤) · 神祝祷单盾(MT)", "[H1] P5 Electray (Magical TB/High) - Divine Benison (MT)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45681_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 雷转质射线 (魔法死刑/高伤) · 神祝祷单盾(ST)", "[H2] P5 Electray (Magical TB/High) - Divine Benison (ST)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
