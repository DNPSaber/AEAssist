using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>宿主内置的职业事实。两种查找共享同一份定义，不随策略加载或卸载而变化。</summary>
public static class JobCatalog
{
    /// <summary>全部内置职业，按名称排列。</summary>
    public static IReadOnlyList<IJobDefinition> All { get; } = Array.AsReadOnly<IJobDefinition>(
    [
        new Astrologian.AstrologianJobDefinition(),
        new Bard.BardJobDefinition(),
        new Beastmaster.BeastmasterJobDefinition(),
        new BlackMage.BlackMageJobDefinition(),
        new BlueMage.BlueMageJobDefinition(),
        new Dancer.DancerJobDefinition(),
        new DarkKnight.DarkKnightJobDefinition(),
        new Dragoon.DragoonJobDefinition(),
        new Gunbreaker.GunbreakerJobDefinition(),
        new Machinist.MachinistJobDefinition(),
        new Monk.MonkJobDefinition(),
        new Ninja.NinjaJobDefinition(),
        new Paladin.PaladinJobDefinition(),
        new Pictomancer.PictomancerJobDefinition(),
        new Reaper.ReaperJobDefinition(),
        new RedMage.RedMageJobDefinition(),
        new Sage.SageJobDefinition(),
        new Samurai.SamuraiJobDefinition(),
        new Scholar.ScholarJobDefinition(),
        new Summoner.SummonerJobDefinition(),
        new Viper.ViperJobDefinition(),
        new Warrior.WarriorJobDefinition(),
        new WhiteMage.WhiteMageJobDefinition(),
    ]);

    private static readonly IJobDefinition?[] ByJob = Index(job => (int)job.Job);
    private static readonly IJobDefinition?[] ByGauge = Index(job => (int)job.GaugeKind);
    private static readonly FrozenDictionary<uint, float> AnimationLocksByActionId = IndexAnimationLocks();

    /// <summary>按游戏职业查询，未支持的职业返回 null。</summary>
    public static IJobDefinition? For(JobId job) => (uint)job < ByJob.Length ? ByJob[(int)job] : null;

    /// <summary>是否有该职业的内置定义。</summary>
    public static bool Has(JobId job) => For(job) is not null;

    /// <summary>按量谱类型查询，未知类型返回 null。</summary>
    public static IJobDefinition? ForGauge(JobGaugeKind kind) => (uint)kind < ByGauge.Length ? ByGauge[(int)kind] : null;

    /// <summary>按动作或道具 ID 查询职业定义声明的固有动画锁（毫秒）；未收录时返回 false。</summary>
    public static bool TryGetAnimationLockMs(uint actionId, out float animationLockMs)
    {
        if (actionId != 0 && AnimationLocksByActionId.TryGetValue(actionId, out animationLockMs))
            return true;

        animationLockMs = 0f;
        return false;
    }

    /// <summary>零堆分配读取指定职业自定义量谱槽位整数值（供位移前提与通用策略表数据驱动查询）。</summary>
    public static bool TryReadCustomGaugeField(JobId job, in JobGaugePayload payload, byte slot, out int value)
    {
        switch (job)
        {
            case JobId.Dragoon when payload.Kind == JobGaugeKind.Dragoon && payload.Dragoon is { } drg && slot < Dragoon.DragoonGaugeModel.Fields.Count:
                value = Dragoon.DragoonGaugeModel.Read(drg, slot);
                return true;
            case JobId.Samurai when payload.Kind == JobGaugeKind.Samurai && payload.Samurai is { } sam && slot < Samurai.SamuraiGaugeModel.Fields.Count:
                value = Samurai.SamuraiGaugeModel.Read(sam, slot);
                return true;
            default:
                value = 0;
                return false;
        }
    }

    private static IJobDefinition?[] Index(Func<IJobDefinition, int> key)
    {
        var entries = new IJobDefinition?[All.Max(key) + 1];
        foreach (var job in All)
        {
            var index = key(job);
            if (entries[index] is { } other)
                throw new InvalidOperationException($"Duplicate job index {index}: {other.Id}, {job.Id}");
            entries[index] = job;
        }
        return entries;
    }

