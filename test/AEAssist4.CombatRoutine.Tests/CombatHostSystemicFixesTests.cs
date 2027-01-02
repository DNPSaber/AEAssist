using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Hosting;
using AEAssist4.Config;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlueMage;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Monk;
using AEAssist4.Simulation;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>宿主战斗、选敌与职业事实系统性修复回归测试。</summary>
public sealed class CombatHostSystemicFixesTests
{
    private const ulong PlayerId = 100UL;
    private const ulong DeadAllyId = 200UL;
    private const uint ResurrectionRestrictedStatusId = 3380u;
    private const uint VariantRaiseActionId = 29731u;
    private const uint VariantRaiseIIActionId = 29734u;

    [Fact]
    public void FrameworkRaiseDecisionDetectsPermanentResurrectionRestrictedWithZeroRemainingMs()
    {
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => default(PhantomActionSlots),
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.GetCastTimeMs) => 8000L,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var settings = new CombatRoutineSettings { AutoRaise = true, AllowHardcastRaise = true };
        var decision = new FrameworkRaiseDecision(settings, actions);

        var unrestrictedFrame = BuildRaiseFrame(JobId.WhiteMage, statuses: []);
        Assert.NotNull(decision.Select(unrestrictedFrame, canUseOgcd: true, out _));

        // 实机常驻禁止复活状态（3380）上报 RemainingMs = 0，必须拦截常规复活与即刻。
        var restrictedFrame = BuildRaiseFrame(
            JobId.WhiteMage,
            statuses: [new StatusSnapshot(PlayerId, ResurrectionRestrictedStatusId, null, 0, 0) { IsPermanent = true }]);
        Assert.Null(decision.Select(restrictedFrame, canUseOgcd: true, out _));

