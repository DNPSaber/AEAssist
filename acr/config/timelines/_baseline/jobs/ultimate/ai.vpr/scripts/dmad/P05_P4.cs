using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Viper;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73_898, 93_898);
        plan.AllowBurstWindow("p4", 133_898, 141_898);
        plan.AllowBurstWindow("p4", 193_898, 213_898);
        plan.AllowBurstWindow("p4", 253_898, 261_898);

        plan.OnMechanic("p4_49744_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 卡奥斯与艾克斯迪斯·中段物理平A（覆盖后续高压死刑前摇交牵制）", "P4 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_49744_20", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 末段高伤物理平A（转P5前高压窗口交牵制）", "P4 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
