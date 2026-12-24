using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Sage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 88430);

        plan.OnMechanic("p4_18524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 审判结晶（一运结晶连击交坚角清汁）", "P4 Judgment Crystal (Magical Multi-Hit / Medium) - Kerachole (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_18539_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 阿尔法之剑（潜行后真炎+三刀交坚角清汁）", "P4 Alpha Sword (Physical Multi-Hit / High) - Kerachole (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 神罚射线（潜行落地致命死刑交白牛清汁）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [post-retarget]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_18506_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 超级跳跃（断绝跳人交输血）", "P4 Super Jump (Physical Tankbuster / Low) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_18535_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 罪恶感（断绝末尾死刑交白牛清汁）", "P4 Repentance (Magical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_19025_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 净化射线（断绝末尾分摊交整体论）", "P4 Incinerating Heat (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣（第1次致命AOE交坚角清汁）", "P4 Mega Holy (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣（第2次致命AOE交泛输血）", "P4 Mega Holy (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
    }
}
