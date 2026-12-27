using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Machinist;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30_386, 45_386);

        plan.OnMechanic("p2", "p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 惊涛骇浪（Magical/Knockback/Medium）· 亲疏自行防击退", "[D3] P2 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 深海冲击（Physical/TankBuster/Lethal）· 武装解除降伤", "[D3] P2 Deep Impact (Physical TankBuster / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 极限炫技（Magical/Raidwide/Lethal）· 策动团减", "[D3] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Tactician (party mitigation) [untargetable]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
