using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Dancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 50386);
        plan.AllowBurstWindow("p2", 90386, 94889);

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 极限炫技（Magical/Raidwide/Lethal）· 守卫之桑巴团减", "[D3] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_46521_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 斗志昂扬（Magical/Raidwide/Medium）· 治疗之华尔兹群抬", "[D3] P2 Divers' Dare (Magical Raidwide / Medium) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 极限炫技（Magical/Raidwide/Lethal）· 即兴表演团盾缓回（就绪时）", "[D3] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Improvisation if ready (party shield & regen)")
            .Run(TryImprovisationIfReady);

        plan.OnMechanic("p2", "p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 惊涛骇浪（Magical/Knockback/Medium）· 亲疏自行防击退", "[D3] P2 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
    }

    private static void TryImprovisationIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, ImprovisationKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.party.improvisation");
    }

    private static readonly ActionCatalogKey ImprovisationKey = new("improvisation");
}