        // 若多变副本配备多变复活 II，命中常驻 3380（RemainingMs = 0）时常规复活与多变复活 I 均受限，仅放行多变复活 II。
        PhantomActionSlots variantSlots = default;
        variantSlots[0] = VariantRaiseActionId;
        variantSlots[1] = VariantRaiseIIActionId;
        var variantActions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => variantSlots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.GetCastTimeMs) => 8000L,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var duty = DispatchProxyStub.Create<IMemApiDuty>((method, _) =>
            method.Name == nameof(IMemApiDuty.InVariantCriterionDungeon)
                ? true
                : DispatchProxyStub.Default(method.ReturnType));
        var variantOnlyI = new FrameworkRaiseDecision(
            settings,
            variantActions,
            new DutyActionSettings { AutoUseVariantActions = true, VariantRaiseAllowHardcast = true, VariantRaiseUseSwiftcast = false, VariantRaiseUseLimitedRaiseII = false },
            duty);
        Assert.Null(variantOnlyI.Select(restrictedFrame, canUseOgcd: true, out _));

        var variantWithII = new FrameworkRaiseDecision(
            settings,
            variantActions,
            new DutyActionSettings { AutoUseVariantActions = true, VariantRaiseAllowHardcast = true, VariantRaiseUseSwiftcast = false, VariantRaiseUseLimitedRaiseII = true },
            duty);
        var variantChoice = variantWithII.Select(restrictedFrame, canUseOgcd: true, out _);
        Assert.NotNull(variantChoice);
        Assert.Equal(VariantRaiseIIActionId, variantChoice!.Value.ActionId);
    }

    [Fact]
    public void FrameworkActionDecisionSuppressRaiseBlocksNormalRaiseWhileKeepingVariantRaiseIntact()
    {
        PhantomActionSlots variantSlots = default;
        variantSlots[0] = VariantRaiseActionId;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => variantSlots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.GetCastTimeMs) => 8000L,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var settings = new CombatRoutineSettings { AutoRaise = true, AllowHardcastRaise = true };
        var frame = BuildRaiseFrame(JobId.RedMage, statuses: []);

        // 未抑制时：赤魔法师在常规场景下由宿主选中常规复活（赤复活 / 即刻）。
        var normalDecision = new FrameworkActionDecision(settings, actions);
        Assert.NotNull(normalDecision.Select(frame, canUseOgcd: true, out _, suppressRaise: false));

        // 抑制后：ACR 自行接管常规复活时，宿主跳过常规复活且不置位 holdFrame。
        Assert.Null(normalDecision.Select(frame, canUseOgcd: true, out var holdSuppressed, suppressRaise: true));
        Assert.False(holdSuppressed);

        // 但在多变迷宫装备多变复活时，即使 suppressRaise = true 仍放行多变复活。
        var variantDuty = DispatchProxyStub.Create<IMemApiDuty>((method, _) =>
            method.Name == nameof(IMemApiDuty.InVariantCriterionDungeon)
                ? true
                : DispatchProxyStub.Default(method.ReturnType));
        var variantDecision = new FrameworkActionDecision(
            settings,
            actions,
            dutyActions: new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = false,
                VariantRaiseUseLimitedRaiseII = false
            },
            duty: variantDuty);
        var variantChoice = variantDecision.Select(frame, canUseOgcd: true, out _, suppressRaise: true);
        Assert.NotNull(variantChoice);
        Assert.Equal(VariantRaiseActionId, variantChoice!.Value.ActionId);
    }

    [Fact]
    public void SprintChannelGuardTreatsZeroRemainingMsAsActiveAndNegativeAsExpired()
    {
        var activeAtZero = default(CombatFrame) with
        {
            Player = MakePlayer(JobId.Ninja, 100),
            Statuses = new StatusSnapshot[]
            {
                new(PlayerId, SprintJobGuardrails.NinjaTenChiJinStatusId, PlayerId, 0, 1) { IsPermanent = true }
            }
        };
        Assert.True(SprintJobGuardrails.HasMovementCancellingChannelStatus(in activeAtZero));

        var expiredNegative = activeAtZero with
        {
            Statuses = new StatusSnapshot[]
            {
                new(PlayerId, SprintJobGuardrails.NinjaTenChiJinStatusId, PlayerId, -1, 1)
            }
        };
        Assert.False(SprintJobGuardrails.HasMovementCancellingChannelStatus(in expiredNegative));
    }

    [Fact]
    public void HostMobilityAndPositionalHelpersRespectEncounterLevelSync()
    {
        // 贤者 100 级同步到 35 级：低于神翼 40 级解锁门槛，位移画像不应返回神翼。
        var sageSyncedFrame = default(CombatFrame) with
        {
            Header = new(1, 100, 1000),
            Player = MakePlayer(JobId.Sage, 100),
            Encounter = default(EncounterSnapshot) with { InCombat = true, IsLevelSynced = true, SyncedLevel = 35 },
            Party = new PartyMemberSnapshot[]
            {
                new(1, 201UL, JobId.Paladin, 35, 1000, 1000, 10000, 10000, false) { IsTargetable = true }
            }
        };
        Assert.Equal((byte)35, JobMobilityProfile.EffectivePlayerLevel(in sageSyncedFrame));
        JobMobilityCandidateBuffer8 sageCandidates = default;
        var sageCount = JobMobilityProfile.QueryAvailable(
            in sageSyncedFrame,
            MobilityUsageFlags.All,
            MobilityExecutionPolicy.Aggressive,
            MobilityUrgency.MechanicAvoidance,
            default,
            sageCandidates,
            assumeReadyWhenUnlisted: true);
        Assert.Equal(0, sageCount);

        // 舞者 100 级同步到 60 级：前冲步在 50..67 级仅 1 层充能（而非 100 级的 3 层）。
        var dancerSyncedFrame = default(CombatFrame) with
        {
            Header = new(1, 100, 1000),
            Player = MakePlayer(JobId.Dancer, 100),
            Encounter = default(EncounterSnapshot) with { InCombat = true, IsLevelSynced = true, SyncedLevel = 60 }
        };
        JobMobilityCandidateBuffer8 dancerCandidates = default;
        var dancerCount = JobMobilityProfile.QueryAvailable(
            in dancerSyncedFrame,
            MobilityUsageFlags.All,
            MobilityExecutionPolicy.Aggressive,
            MobilityUrgency.MechanicAvoidance,
            default,
            dancerCandidates,
            assumeReadyWhenUnlisted: true);
        Assert.Equal(1, dancerCount);
        Assert.Equal((byte)1, dancerCandidates[0].MaxCharges);
        Assert.Equal((byte)1, dancerCandidates[0].AvailableCharges);

        // 武僧 100 级同步到 25 级（低于破碎拳 30 级）：猛豹身形且 0 功力时应提示侧身位而非背身位。
        var monkSyncedFrame = default(CombatFrame) with
        {
            Header = new(1, 100, 1000),
            Player = MakePlayer(JobId.Monk, 100),
            CurrentTarget = new CurrentTargetSnapshot(500UL),
            Encounter = default(EncounterSnapshot) with { InCombat = true, IsLevelSynced = true, SyncedLevel = 25 },
            Entities = new EntitySnapshot[]
            {
                EnemyTargetRankerTests.Enemy(500UL, 2f)
            },
            Statuses = new StatusSnapshot[]
            {
                new(PlayerId, MonkJobFacts.CoeurlFormStatus, PlayerId, 20_000, 1)
            },
            JobGauge = new JobGaugePayload { Kind = JobGaugeKind.Monk, SchemaVersion = 1, Monk = default(MonkGauge) }
        };
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in monkSyncedFrame));

        // 龙骑 100 级同步到 45 级（低于樱花怒放 50 级）：开膛枪连击后不应提示背身位。
        var drgSyncedFrame = default(CombatFrame) with
        {
            Header = new(1, 100, 1000),
            Player = MakePlayer(JobId.Dragoon, 100) with
            {
                Combo = new ComboSnapshot(DragoonJobFacts.DisembowelId, 15_000)
            },
            CurrentTarget = new CurrentTargetSnapshot(500UL),
            Encounter = default(EncounterSnapshot) with { InCombat = true, IsLevelSynced = true, SyncedLevel = 45 },
            Entities = new EntitySnapshot[]
            {
                EnemyTargetRankerTests.Enemy(500UL, 2f)
            }
        };
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in drgSyncedFrame));
    }

    [Fact]
    public void BlueMageLoomIsModeledInJobCatalogAndAvailableFromCombatFrameActionStates()
    {
        Assert.Contains(BlueMageActions.Catalog.Entries, entry => entry.CanonicalId == 11401u && entry.Key == BlueMageActions.Loom.Key);
        var spec = Assert.Single(JobCatalog.For(JobId.BlueMage)!.World.ActionsForLevel(80), a => a.ActionId == 11401u);
        Assert.True(JobMobilityProfile.TryGetAbility(11401u, out var mobility));
        Assert.Equal(mobility.UnlockLevel, spec.Level);
        Assert.Equal(mobility.RequiredMpCost, spec.ResourceCost);
        Assert.Equal(mobility.CastRangeYalms, spec.RangeYalms);
        Assert.Equal(mobility.CastTimeMs, spec.CastMs);
        Assert.Equal(mobility.RecastMs, spec.RecastMs);
        Assert.Equal(0f, spec.Potency);

        var loomState = default(ActionStateSnapshot) with
        {
            ActionKey = BlueMageActions.Loom.Key,
            Availability = Availability.Available,
            CanonicalId = BlueMageActions.Loom.CanonicalId,
            ResolvedId = BlueMageActions.Loom.CanonicalId,
            IsUnlocked = true,
            IsUsable = true,
            IsOffCooldown = true,
            IsResourceSufficient = true,
            CooldownRemainingMs = 0,
            CurrentCharges = 1,
            MaximumCharges = 1,
            NextChargeRemainingMs = 0,
            CastTimeMs = 1000
        };
        var bluFrame = default(CombatFrame) with
        {
            Header = new(1, 100, 1000),
            Player = MakePlayer(JobId.BlueMage, 80, mp: 200u),
            Encounter = default(EncounterSnapshot) with { InCombat = true },
            ActionStates = new[] { loomState }
        };

        JobMobilityCandidateBuffer8 candidates = default;
        var count = JobMobilityProfile.QueryAvailable(
            in bluFrame,
            MobilityUsageFlags.Evade,
            MobilityExecutionPolicy.Aggressive,
            MobilityUrgency.MechanicAvoidance,
            default,
            candidates,
            assumeReadyWhenUnlisted: false);
        Assert.Equal(1, count);
        Assert.Equal(11401u, candidates[0].Spec.ActionId);

        // 蓝量低于 200 MP 时不可选用若隐若现。
        var lowMpFrame = bluFrame with
        {
            Player = bluFrame.Player with { CurrentMp = 199u }
        };
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            in lowMpFrame,
            MobilityUsageFlags.Evade,
            MobilityExecutionPolicy.Aggressive,
            MobilityUrgency.MechanicAvoidance,
            default,
            candidates,
            assumeReadyWhenUnlisted: false));
    }

    [Fact]
    public void WindurstAlexanderLockedTargetSwitchesToVulnerableGordiasAndSkipsShieldedGordias()
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(1368u, 1);
        world.SetPlayer(SimulatedPlayer.Default);
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = true,
            IsPvp = false,
            ContentId = 1117u,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });
        world.SetEntities([
            new SimEntity(EnemyTargetRankerTests.Enemy(10, 5, 100, 100) with { DataId = 19804u }, "Alexander"),
            new SimEntity(EnemyTargetRankerTests.Enemy(11, 6, 100, 100) with { DataId = 19805u }, "Gordias-Shielded"),
            new SimEntity(EnemyTargetRankerTests.Enemy(12, 8, 100, 100) with { DataId = 19805u }, "Gordias-Open"),
        ]);
        world.SetEnemyList([10, 11, 12]);
        world.SetCurrentTarget(10);
        // 亚历山大获得常驻绝对防御 5376（RemainingMs = 0），11 号戈耳狄获得 5377（RemainingMs = 0）。
        world.SetStatuses([
            new StatusSnapshot(10, 5376u, null, 0, 0) { IsPermanent = true },
            new StatusSnapshot(11, 5377u, null, 0, 0) { IsPermanent = true }
        ]);

        var config = new Configuration
        {
            TargetSelector = new TargetSelectorSettings { Enabled = true, KeepCurrentTarget = true }
        };
        var selector = new TargetSelectorService(
            config,
            CreateTargets(world),
            [BuiltInDutyTargetRuleCatalog.CreateWindurstAlexander()]);
        var publisher = new CombatFramePublisher(world, new TargetMemory());

        ulong selected = 0;
        var switched = false;
        Assert.True(publisher.TryPublish(frame => switched = selector.TrySelectTarget(frame, out selected)));
        Assert.True(switched);
        Assert.Equal(12UL, selected);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void TitanHardLockedTargetSwitchesOnlyToEligibleGraniteGaol()
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(293u, 1);
        world.SetPlayer(SimulatedPlayer.Default);
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = true,
            IsPvp = false,
            ContentId = 60u,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });
        var titan = new SimEntity(EnemyTargetRankerTests.Enemy(11, 4) with { DataId = 247u }, "Titan");
        var boulder = new SimEntity(EnemyTargetRankerTests.Enemy(13, 6) with { DataId = 1443u }, "Bomb Boulder");
        var untargetableGaol = new SimEntity(
            EnemyTargetRankerTests.Enemy(12, 8) with
            {
                DataId = 1505u,
                Category = CombatEntityCategory.Friendly,
                IsHostile = false,
                InCombat = false,
                IsTargetable = false
            },
            "Granite Gaol");
        world.SetEntities([titan, boulder, untargetableGaol]);
        world.SetEnemyList([11, 13]);
        world.SetCurrentTarget(11);

        var config = new Configuration
        {
            TargetSelector = new TargetSelectorSettings { Enabled = true, KeepCurrentTarget = true }
        };
        var selector = new TargetSelectorService(
            config,
            CreateTargets(world),
            [BuiltInDutyTargetRuleCatalog.CreateTitanHard()]);
        var publisher = new CombatFramePublisher(world, new TargetMemory());

        // 石牢尚未可选时，锁定泰坦不会切向炸弹石。
        ulong selected = 0;
        var switched = false;
        Assert.True(publisher.TryPublish(frame => switched = selector.TrySelectTarget(frame, out selected)));
        Assert.False(switched);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        // 石牢变为可选后，即使开启锁定当前目标也立即转火花岗石牢。
        var targetableGaol = untargetableGaol with { Snapshot = untargetableGaol.Snapshot with { IsTargetable = true } };
        world.SetEntities([titan, boulder, targetableGaol]);
        world.Advance(200);
        Assert.True(publisher.TryPublish(frame => switched = selector.TrySelectTarget(frame, out selected)));
        Assert.True(switched);
        Assert.Equal(12UL, selected);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void DeclarativeDutyTargetRuleIgnoresExpiredNegativeStatusRemainingMs()
    {
        var rule = BuiltInDutyTargetRuleCatalog.CreateWindurstAlexander();
        var alex = EnemyTargetRankerTests.Enemy(10, 5) with { DataId = 19804u };
        var frameWithExpiredStatus = default(CombatFrame) with
        {
            Header = new(1, 1368u, 1),
            Encounter = default(EncounterSnapshot) with { ContentId = 1117u, InCombat = true },
            Statuses = new StatusSnapshot[] { new(10, 5376u, null, -5, 0) }
        };
        Assert.Equal(0, rule.GetPriority(in frameWithExpiredStatus, in alex));

        var frameWithPermanentStatus = frameWithExpiredStatus with
        {
            Statuses = new StatusSnapshot[] { new(10, 5376u, null, 0, 0) { IsPermanent = true } }
        };
        Assert.Null(rule.GetPriority(in frameWithPermanentStatus, in alex));
    }

    private static PlayerSnapshot MakePlayer(JobId job, byte level, uint mp = 10_000u) =>
        new(PlayerId, job, level, Vector3.Zero, 0f, 1000, 1000, mp, 10_000,
            IsMoving: false, IsDead: false, InCombat: true)
        {
            Role = JobRoleFacts.RoleOf(job)
        };

    private static CombatFrame BuildRaiseFrame(JobId job, StatusSnapshot[] statuses)
    {
        var self = CombatRoutineServiceFixture.Friendly(PlayerId, 0) with
        {
            PositionYalms = Vector3.Zero,
            IsTargetable = true
        };
        var deadAlly = CombatRoutineServiceFixture.Member(DeadAllyId, 2) with
        {
            CurrentHp = 0,
            MaxHp = 1000,
            IsDead = true,
            IsTargetable = true,
            PositionYalms = new Vector3(2, 0, 0)
        };
        var party = new PartyMemberSnapshot(2, DeadAllyId, JobId.Paladin, 100, 0, 1000, 0, 0, true)
        {
            IsTargetable = true,
            Role = JobRole.Tank,
            PositionYalms = new Vector3(2, 0, 0)
        };
        var window = new ExecutionWindow(
            GcdCycle: 1,
            GcdDurationMs: 2500,
            GcdRemainingMs: 0,
            GcdQueueOpenMs: 0,
            AnimationLockRemainingMs: 0,
            EstimatedLatencyMs: 0,
            SafetyMarginMs: 0,
            WeaveLockBudgetMs: 600,
            WeavesThatFit: 2,
            AllowedWeaves: 2,
            ConfirmedWeaveCount: 0,
            SubmittedWeaveReservations: 0,
            SubmittedReservations: 0,
            RemainingWeaveCapacity: 2,
            CanSubmitGcd: true,
            OgcdQueueOpen: true,
            CanSubmitOgcd: true,
            SecondHalfOpen: true,
            ClosedForCycle: false);
        return default(CombatFrame) with
        {
            Header = new(1, 100, 5_000),
            Player = MakePlayer(job, 100),
            Encounter = default(EncounterSnapshot) with { InCombat = true, IsPvp = false },
            ExecutionWindow = window,
            Party = new[] { party },
            Entities = new[] { self, deadAlly },
            Statuses = statuses
        };
    }

    private static IMemApiTarget CreateTargets(SimulatedCombatWorld world) =>
        DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                SetTarget(world, (ulong)args![0]!),
            nameof(IMemApiTarget.TryClearTarget) => ClearTarget(world),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

    private static bool SetTarget(SimulatedCombatWorld world, ulong objectId)
    {
        world.SetCurrentTarget(objectId);
        return true;
    }

    private static bool ClearTarget(SimulatedCombatWorld world)
    {
        world.SetCurrentTarget(null);
        return true;
    }
}
