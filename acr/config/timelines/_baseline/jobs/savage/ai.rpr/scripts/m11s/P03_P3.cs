using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Reaper;

public sealed class P03_P3Script : ITimelineJobScript
{
    private const string CmdArcaneCrest = "mit.self.arcane_crest";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 39312);
        plan.AllowBurstWindow("p3", 79312, 87312);
        plan.AllowBurstWindow("p3", 139312, 159312);
        plan.AllowBurstWindow("p3", 199312, 207312);
        plan.AllowBurstWindow("p3", 259312, 279312);
        plan.AllowBurstWindow("p3", 319312, 327312);
        plan.AllowBurstWindow("p3", 379312, 396312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 举世无双的霸王 · 牵制（物理团减）", "[D1] P3 One and Only - Feint (physical mit)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P3 举世无双的霸王 · 神秘纹群盾（就绪兜底）", "[D1/D2] P3 One and Only - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P3 大火 #2 · 神秘纹群盾（就绪兜底）", "[D1/D2] P3 Fearsome Fireball #2 - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 绝命分断击 · 牵制（物理团减）", "[D1] P3 Flatliner - Feint (physical mit)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P3 绝命分断击 · 神秘纹群盾（就绪兜底）", "[D1/D2] P3 Flatliner - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
        plan.OnMechanic("p3_46147_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P3 王者陨石震 #1 · 神秘纹群盾（就绪兜底）", "[D1/D2] P3 Majestic Meteowrath #1 - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P3 重陨石 · 神秘纹群盾（就绪兜底）", "[D1/D2] P3 Massive Meteor - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 天顶的主宰 #1 · 牵制（物理团减）", "[D1] P3 Crown of Arcadia #1 - Feint (physical mit)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P3 天顶的主宰 #1 · 神秘纹群盾（就绪兜底）", "[D1/D2] P3 Crown of Arcadia #1 - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 天顶的主宰 #2 · 牵制（物理团减）", "[D2] P3 Crown of Arcadia #2 - Feint (physical mit)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P3 天顶的主宰 #2 · 神秘纹群盾（就绪兜底）", "[D1/D2] P3 Crown of Arcadia #2 - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 天顶的主宰 #3 · 牵制（物理团减）", "[D1] P3 Crown of Arcadia #3 - Feint (physical mit)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P3 天顶的主宰 #3 · 神秘纹群盾（就绪兜底）", "[D1/D2] P3 Crown of Arcadia #3 - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
    }

    private static void TryArcaneCrestFallback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdArcaneCrest);
    }
}
