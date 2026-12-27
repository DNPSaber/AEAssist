using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");
    private static readonly ActionCatalogKey FeyIlluminationKey = new("fey-illumination");
    private static readonly ActionCatalogKey SacredSoilKey = new("sacred-soil");
    private static readonly ActionCatalogKey SeraphismKey = new("seraphism");
    private static readonly ActionCatalogKey SummonSeraphKey = new("summon-seraph");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 8125);
        plan.AllowBurstWindow("p3", 113125, 128125);

        plan.OnMechanic("p3", "p3_50030_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 无光的世界 (魔法8连/中伤) · 野战治疗阵(豆子就绪)", "[H2] P3 Lightless World (Magical MultiHit/Med, 8 hits) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 至高无上1 (魔法全屏/高伤) · 异想的幻光(5%魔减)", "[H2] P3 Almagest 1 (Magical Raidwide/High) - Fey Illumination")
            .Run(TryFeyIllumination);
        plan.OnMechanic("p3", "p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 暗影神圣 (魔法2连全屏/高伤) · 召唤炽天(慰藉双群盾)", "[H2] P3 Shrouded Holy (Magical Raidwide/High, 2 hits) - Summon Seraph")
            .Run(TrySeraph);
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 回归重波动 (魔法全屏/致命) · 野战治疗阵(豆子就绪)", "[H2] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_50048_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 零次元 (魔法3连/高伤) · 疾风怒涛之计(10%团减+疾跑)", "[H2] P3 Dimension Zero (Magical MultiHit/High, 3 hits) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 核心熔毁 (魔法8连分摊/高伤) · 野战治疗阵(豆子就绪)", "[H2] P3 Meltdown (Magical MultiHit/High, 8 hits) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_50006_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 爆炸1 (魔法3连/高伤) · 异想的幻光(5%魔减)", "[H2] P3 Burst 1 (Magical MultiHit/High, 3 hits) - Fey Illumination")
            .Run(TryFeyIllumination);
        plan.OnMechanic("p3", "p3_50006_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 爆炸2 (魔法4连/高伤) · 炽天附体瞬发群盾", "[H2] P3 Burst 2 (Magical MultiHit/High, 4 hits) - Seraphism")
            .Run(TrySeraphism);
        plan.OnMechanic("p3", "p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 至高无上2 (魔法全屏/高伤) · 野战治疗阵(豆子就绪)", "[H2] P3 Almagest 2 (Magical Raidwide/High) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_50030_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 无光的世界 (魔法8连/中伤) · 炽天附体瞬发群盾", "[H1] P3 Lightless World (Magical MultiHit/Med, 8 hits) - Seraphism")
            .Run(TrySeraphism);
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 至高无上1 (魔法全屏/高伤) · 野战治疗阵(豆子就绪)", "[H1] P3 Almagest 1 (Magical Raidwide/High) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 暗影神圣 (魔法2连全屏/高伤) · 异想的幻光(5%魔减)", "[H1] P3 Shrouded Holy (Magical Raidwide/High, 2 hits) - Fey Illumination")
            .Run(TryFeyIllumination);
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 回归重波动 (魔法全屏/致命) · 野战治疗阵(豆子就绪)", "[H1] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 核心熔毁 (魔法8连分摊/高伤) · 召唤炽天(慰藉双群盾)", "[H1] P3 Meltdown (Magical MultiHit/High, 8 hits) - Summon Seraph")
            .Run(TrySeraph);
        plan.OnMechanic("p3", "p3_50006_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 爆炸2 (魔法4连/高伤) · 野战治疗阵(豆子就绪)", "[H1] P3 Burst 2 (Magical MultiHit/High, 4 hits) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 至高无上2 (魔法全屏/高伤) · 疾风怒涛之计(10%团减+疾跑)", "[H1] P3 Almagest 2 (Magical Raidwide/High) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 强爆炸1 (魔法双T死刑/中伤) · 生命回生法(MT)", "[H1] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Protraction (MT)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 强爆炸2 (魔法双T死刑/中伤) · 深谋远虑(MT)", "[H1] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Excogitation (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强爆炸1 (魔法双T死刑/中伤) · 生命回生法(ST)", "[H2] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Protraction (ST)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强爆炸2 (魔法双T死刑/中伤) · 深谋远虑(ST)", "[H2] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Excogitation (ST)")
            .Run(TryExcogitationSt);
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 } && IsActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 } && IsActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"));
    }

    private static void TryFeyIllumination(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { HasPet: true } && IsActionReady(in frame, FeyIlluminationKey))
            ctx.InvokeCommand("mit.party.fey_illumination");
    }

    private static void TrySacredSoil(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 } && IsActionReady(in frame, SacredSoilKey))
            ctx.InvokeCommand("mit.party.sacred_soil");
    }

    private static void TrySeraph(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { HasPet: true } && IsActionReady(in frame, SummonSeraphKey))
            ctx.InvokeCommand("mit.party.seraph");
    }

    private static void TrySeraphism(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { HasPet: true } && IsActionReady(in frame, SeraphismKey))
            ctx.InvokeCommand("mit.party.seraphism");
    }

    private static bool IsActionReady(in CombatFrame frame, ActionCatalogKey key) =>
        FrameQuery.Action(in frame, key) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsUsable: true } state
        && (state.CooldownRemainingMs ?? 0) <= 0;
}
