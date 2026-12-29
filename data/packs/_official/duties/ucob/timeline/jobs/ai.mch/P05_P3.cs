using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Machinist;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 92_347, 112_517);
        plan.AllowBurstWindow("p3", 121991, 127517);
        plan.AllowBurstWindow("p3", 238260, 245585);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 十亿核爆（Magical/Raidwide/Lethal）· 策动团减（Lv56）", "[D3] P3 Gigaflare (Magical Raidwide / Lethal) - Tactician (party mit, Lv56)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 天崩地裂（Magical/Raidwide/Lethal）· 策动团减（Lv56）", "[D3] P3 Heavensfall (Magical Raidwide / Lethal) - Tactician (party mit, Lv56)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 十亿核爆 · 武装解除（Lv62）", "[D3] P3 Gigaflare - Dismantle (Lv62)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 十亿核爆 · 武装解除（Lv62）", "[D3] P3 Gigaflare - Dismantle (Lv62)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
