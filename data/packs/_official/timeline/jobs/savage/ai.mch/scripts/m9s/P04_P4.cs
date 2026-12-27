using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Machinist;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 74_607, 89_607);
        plan.AllowBurstWindow("p4", 194_607, 209_607);

        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 致命的闭幕曲 (魔法全屏/致命) · 策动90s团减", "[D3] P4 Finale Fatale (Magical Raidwide/Lethal) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 粗暴之雨 (魔法收尾AOE/中伤) · 策动90s团减", "[D3] P4 Brutal Rain (Magical Raidwide/Med, finale) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45982_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 音速流散 (魔法全屏/高伤) · 武装解除团减", "[D3] P4 Ultrasonic Spread (Magical Raidwide/High, 2 hits) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
