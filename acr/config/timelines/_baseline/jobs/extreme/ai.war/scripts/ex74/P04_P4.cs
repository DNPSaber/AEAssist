using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Warrior;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 5088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4", "p4_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 脱轨捶打 (物理全屏/高伤) · 摆脱团盾", "[ST] P4 Derailment Siege (Physical Raidwide/High) - Shake It Off")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45714_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 重雷 (魔法多段/轻伤) · 雪仇团减", "[MT] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45713_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷光雨 (魔法死刑/中伤) · 原初的血气", "[MT] P4 Hail of Thunder (Magical TB/Medium) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45713_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷光雨 (魔法死刑/中伤) · 原初的勇猛援护MT", "[ST] P4 Hail of Thunder (Magical TB/Medium) - Nascent Flash (cotank)")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("nascent-flash", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45714_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 重雷 (魔法多段/轻伤) · 雪仇团减", "[ST] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
