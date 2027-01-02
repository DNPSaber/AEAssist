using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证宿主伤害基线还原、当前减伤/护盾折算与致死判定。
public sealed class IncomingDamageForecastTests
{
    private const ulong PlayerId = 1;
    private const ulong SourceId = 20;

    [Fact]
    public void BaselineNormalizesObservedMitigationAndForecastAppliesCurrentMitigationAndShield()
    {
        var effects = new FakeEnemyActionEffects();
        using var tracker = new IncomingDamageForecastTracker(effects);
        tracker.Observe(Frame(1_000, hp: 6_000, maxHp: 10_000));
        Assert.True(effects.DamageSamplingActive);

        // 观测时铁壁（1191）减伤 20%：还原基准 8000 / 0.8 = 10000。
        effects.EnqueueDamage(Hit(100, 8_000));
        tracker.Observe(Frame(1_100, hp: 6_000, maxHp: 10_000,
            statuses: [new StatusSnapshot(PlayerId, 1191, PlayerId, 20_000, 1)]));

        var request = new MitigationRequest(SourceId, 100, 4_000) { DamageType = TimelineDamageType.Physical };
        var forecast = tracker.Predict(Frame(1_100, hp: 6_000, maxHp: 10_000), request);
        Assert.NotNull(forecast);
        Assert.Equal(10_000u, forecast!.Value.BaselineDamage);
        Assert.Equal(10_000u, forecast.Value.PredictedDamage);
        Assert.Equal(6_000u, forecast.Value.EffectiveHp);
        Assert.Equal(1, forecast.Value.Samples);
        Assert.True(forecast.Value.Lethal);

        // 40% 盾（+4000）与 10000 持平，含 5% 浮动余量仍判死；50% 盾（+5000）判活。
        var shielded = tracker.Predict(Frame(1_100, hp: 6_000, maxHp: 10_000, shieldPercent: 40), request);
        Assert.True(shielded!.Value.Lethal);
        Assert.Equal(10_000u, shielded.Value.EffectiveHp);
        var safe = tracker.Predict(Frame(1_100, hp: 6_000, maxHp: 10_000, shieldPercent: 50), request);
        Assert.False(safe!.Value.Lethal);
        Assert.Equal(11_000u, safe.Value.EffectiveHp);
        Assert.Equal(110, FrameQuery.EffectiveHpPercent(Frame(1_100, hp: 6_000, maxHp: 10_000, shieldPercent: 50).Player));

        // 预测时铁壁覆盖命中：基准 10000 × 0.8 = 8000；HP 6000 + 20% 盾 = 8000，含余量判死。
        var mitStatuses = new[] { new StatusSnapshot(PlayerId, 1191, PlayerId, 20_000, 1) };
        var mitigated = tracker.Predict(Frame(1_100, hp: 6_000, maxHp: 10_000, shieldPercent: 20, statuses: mitStatuses), request);
        Assert.Equal(8_000u, mitigated!.Value.PredictedDamage);
        Assert.Equal(1f - 0.8f, mitigated.Value.MitigationPercent, 3);
        Assert.True(mitigated.Value.Lethal);
        var mitigatedSafe = tracker.Predict(Frame(1_100, hp: 6_000, maxHp: 10_000, shieldPercent: 30, statuses: mitStatuses), request);
        Assert.False(mitigatedSafe!.Value.Lethal);
    }

