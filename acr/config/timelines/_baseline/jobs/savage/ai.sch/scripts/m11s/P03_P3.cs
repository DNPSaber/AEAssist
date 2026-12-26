using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    private const string CmdExcog = "mit.ally.excogitation";
    private const string ArgTarget = "target";
    private const string TargetSt = "st";
    private const string TargetMt = "mt";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 34312);
        plan.AllowBurstWindow("p3", 139312, 154312);
        plan.AllowBurstWindow("p3", 259312, 274312);
        plan.AllowBurstWindow("p3", 379312, 394312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 举世无双的霸王 · 副位野战治疗阵", "[H1] P3 One and Only - Alt Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 举世无双的霸王 · 野战治疗阵", "[H2] P3 One and Only - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 火焰流 #1 · 生命回生法给 ST", "[H1/H2] P3 Great Wall of Fire #1 - Protraction on ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46138_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 大火 #1 · 召唤炽天", "[H2] P3 Fearsome Fireball #1 - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 大火 #2 · 副位召唤炽天", "[H1] P3 Fearsome Fireball #2 - Alt Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 大火 #2 · 野战治疗阵", "[H2] P3 Fearsome Fireball #2 - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 夺命链 #1 · 豆子就绪给 ST 深谋远虑之策", "[H1/H2] P3 Foregone Fatality #1 - Excogitation on ST if Aetherflow")
            .Run(TryExcogStIfAetherflow);
        plan.OnMechanic("p3_46134_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 夺命链 #2 · 生命回生法给 ST", "[H1/H2] P3 Foregone Fatality #2 - Protraction on ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46138_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 大火 #4 · 炽天附体", "[H2] P3 Fearsome Fireball #4 - Seraphism")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 绝命分断击 · 野战治疗阵", "[H2] P3 Flatliner - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 王者陨石震 #1 · 野战治疗阵", "[H2] P3 Majestic Meteowrath #1 - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46148_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 爆炸 #2 · 召唤炽天", "[H2] P3 Explosion #2 - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46147_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 王者陨石震 #2 · 野战治疗阵", "[H2] P3 Majestic Meteowrath #2 - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 重陨石 · 副位野战治疗阵", "[H1] P3 Massive Meteor - Alt Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 重陨石 · 异想的幻光（魔法）", "[H2] P3 Massive Meteor - Fey Illumination (magic)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天顶的主宰 #1 · 副位疾风怒涛", "[H1] P3 Crown of Arcadia #1 - Alt Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 天顶的主宰 #1 · 野战治疗阵", "[H2] P3 Crown of Arcadia #1 - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 火焰流 #2 · 豆子就绪给 MT 深谋远虑之策", "[H1/H2] P3 Great Wall of Fire #2 - Excogitation on MT if Aetherflow")
            .Run(TryExcogMtIfAetherflow);
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 天顶的主宰 #2 · 野战治疗阵", "[H2] P3 Crown of Arcadia #2 - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46163_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 遮天陨石 · 召唤炽天", "[H2] P3 Mammoth Meteor - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46164_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 融解轰击 #2 · 生命回生法给 MT", "[H1/H2] P3 Atomic Impact #2 - Protraction on MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 轰击 · 豆子就绪给 MT 深谋远虑之策", "[H1/H2] P3 Cosmic Kiss - Excogitation on MT if Aetherflow")
            .Run(TryExcogMtIfAetherflow);
        plan.OnMechanic("p3_46169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 王者陨石震 #3 · 疾风怒涛", "[H2] P3 Majestic Meteowrath #3 - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天顶的主宰 #3 · 副位野战治疗阵", "[H1] P3 Crown of Arcadia #3 - Alt Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 天顶的主宰 #3 · 野战治疗阵", "[H2] P3 Crown of Arcadia #3 - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 碎心踢 #2 · 豆子就绪给 ST 深谋远虑之策", "[H1/H2] P3 Heartbreak Kick #2 - Excogitation on ST if Aetherflow")
            .Run(TryExcogStIfAetherflow);
    }

    private static void TryExcogStIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand(CmdExcog, ArgTarget, TimelineValue.FromUtf8String(TargetSt));
        }
    }

    private static void TryExcogMtIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand(CmdExcog, ArgTarget, TimelineValue.FromUtf8String(TargetMt));
        }
    }
}
