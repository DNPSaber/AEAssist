using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dancer;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 66417);
        plan.AllowBurstWindow("p2", 106417, 114417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 遗弃末世（Magical/Raidwide/Lethal）· 防守之桑巴 · 90s团减", "[D3] P2 Forsaken (Magical Raidwide / Lethal) - Shield Samba - 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 制裁之光（Magical/Raidwide/Lethal）· 防守之桑巴 · 90s团减", "[D3] P2 Light of Judgment (Magical Raidwide / Lethal) - Shield Samba - 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
    }
}
