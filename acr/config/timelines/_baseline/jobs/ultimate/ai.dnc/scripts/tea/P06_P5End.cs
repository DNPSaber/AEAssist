using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Dancer;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6670, 77913);
        plan.AllowBurstWindow("p5-end", 77913, 81430);

        plan.OnMechanic("p5-end_18554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-END 神圣审判（Magical/Raidwide/Lethal）· 防守之桑巴 · 远敏90s团减", "[D3] P5-END Divine Judgment (Magical Raidwide / Lethal) - Shield Samba - ranged 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
    }
}