    private static FrozenDictionary<uint, float> IndexAnimationLocks()
    {
        var map = new Dictionary<uint, float>();
        foreach (var job in All)
        {
            var actions = job.World.Actions;
            for (var index = 0; index < actions.Count; index++)
                RecordAnimationLock(map, actions[index]);

            if (job.World.Potion is { } potion)
                RecordAnimationLock(map, potion);
        }

        // 极限技（LB1/2/3）与驯兽师云步（CloudSkim 1..5）固有动画锁（源自 BossModReborn ActionDefinitions）。
        ReadOnlySpan<(uint ActionId, float LockMs)> extraLocks =
        [
            (197u, 1930f),   // ShieldWall (Tank LB1)
            (198u, 3860f),   // Stronghold (Tank LB2)
            (199u, 3860f),   // LastBastion (PLD LB3)
            (4240u, 3860f),  // LandWaker (WAR LB3)
            (4241u, 3860f),  // DarkForce (DRK LB3)
            (17105u, 3860f), // GunmetalSoul (GNB LB3)
            (206u, 2100f),   // HealingWind (Healer LB1)
            (207u, 5130f),   // BreathOfTheEarth (Healer LB2)
            (208u, 8100f),   // PulseOfLife (WHM LB3)
            (4247u, 8100f),  // AngelFeathers (SCH LB3)
            (4248u, 8100f),  // AstralStasis (AST LB3)
            (24859u, 8100f), // TechneMakre (SGE LB3)
            (200u, 3860f),   // Braver (Melee LB1)
            (201u, 3860f),   // Bladedance (Melee LB2)
            (202u, 3700f),   // FinalHeaven (MNK LB3)
            (4242u, 3700f),  // DragonsongDive (DRG LB3)
            (4243u, 3700f),  // Chimatsuri (NIN LB3)
            (7861u, 3700f),  // DoomOfTheLiving (SAM LB3)
            (24858u, 3700f), // TheEnd (RPR LB3)
            (34866u, 3700f), // WorldSwallower (VPR LB3)
            (4238u, 3100f),  // BigShot (Ranged LB1)
            (4239u, 3100f),  // Desperado (Ranged LB2)
            (4244u, 3700f),  // SagittariusArrow (BRD LB3)
            (4245u, 3700f),  // SatelliteBeam (MCH LB3)
            (17106u, 3700f), // CrimsonLotus (DNC LB3)
            (203u, 3100f),   // Skyshard (Caster LB1)
            (204u, 5100f),   // Starstorm (Caster LB2)
            (205u, 8100f),   // Meteor (BLM LB3)
            (4246u, 8100f),  // Teraflare (SMN LB3)
            (7862u, 8100f),  // VermilionScourge (RDM LB3)
            (34867u, 8100f), // ChromaticFantasy (PCT LB3)
            (44898u, 800f),  // BST CloudSkim1
            (45038u, 800f),  // BST CloudSkim3
            (45039u, 800f),  // BST CloudSkim2
            (45040u, 800f),  // BST CloudSkim4
            (45041u, 800f),  // BST CloudSkim5
        ];
        foreach (var (actionId, lockMs) in extraLocks)
        {
            if (!map.TryGetValue(actionId, out var existing) || lockMs > existing)
                map[actionId] = lockMs;
        }

        return map.ToFrozenDictionary();
    }

    private static void RecordAnimationLock(Dictionary<uint, float> map, in SimulatedActionSpec spec)
    {
        if (spec.AnimationLockMs <= 0f)
            return;

        Record(map, spec.ActionId, spec.AnimationLockMs);
        Record(map, spec.CanonicalId, spec.AnimationLockMs);
        Record(map, spec.ReplacementInto, spec.AnimationLockMs);

        static void Record(Dictionary<uint, float> map, uint id, float lockMs)
        {
            if (id == 0)
                return;
            if (!map.TryGetValue(id, out var existing) || lockMs > existing)
                map[id] = lockMs;
        }
    }
}
