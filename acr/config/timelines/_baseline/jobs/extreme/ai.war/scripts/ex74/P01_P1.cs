using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 67148);

        plan.OnMechanic("p1", "p1_45677_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("[All] P1 超增压抽雾 (物理击退/中伤) · 亲疏自行防击退", "[All] P1 Dead Man's Windpipe (Physical Knockback/Medium) - Arm's Length (anti-knockback)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45696_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 超增压抽雾 (魔法死刑/轻伤) · 原初的勇猛援护MT", "[ST] P1 Dead Man's Windpipe (Magical TB/Low) - Nascent Flash (cotank)")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("nascent-flash", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 无控急行 (物理全屏/致命) · 雪仇团减", "[MT] P1 Unlimited Express (Physical Raidwide/Lethal) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 无控急行 (物理全屏/致命) · 摆脱团盾", "[MT] P1 Unlimited Express (Physical Raidwide/Lethal) - Shake It Off")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
    }
}
