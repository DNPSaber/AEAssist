using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82235, 99023);

        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 魔导核爆（一运起手高伤AOE交坚角清汁）", "P5 Tank Purge (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen) [opener]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 追踪射线（一运致命死刑交白牛清汁）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11130_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 引爆吸附式炸弹（吸附炸弹爆破交泛输血）", "P5 Viscous Aetheroplasm (Magical Raidwide / Medium) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 寒风之啸（风神觉醒AOE交坚角清汁）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11130_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 引爆吸附式炸弹（致命死刑交输血）", "P5 Viscous Aetheroplasm (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [tank swap]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 追踪射线（致命死刑交白牛清汁）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
    }
}
