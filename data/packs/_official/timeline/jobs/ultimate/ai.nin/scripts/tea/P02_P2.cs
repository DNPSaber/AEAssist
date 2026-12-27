using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Ninja;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32_805, 40_805);
        plan.AllowBurstWindow("p2", 92_805, 107_805);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 光子炮（Magical/MultiHit/Lethal）· 残影", "[D1] P2 Photon (Magical MultiHit / Lethal) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 光子炮（Magical/MultiHit/Lethal）· 残影", "[D2] P2 Photon (Magical MultiHit / Lethal) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D1] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18506_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 超级跳跃（Physical/TankBuster/High）· 牵制 · 错峰牵制(物理)", "[D2] P2 Super Jump (Physical TankBuster / High) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
