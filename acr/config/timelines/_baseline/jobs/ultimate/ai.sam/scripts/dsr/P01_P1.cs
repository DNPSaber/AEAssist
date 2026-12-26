using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TengentsuKey = new("tengentsu");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-door", "p1");

        plan.AllowBurstWindow("p1-door", 5000, 20000);
        plan.AllowBurstWindow("p1-door", 65000, 73000);
        plan.AllowBurstWindow("p1-door", 125000, 140000);
        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.HoldBurstWindow("p1", 101_891, 152_528);
        plan.AllowBurstWindow("p1", 152_528, 167_528);
        plan.AllowBurstWindow("p1", 185_000, 193_000);

        plan.OnMechanic("p1-door_25308_1", TimelineAnchor.Impact, leadMs: 2400, windowMs: 1500)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1-DOOR 坚定信仰（Physical/Knockback/Medium）· 防击退 · 机制防击退", "[D1] P1-DOOR Faith Unmoving (Physical Knockback / Medium) - Anti-KB - anti-KB mechanic immunity")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1-door_25308_1", TimelineAnchor.Impact, leadMs: 2400, windowMs: 1500)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1-DOOR 坚定信仰（Physical/Knockback/Medium）· 防击退 · 机制防击退", "[D2] P1-DOOR Faith Unmoving (Physical Knockback / Medium) - Anti-KB - anti-KB mechanic immunity")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 阿斯卡隆之威（Physical/TankBuster/High）· 牵制 · 错峰牵制(物理)", "[D1] P1 Ascalon's Might (Physical TankBuster / High) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 天踵（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D2] P1 Heavenly Heel (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);

        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 灭绝之诗（Magical/Raidwide/Lethal）· 心眼/天眼通", "[D1] P1 Final Chorus (Magical Raidwide / Lethal) - Tengentsu")
            .Run(TryTengentsu);
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 2500))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }

    private static void TryTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, TengentsuKey))
            ctx.InvokeCommand("mit.self.tengentsu");
    }
}