    [Fact]
    public void DamageTypeAndEnemyDamageDownStatusesAreApplied()
    {
        var effects = new FakeEnemyActionEffects();
        using var tracker = new IncomingDamageForecastTracker(effects);
        tracker.Observe(Frame(1_000, hp: 50_000, maxHp: 50_000));
        effects.EnqueueDamage(Hit(200, 10_000));
        tracker.Observe(Frame(1_100, hp: 50_000, maxHp: 50_000));

        // 弃明投暗（746）：物理 10% / 魔法 20%；未知属性只吃全体减伤（此处无）。
        var statuses = new[] { new StatusSnapshot(PlayerId, 746, PlayerId, 20_000, 1) };
        var physical = tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 50_000, statuses: statuses),
            new MitigationRequest(SourceId, 200, 5_000) { DamageType = TimelineDamageType.Physical });
        var magical = tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 50_000, statuses: statuses),
            new MitigationRequest(SourceId, 200, 5_000) { DamageType = TimelineDamageType.Magical });
        var unknown = tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 50_000, statuses: statuses),
            new MitigationRequest(SourceId, 200, 5_000));
        Assert.Equal(9_000u, physical!.Value.PredictedDamage);
        Assert.Equal(8_000u, magical!.Value.PredictedDamage);
        Assert.Equal(10_000u, unknown!.Value.PredictedDamage);

        // 雪仇（1193）落在施法者身上：全体伤害下降 10%。
        var debuffs = new[] { new StatusSnapshot(SourceId, 1193, PlayerId, 20_000, 1) };
        var reprisal = tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 50_000, statuses: debuffs),
            new MitigationRequest(SourceId, 200, 5_000) { DamageType = TimelineDamageType.Physical });
        Assert.Equal(9_000u, reprisal!.Value.PredictedDamage);

        // 施法者未知时不假设敌方减伤：不能把多个敌对目标的状态叠在一起。
        var unknownCaster = tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 50_000, statuses: debuffs),
            new MitigationRequest(0, 200, 5_000) { DamageType = TimelineDamageType.Physical });
        Assert.Equal(10_000u, unknownCaster!.Value.PredictedDamage);
    }

    [Fact]
    public void SourceGroupsCountOnceAndRemovedStatusesAreIgnored()
    {
        var effects = new FakeEnemyActionEffects();
        using var tracker = new IncomingDamageForecastTracker(effects);
        tracker.Observe(Frame(1_000, hp: 50_000, maxHp: 50_000));
        effects.EnqueueDamage(Hit(700, 10_000));
        tracker.Observe(Frame(1_100, hp: 50_000, maxHp: 50_000));
        var request = new MitigationRequest(SourceId, 700, 5_000) { DamageType = TimelineDamageType.Physical };

        // 节制：自身状态 1872 与团队状态 1873 同源，只计一次 10%。
        var temperance = new[]
        {
            new StatusSnapshot(PlayerId, 1872, PlayerId, 20_000, 1),
            new StatusSnapshot(PlayerId, 1873, PlayerId, 20_000, 1)
        };
        Assert.Equal(9_000u, tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 50_000, statuses: temperance), request)!.Value.PredictedDamage);

        // 野战治疗阵：光环与施放者状态同源（298/299/1944），只计一次 10%。
        var sacredSoil = new[]
        {
            new StatusSnapshot(PlayerId, 298, PlayerId, 20_000, 1),
            new StatusSnapshot(PlayerId, 299, PlayerId, 20_000, 1),
            new StatusSnapshot(PlayerId, 1944, PlayerId, 20_000, 1)
        };
        Assert.Equal(9_000u, tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 50_000, statuses: sacredSoil), request)!.Value.PredictedDamage);

        // 武装戍卫自身状态 1175 是格挡，不再按 15% 全减计入。
        var passageSelf = new[] { new StatusSnapshot(PlayerId, 1175, PlayerId, 20_000, 1) };
        Assert.Equal(10_000u, tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 50_000, statuses: passageSelf), request)!.Value.PredictedDamage);
    }

    [Fact]
    public void InvulnerabilityPreventsDeathInvalidSamplesAndExpiredStatusesAreHandled()
    {
        var effects = new FakeEnemyActionEffects();
        using var tracker = new IncomingDamageForecastTracker(effects);
        tracker.Observe(Frame(1_000, hp: 10_000, maxHp: 10_000));

        // 被吸收/格挡/招架的命中不能作基线。
        effects.EnqueueDamage(Hit(300, 0, absorbed: true));
        effects.EnqueueDamage(Hit(301, 7_000, blocked: true));
        effects.EnqueueDamage(Hit(302, 7_000, parried: true));
        tracker.Observe(Frame(1_100, hp: 10_000, maxHp: 10_000));
        var request = new MitigationRequest(SourceId, 300, 5_000) { DamageType = TimelineDamageType.Physical };
        Assert.Null(tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 10_000), request));
        Assert.Null(tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 10_000), request with { EnemyActionId = 301 }));

        // 无敌状态（神圣领域 82）覆盖命中时预计伤害为 0。
        effects.EnqueueDamage(Hit(300, 10_000));
        tracker.Observe(Frame(1_200, hp: 10_000, maxHp: 10_000));
        var invuln = tracker.Predict(Frame(1_200, hp: 100, maxHp: 10_000,
            statuses: [new StatusSnapshot(PlayerId, 82, PlayerId, 20_000, 1)]), request);
        Assert.Equal(0u, invuln!.Value.PredictedDamage);
        Assert.Equal(1f, invuln.Value.MitigationPercent);
        Assert.False(invuln.Value.Lethal);

        // 死斗（409）只保不死：伤害照算，但不判致死。
        var preventsDeath = tracker.Predict(Frame(1_200, hp: 100, maxHp: 10_000,
            statuses: [new StatusSnapshot(PlayerId, 409, PlayerId, 20_000, 1)]), request);
        Assert.Equal(10_000u, preventsDeath!.Value.PredictedDamage);
        Assert.True(preventsDeath.Value.PreventsDeath);
        Assert.False(preventsDeath.Value.Lethal);

        // 减伤状态在命中前到期：不计入。
        var expired = tracker.Predict(Frame(1_200, hp: 10_000, maxHp: 10_000,
            statuses: [new StatusSnapshot(PlayerId, 1191, PlayerId, 500, 1)]), request);
        Assert.Equal(10_000u, expired!.Value.PredictedDamage);
    }

    [Fact]
    public void ShieldedHitsAndDeadFramesDoNotPolluteBaseline()
    {
        var effects = new FakeEnemyActionEffects();
        using var tracker = new IncomingDamageForecastTracker(effects);
        tracker.Observe(Frame(1_000, hp: 10_000, maxHp: 10_000));

        // 受击前带盾：读数是扣盾后的 HP 伤害，不能还原无盾基线。
        effects.EnqueueDamage(Hit(600, 7_000, preHitShield: 20));
        tracker.Observe(Frame(1_100, hp: 10_000, maxHp: 10_000));
        var request = new MitigationRequest(SourceId, 600, 5_000) { DamageType = TimelineDamageType.Physical };
        Assert.Null(tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 10_000), request));

        // 阵亡帧状态会被清空，其上的读数不得覆盖已有基线。
        effects.EnqueueDamage(Hit(601, 9_000));
        tracker.Observe(Frame(1_200, hp: 10_000, maxHp: 10_000));
        Assert.NotNull(tracker.Predict(Frame(1_200, hp: 10_000, maxHp: 10_000),
            new MitigationRequest(SourceId, 601, 5_000) { DamageType = TimelineDamageType.Physical }));
        effects.EnqueueDamage(Hit(601, 1_000));
        tracker.Observe(Frame(1_300, hp: 0, maxHp: 10_000, isDead: true));
        var forecast = tracker.Predict(Frame(1_300, hp: 1, maxHp: 10_000),
            new MitigationRequest(SourceId, 601, 5_000) { DamageType = TimelineDamageType.Physical });
        Assert.Equal(9_000u, forecast!.Value.BaselineDamage);
        Assert.Equal(1, forecast.Value.Samples);
    }

    [Fact]
    public void NonHostileSourceSamplesAreIgnored()
    {
        var effects = new FakeEnemyActionEffects();
        using var tracker = new IncomingDamageForecastTracker(effects);
        tracker.Observe(Frame(1_000, hp: 10_000, maxHp: 10_000));
        effects.EnqueueDamage(Hit(400, 10_000, source: PlayerId));
        tracker.Observe(Frame(1_100, hp: 10_000, maxHp: 10_000));
        var request = new MitigationRequest(PlayerId, 400, 5_000) { DamageType = TimelineDamageType.Physical };
        Assert.Null(tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 10_000), request));
    }

    [Fact]
    public void BaselineAveragesSamplesAndResetsOnTerritoryOrSessionChange()
    {
        var effects = new FakeEnemyActionEffects();
        using var tracker = new IncomingDamageForecastTracker(effects);
        tracker.Observe(Frame(1_000, hp: 10_000, maxHp: 10_000));
        effects.EnqueueDamage(Hit(500, 8_000));
        effects.EnqueueDamage(Hit(500, 12_000));
        tracker.Observe(Frame(1_100, hp: 10_000, maxHp: 10_000));
        var request = new MitigationRequest(SourceId, 500, 5_000) { DamageType = TimelineDamageType.Physical };
        var forecast = tracker.Predict(Frame(1_100, hp: 10_000, maxHp: 10_000), request);
        Assert.Equal(10_000u, forecast!.Value.BaselineDamage);
        Assert.Equal(2, forecast.Value.Samples);

        // 切图清空基线。
        tracker.Observe(Frame(1_200, hp: 10_000, maxHp: 10_000) with { Header = new(1_200, 2, 1) });
        Assert.Null(tracker.Predict(Frame(1_200, hp: 10_000, maxHp: 10_000), request));

        // 新基线落地后切换运行时会话同样清空。
        effects.EnqueueDamage(Hit(500, 9_000));
        tracker.Observe(Frame(1_300, hp: 10_000, maxHp: 10_000) with { Header = new(1_300, 2, 1) });
        Assert.NotNull(tracker.Predict(Frame(1_300, hp: 10_000, maxHp: 10_000), request));
        tracker.Observe(Frame(1_400, hp: 10_000, maxHp: 10_000) with { Header = new(1_400, 2, 2) });
        Assert.Null(tracker.Predict(Frame(1_400, hp: 10_000, maxHp: 10_000), request));
    }

    [Fact]
    public void ZeroRemainingStatusesCountWhenObservedAndForPersistentAurasWhenPredicting()
    {
        var effects = new FakeEnemyActionEffects();
        using var tracker = new IncomingDamageForecastTracker(effects);
        tracker.Observe(Frame(1_000, hp: 50_000, maxHp: 50_000));

        // 命中帧恰逢临期的铁壁（RemainingMs == 0）仍按生效计：还原基准 8000 / 0.8 = 10000。
        effects.EnqueueDamage(Hit(800, 8_000));
        tracker.Observe(Frame(1_100, hp: 50_000, maxHp: 50_000,
            statuses: [new StatusSnapshot(PlayerId, 1191, PlayerId, 0, 1) { IsPermanent = true }]));
        var request = new MitigationRequest(SourceId, 800, 5_000) { DamageType = TimelineDamageType.Physical };
        var forecast = tracker.Predict(Frame(1_100, hp: 50_000, maxHp: 50_000), request);
        Assert.Equal(10_000u, forecast!.Value.BaselineDamage);

        // 区域/引导光环以 RemainingMs == 0 报告持续生效：预测时仍计 10%/15%。
        var soil = tracker.Predict(Frame(1_100, hp: 50_000, maxHp: 50_000,
            statuses: [new StatusSnapshot(PlayerId, 299, PlayerId, 0, 1) { IsPermanent = true }]), request);
        Assert.Equal(9_000u, soil!.Value.PredictedDamage);
        var unconscious = tracker.Predict(Frame(1_100, hp: 50_000, maxHp: 50_000,
            statuses: [new StatusSnapshot(PlayerId, 849, PlayerId, 0, 1) { IsPermanent = true }]), request);
        Assert.Equal(9_000u, unconscious!.Value.PredictedDamage);
        var armsUp = tracker.Predict(Frame(1_100, hp: 50_000, maxHp: 50_000,
            statuses: [new StatusSnapshot(PlayerId, 1176, PlayerId, 0, 1) { IsPermanent = true }]), request);
        Assert.Equal(8_500u, armsUp!.Value.PredictedDamage);

        // 普通限时状态 RemainingMs == 0 在预测时不视为覆盖未来命中。
        var expiring = tracker.Predict(Frame(1_100, hp: 50_000, maxHp: 50_000,
            statuses: [new StatusSnapshot(PlayerId, 1191, PlayerId, 0, 1) { IsPermanent = true }]), request);
        Assert.Equal(10_000u, expiring!.Value.PredictedDamage);
    }

    private static EnemyActionDamage Hit(uint action, uint amount, bool absorbed = false, bool blocked = false,
        bool parried = false, byte preHitShield = 0, ulong target = PlayerId, ulong source = SourceId) =>
        new(source, action, 0, target, amount, absorbed, blocked, parried, preHitShield);

    private static CombatFrame Frame(long now, uint hp, uint maxHp, uint? shieldPercent = null,
        StatusSnapshot[]? statuses = null, EntitySnapshot[]? entities = null, bool isDead = false) => new(
        new CombatFrameHeader(now, 1, 1),
        new PlayerSnapshot(
            ObjectId: PlayerId,
            JobId: JobId.DarkKnight,
            Level: 100,
            PositionYalms: Vector3.Zero,
            FacingRadians: 0f,
            CurrentHp: hp,
            MaxHp: maxHp,
            CurrentMp: 10_000,
            MaxMp: 10_000,
            IsDead: isDead,
            InCombat: true,
            CurrentTargetObjectId: SourceId)
        {
            ShieldPercent = shieldPercent
        },
        new CurrentTargetSnapshot(SourceId),
        ReadOnlyMemory<PartyMemberSnapshot>.Empty,
        entities ?? [Hostile()],
        statuses ?? [],
        null,
        ReadOnlyMemory<ActionStateSnapshot>.Empty,
        new EncounterSnapshot(InCombat: true, CombatElapsedMs: now, CountdownRemainingMs: null, TerritoryId: 1,
            ContentId: 1, DutyState.InProgress, WeatherId: 0, IsPvp: false, IsHighEndDuty: true,
            IsLevelSynced: false, SyncedLevel: null),
        default,
        default,
        default,
        default,
        default);

    private static EntitySnapshot Hostile() => default(EntitySnapshot) with
    {
        ObjectId = SourceId,
        Category = CombatEntityCategory.Hostile,
        IsHostile = true,
        IsDead = false,
        InCombat = true
    };
}

// 伤害采样来源替身：队列由测试直接写入。
internal sealed class FakeEnemyActionEffects : IMemApiEnemyActionEffects
{
    private readonly Queue<EnemyActionEffect> _effects = new();
    private readonly Queue<EnemyActionDamage> _damage = new();

    public bool CaptureActive { get; set; }
    public bool DamageSamplingActive { get; set; }
    public string? Start() => null;
    public void Stop() { CaptureActive = false; _effects.Clear(); }
    public bool TryRead(out EnemyActionEffect effect) => _effects.TryDequeue(out effect);
    public string? StartDamageSampling() => null;
    public void StopDamageSampling() { DamageSamplingActive = false; _damage.Clear(); }
    public bool TryReadDamage(out EnemyActionDamage damage) => _damage.TryDequeue(out damage);

    public void EnqueueDamage(EnemyActionDamage damage) => _damage.Enqueue(damage);
}
