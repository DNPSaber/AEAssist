using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 18812, 38812);
        plan.AllowBurstWindow("p3", 138812, 158812);
        plan.AllowBurstWindow("p3", 258812, 278812);
        plan.AllowBurstWindow("p3", 378812, 396312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 8000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 举世无双的霸王 · 中间学派群盾", "[H1] P3 One and Only - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 举世无双的霸王 · 副位命运之轮", "[H2] P3 One and Only - Alt Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 火焰流 #1 · 擢升给 ST", "[H1/H2] P3 Great Wall of Fire #1 - Exaltation on ST")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 大火 #2 · 副位中间学派", "[H2] P3 Fearsome Fireball #2 - Alt Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 大火 #2 · 命运之轮", "[H1] P3 Fearsome Fireball #2 - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 夺命链 #1 · 擢升给 ST", "[H1/H2] P3 Foregone Fatality #1 - Exaltation on ST")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 夺命链 #2 · 天星交错给 ST", "[H1/H2] P3 Foregone Fatality #2 - Celestial Intersection on ST")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 绝命分断击 · 中间学派群盾", "[H1] P3 Flatliner - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 重陨石 · 命运之轮", "[H1] P3 Massive Meteor - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 重陨石 · 副位命运之轮", "[H2] P3 Massive Meteor - Alt Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天顶的主宰 #1 · 中间学派群盾", "[H1] P3 Crown of Arcadia #1 - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 天顶的主宰 #1 · 副位中间学派", "[H2] P3 Crown of Arcadia #1 - Alt Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 火焰流 #2 · 擢升给 MT", "[H1/H2] P3 Great Wall of Fire #2 - Exaltation on MT")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天顶的主宰 #2 · 命运之轮", "[H1] P3 Crown of Arcadia #2 - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46164_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 融解轰击 #2 · 天星交错给 MT", "[H1/H2] P3 Atomic Impact #2 - Celestial Intersection on MT")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 轰击 · 擢升给 MT", "[H1/H2] P3 Cosmic Kiss - Exaltation on MT")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 天顶的主宰 #3 · 副位命运之轮", "[H2] P3 Crown of Arcadia #3 - Alt Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天顶的主宰 #3 · 命运之轮", "[H1] P3 Crown of Arcadia #3 - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 碎心踢 #2 · 天星交错给 ST", "[H1/H2] P3 Heartbreak Kick #2 - Celestial Intersection on ST")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
