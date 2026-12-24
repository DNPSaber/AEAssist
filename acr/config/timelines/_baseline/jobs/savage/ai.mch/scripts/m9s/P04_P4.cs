using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Machinist;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 74_607, 89_607);
        plan.AllowBurstWindow("p4", 194_607, 209_607);

        plan.OnMechanic("p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命的闭幕曲 — 致命魔法全团，提前 3s 策动减伤", "P4 Finale Fatale (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 音速流散 — 致命死刑接全团高伤，提前 3s 武装解除同步覆盖", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 粗暴之雨 — 终盘全团多段魔法伤害，提前 3s 策动减伤", "P4 Brutal Rain (Magical Raidwide / Medium) - Tactician (party mitigation) [finale]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
