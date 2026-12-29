using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82235, 99023);

        plan.OnMechanic("p5", "p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔导核爆 · 坚角清汁 (Lv78+)", "[H2] Tank Purge - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 寒风之啸 · 坚角清汁 (Lv78+)", "[H2] Mistral Shriek - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔导核爆 · 泛输血 (Lv80+)", "[H2] Tank Purge - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 追踪射线 · 白牛清汁 (MT)", "[H2] Homing Lasers - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11129_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 吸附式以太炸弹 · 白牛清汁 (MT)", "[H2] Viscous Aetheroplasm - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 追踪射线 · 输血 (MT)", "[H2] Homing Lasers - Haima (mt)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 寒风之啸 · 坚角清汁 (Lv78+)", "[H1] Mistral Shriek - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔导核爆 · 泛输血 (Lv80+)", "[H1] Tank Purge - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 追踪射线 · 白牛清汁 (MT)", "[H1] Homing Lasers - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11129_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 吸附式以太炸弹 · 白牛清汁 (MT)", "[H1] Viscous Aetheroplasm - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 追踪射线 · 输血 (MT)", "[H1] Homing Lasers - Haima (mt)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
    }
}
