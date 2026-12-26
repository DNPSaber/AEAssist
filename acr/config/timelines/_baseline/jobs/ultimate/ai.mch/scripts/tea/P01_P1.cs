using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 125_000, 140_000);

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 万变水波（Magical/MultiHit/Lethal）· 策动 · 远敏90s团减", "[D3] P1 Protean Wave (Magical MultiHit / Lethal) - Tactician - ranged 90s party mit")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 倾泻（Magical/Raidwide/Lethal）· 武装解除", "[D3] P1 Cascade (Magical Raidwide / Lethal) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 阿尔法之剑（Physical/Knockback/Medium）· 防击退 · 运动会防击退（按数字号时机微调）", "[D3] P1 Alpha Sword (Physical Knockback / Medium) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1_18516_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 正义飞踢（Magical/Raidwide/High）· 策动 · 远敏90s团减", "[D3] P1 J Kick (Magical Raidwide / High) - Tactician - ranged 90s party mit")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
