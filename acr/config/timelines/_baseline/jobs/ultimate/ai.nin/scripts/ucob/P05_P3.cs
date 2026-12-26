using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Ninja;

public sealed class P05_P3Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32_347, 40_347);
        plan.AllowBurstWindow("p3", 92_347, 100_976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 夷为平地（物理）· 牵制错峰", "[D1] P3 Flatten (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 夷为平地（物理）· 牵制错峰", "[D1] P3 Flatten (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 夷为平地（物理）· 牵制错峰", "[D2] P3 Flatten (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9946_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 大地摇动（物理）· 牵制错峰", "[D2] P3 Earth Shaker (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 十亿核爆（AOE避开结印）· 残影", "[D1] P3 Gigaflare (AoE, avoid Mudra) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 十亿核爆（AOE避开结印）· 残影", "[D2] P3 Gigaflare (AoE, avoid Mudra) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 十亿核爆（AOE避开结印）· 残影", "[D1] P3 Gigaflare (AoE, avoid Mudra) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 十亿核爆（AOE避开结印）· 残影", "[D2] P3 Gigaflare (AoE, avoid Mudra) - Shade Shift")
            .Poll(TryUseShadeShift);
    }

    private static bool TryUseShadeShift(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("mit.self.shade_shift");
        return true;
    }
}
