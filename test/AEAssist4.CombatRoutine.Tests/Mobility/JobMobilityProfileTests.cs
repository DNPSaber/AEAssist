using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mobility;

/// <summary>
/// 全职业位移画像（<see cref="JobMobilityProfile"/>）行为与兼容性测试：
/// 校验全 PvE 职业覆盖、与 <see cref="JobCatalog"/> 真实动作数据一致、运动学分类、
/// 与 <see cref="MovementActionCatalog"/> 100% 兼容，以及零堆分配实时查询行为。
/// </summary>
public sealed class JobMobilityProfileTests
{
    [Fact]
    public void CoversAllStandardPvEJobsAndMatchesJobCatalogActionFacts()
    {
        var standardJobs = JobMobilityProfile.StandardPvEJobs;
        Assert.Equal(21, standardJobs.Length);
        Assert.Equal(23, JobMobilityProfile.AllCombatJobs.Length);

        var knownSet = new HashSet<JobId>();
        for (var i = 0; i < JobMobilityProfile.AllCombatJobs.Length; i++)
        {
            var job = JobMobilityProfile.AllCombatJobs[i];
            Assert.True(knownSet.Add(job));
            Assert.True(JobMobilityProfile.IsKnownPvEJob(job));

            var def = JobCatalog.For(job);
            Assert.NotNull(def);
            var lv100Actions = def!.World.ActionsForLevel(100);
            var byId = new Dictionary<uint, SimulatedActionSpec>();
            for (var a = 0; a < lv100Actions.Count; a++)
                byId[lv100Actions[a].ActionId] = lv100Actions[a];

            var abilities = JobMobilityProfile.ForJob(job);
            for (var m = 0; m < abilities.Length; m++)
            {
                ref readonly var spec = ref abilities[m];
                Assert.Equal(job, spec.Job);
                Assert.True(JobMobilityProfile.TryGetAbility(spec.ActionId, out var lookedUp));
                Assert.Equal(spec, lookedUp);
                Assert.True(spec.TravelDistanceYalms > 0f);
                Assert.True(spec.AnimationLockMs >= 500);
                Assert.NotEqual(MobilityUsageFlags.None, spec.Usage);

                // Tier 分类与威力契约一致性：Tier 0/1 严禁带威力，Tier 2 必带威力。
                if (spec.Tier == MobilityTier.Tier2Damaging)
                {
                    Assert.True(spec.DealsDamage);
                    Assert.True(spec.BasePotency > 0);
                }
                else
                {
                    Assert.False(spec.DealsDamage);
                    Assert.Equal(0, spec.BasePotency);
                }

                // 青魔绒绒织 (11401) 属于功能法术未收录于 DPS 模拟表，其余全部与 JobCatalog Lv100 精确核对。
                if (spec.ActionId == 11401u)
                    continue;

                Assert.True(byId.TryGetValue(spec.ActionId, out var simAction), $"Missing {spec.AsciiName} ({spec.ActionId}) in {job} JobCatalog.");
                Assert.Equal(simAction.Level, spec.UnlockLevel);
                Assert.Equal(simAction.Potency > 0f, spec.DealsDamage);
                Assert.Equal(simAction.Charges, spec.ResolveMaxCharges(100));
            }
        }

        // 无原生位移技能的 PvE 职业已纳入画像目录并返回空切片。
        Assert.True(JobMobilityProfile.ForJob(JobId.Machinist).IsEmpty);
        Assert.True(JobMobilityProfile.ForJob(JobId.Scholar).IsEmpty);
        Assert.True(JobMobilityProfile.ForJob(JobId.Astrologian).IsEmpty);
    }

    [Theory]
    [InlineData(11389u, 200u)]
    [InlineData(18325u, 300u)]
    public void BlueMageDashesRequireTheSpellCost(uint actionId, uint cost)
    {
        Assert.True(JobMobilityProfile.TryGetAbility(actionId, out var dash));
        Assert.Equal(cost, dash.RequiredMpCost);
        var actions = JobCatalog.For(JobId.BlueMage)!.World.ActionsForLevel(80);
        var spell = Assert.Single(actions, a => a.ActionId == actionId);
        Assert.Equal(cost, spell.ResourceCost);
        Assert.Equal(dash.CastRangeYalms, spell.RangeYalms);
        Assert.Equal((float)dash.BasePotency, spell.Potency);
        Assert.Equal(6f, spell.AoeRadiusYalms);
        Assert.Equal(0.5f, spell.AoeSecondaryPotencyMultiplier);
    }

    [Fact]
    public void ClassifiesBlinkVsSlideDashPreFacingAndBackstepKinematicsAccurately()
    {
        // 瞬移（Blink）：缩地、地狱回归、绒绒织不要求沿途线段无普通地火，但仍要求落点安全。
        uint[] blinkIds = [2262u, 24403u, 11401u];
        foreach (var id in blinkIds)
        {
            Assert.True(JobMobilityProfile.TryGetAbility(id, out var spec));
            Assert.Equal(MobilityKinematicsKind.Blink, spec.Kinematics);
            Assert.True(spec.IsBlink);
            Assert.False(spec.RequiresSegmentSafety);
            Assert.True(spec.RequiresDestinationSafety);
            Assert.False(MovementActionCatalog.RequiresSegmentPathSafety(id));
        }

        // 直线滑步/冲刺（SlideDash）：包含黑魔以太步(155)与魔纹步(7419)在内按 FFXIV 真实物理均校验起止线段安全。
        uint[] slideDashIds = [16010u, 34684u, 37008u, 24401u, 24402u, 94u, 36951u, 25762u, 34646u, 24295u, 155u, 7419u, 16461u, 7386u, 36926u, 36934u, 7492u, 7493u, 7506u, 7515u, 112u];
        foreach (var id in slideDashIds)
        {
            Assert.True(JobMobilityProfile.TryGetAbility(id, out var spec));
            Assert.Equal(MobilityKinematicsKind.SlideDash, spec.Kinematics);
            Assert.True(spec.RequiresSegmentSafety);
            Assert.True(MovementActionCatalog.RequiresSegmentPathSafety(id));
        }

        // 自身固定方向位移必须标注 RequiresPreFacing，后跳类必须标注 IsBackward。
        uint[] preFacingIds = [16010u, 34684u, 37008u, 24401u, 24402u, 94u];
        foreach (var id in preFacingIds)
        {
            Assert.True(JobMobilityProfile.TryGetAbility(id, out var spec));
            Assert.True(spec.RequiresPreFacing);
            Assert.True(spec.IsFixedDistance);
            Assert.Equal(0f, spec.CastRangeYalms);
        }

        // 反方向后跳/后撤技能核对。
        Assert.True(JobMobilityProfile.TryGetAbility(94u, out var elusive));
        Assert.True(elusive is { IsBackward: true, RequiresPreFacing: true, TravelDistanceYalms: 15f, TargetMode: MobilityTargetMode.SelfBackward });

        Assert.True(JobMobilityProfile.TryGetAbility(112u, out var repelling));
        Assert.True(repelling is { IsBackward: true, CastRangeYalms: 15f, TravelDistanceYalms: 10f, IsFixedDistance: true, TargetMode: MobilityTargetMode.TargetEnemy, Tier: MobilityTier.Tier0PureUtility });
        var bardActions = JobCatalog.For(JobId.Bard)!.World.ActionsForLevel(15);
        Assert.Equal(repelling.CastRangeYalms, Assert.Single(bardActions, a => a.ActionId == 112u).RangeYalms);

        Assert.True(JobMobilityProfile.TryGetAbility(7493u, out var yaten));
        Assert.True(yaten is { IsBackward: true, CastRangeYalms: 5f, TravelDistanceYalms: 10f, IsFixedDistance: true, Tier: MobilityTier.Tier2Damaging, RequiredGaugeCost: 10 });

        Assert.True(JobMobilityProfile.TryGetAbility(7515u, out var displacement));
        Assert.True(displacement is { IsBackward: true, CastRangeYalms: 5f, TravelDistanceYalms: 15f, IsFixedDistance: true, Tier: MobilityTier.Tier2Damaging });

        // 敌友双选位移核对（武僧雷鸣脚、蝰蛇蛇行、贤者伊卡洛斯）。
        uint[] dualTargetIds = [25762u, 34646u, 24295u];
        foreach (var id in dualTargetIds)
        {
            Assert.True(JobMobilityProfile.TryGetAbility(id, out var spec));
            Assert.Equal(MobilityTargetMode.TargetEnemyOrAlly, spec.TargetMode);
            Assert.True(spec.AcceptsEnemyTarget);
            Assert.True(spec.AcceptsAllyTarget);
            Assert.Equal(MobilityTier.Tier0PureUtility, spec.Tier);
        }
    }

    [Theory]
    [InlineData(50, 1)]
    [InlineData(67, 1)]
    [InlineData(68, 2)]
    [InlineData(77, 2)]
    [InlineData(78, 3)]
    public void EnAvantTracksBothChargeTraits(byte level, byte expected)
    {
        Assert.True(JobMobilityProfile.TryGetAbility(16010u, out var dash));
        Assert.Equal(expected, dash.ResolveMaxCharges(level));
        var actions = JobCatalog.For(JobId.Dancer)!.World.ActionsForLevel(level);
        Assert.Equal(expected, Assert.Single(actions, a => a.ActionId == 16010u).Charges);
    }

    [Fact]
    public void IcarusUnlocksAtLevelForty()
    {
        Assert.True(JobMobilityProfile.TryGetAbility(24295u, out var dash));
        Assert.Equal(40, dash.UnlockLevel);
        var actions = JobCatalog.For(JobId.Sage)!.World.ActionsForLevel(40);
        Assert.Equal(40, Assert.Single(actions, a => a.ActionId == 24295u).Level);
    }

    [Fact]
    public void RemainsBackwardCompatibleWithMovementActionCatalogVetoRules()
    {
        // 非净位移跳跃技能（龙骑跳跃 92 / 高跳 16478）绝不误入位移目录。
        Assert.False(MovementActionCatalog.TryGet(92u, out _));
        Assert.False(MovementActionCatalog.TryGet(16478u, out _));
        Assert.False(JobMobilityProfile.TryGetAbility(92u, out _));
        Assert.False(JobMobilityProfile.TryGetAbility(16478u, out _));
        Assert.False(MovementActionCatalog.TryGet(44932u, out _));
        Assert.False(JobMobilityProfile.TryGetAbility(44932u, out _));

        // 既有 MovementActionCatalog 全部条目与 JobMobilityProfile 一一对齐。
        foreach (var job in JobMobilityProfile.AllCombatJobs)
        {
            var legacySpecs = MovementActionCatalog.ForJob(job);
            for (var i = 0; i < legacySpecs.Length; i++)
            {
                var legacy = legacySpecs[i];
                Assert.True(MovementActionCatalog.TryGetProfile(legacy.ActionId, out var profile));
                Assert.Equal(legacy.Job, profile.Job);
                Assert.Equal(legacy.DealsDamage, profile.DealsDamage);
                Assert.Equal(legacy.AllowManualClipGcd, profile.AllowManualClipGcd);
                Assert.Equal(legacy.Backwards || legacy.Kind == MovementActionKind.BackdashFromTarget, profile.IsBackward);
                Assert.Equal(legacy.OwnedObjectDataId, profile.OwnedAnchorDataId);
                if (legacy.RangeYalms > 0f)
                    Assert.Equal(legacy.RangeYalms, profile.TravelDistanceYalms);
            }
        }

        // 目标突进落点贴圈计算逻辑保持一致。
        var dest = MovementActionCatalog.ComputeTargetDashDestination(Vector3.Zero, new Vector3(10f, 0f, 0f), 2f);
        Assert.Equal(8f, dest.X, 3);
        Assert.Equal(0f, dest.Z, 3);
    }

    [Theory]
    [InlineData(44930u)]
    [InlineData(44931u)]
    public void BeastmasterDashesRequireFullTp(uint actionId)
    {
        var lease = MobilityLease.GrantDamagingEarly(0u, MobilityUsageFlags.ReEngage, 5_000, issuedAtMs: 1_000L);
        ReadOnlySpan<JobMobilityActionRuntime> runtime = [new(actionId, CurrentCharges: 1)];
        var env = new JobMobilityEnvironmentState(HasValidEnemyTarget: true) { BeastmasterTp = 249 };
        JobMobilityCandidateBuffer8 buffer = default;
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.Beastmaster, 50, 1_000L, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.Routine, in lease, runtime, [], in env, buffer));
        Assert.True(JobMobilityProfile.TryGetAbility(actionId, out var dash));
        Assert.True(dash.IsGcd);
        Assert.Equal(1200, dash.BasePotency);
        Assert.Equal(250, dash.RequiredGaugeCost);
        Assert.Equal(15, dash.SharedRecastGroup);
        env = env with { BeastmasterTp = 250 };
        Assert.Equal(1, JobMobilityProfile.QueryAvailable(
            JobId.Beastmaster, 50, 1_000L, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.Routine, in lease, runtime, [], in env, buffer));
    }

    [Fact]
    public void ScalesChargesByLevelAndEnforcesAnchorStatusAndResourcePreconditions()
    {
        JobMobilityCandidateBuffer8 buffer = default;

        // 舞者前冲步在 68 级和 78 级各增加一层充能。
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.Dancer, 49, 1_000L, MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, default, [], [], default, buffer, assumeReadyWhenUnlisted: true));

        var lv50Count = JobMobilityProfile.QueryAvailable(
            JobId.Dancer, 50, 1_000L, MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, default, [], [], default, buffer, assumeReadyWhenUnlisted: true);
        Assert.Equal(1, lv50Count);
        Assert.Equal((byte)1, buffer[0].MaxCharges);

        var lv78Count = JobMobilityProfile.QueryAvailable(
            JobId.Dancer, 78, 1_000L, MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, default, [], [], default, buffer, assumeReadyWhenUnlisted: true);
        Assert.Equal(1, lv78Count);
        Assert.Equal((byte)3, buffer[0].MaxCharges);

        // 镰刀回归 (24403)：缺门槛状态或地狱之门锚点时不可用，两者俱全时放行。
        ReadOnlySpan<JobMobilityActionRuntime> rprRuntime = [new(24403u, CurrentCharges: 1)];
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.Reaper, 100, 1_000L, MobilityUsageFlags.ReturnToAnchor, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, default, rprRuntime, [], new JobMobilityEnvironmentState(HasHellsGateAnchor: true), buffer));

        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.Reaper, 100, 1_000L, MobilityUsageFlags.ReturnToAnchor, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, default, rprRuntime, [JobMobilityProfile.ThresholdStatusId], new JobMobilityEnvironmentState(HasHellsGateAnchor: false), buffer));

        var regressCount = JobMobilityProfile.QueryAvailable(
            JobId.Reaper, 100, 1_000L, MobilityUsageFlags.ReturnToAnchor, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, default, rprRuntime, [JobMobilityProfile.ThresholdStatusId], new JobMobilityEnvironmentState(HasHellsGateAnchor: true), buffer);
        Assert.Equal(1, regressCount);
        Assert.Equal(24403u, buffer[0].Spec.ActionId);
        Assert.True(buffer[0].Spec.IsBlink);

        // 武士晓天 (7492)：即使签发租约，剑气 < 10 仍被前置条件拒绝，>= 10 时放行。
        ReadOnlySpan<JobMobilityActionRuntime> samRuntime = [new(7492u, CurrentCharges: 1)];
        var samLease = MobilityLease.GrantDamagingEarly(7492u, MobilityUsageFlags.ReEngage, 5_000, issuedAtMs: 1_000L);
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.Samurai, 100, 1_500L, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.Routine, in samLease, samRuntime, [], new JobMobilityEnvironmentState(HasValidEnemyTarget: true, SamuraiKenki: 5), buffer));

        var samOk = JobMobilityProfile.QueryAvailable(
            JobId.Samurai, 100, 1_500L, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.Routine, in samLease, samRuntime, [], new JobMobilityEnvironmentState(HasValidEnemyTarget: true, SamuraiKenki: 10), buffer);
        Assert.Equal(1, samOk);
        Assert.True(buffer[0].Authorization.UsedLease);

        // 加速度炸弹（NoMovement）期间屏蔽全部位移能力。
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.Dancer, 100, 1_000L, MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MandatoryHard, default, [], [], new JobMobilityEnvironmentState(IsNoMovementActive: true), buffer, assumeReadyWhenUnlisted: true));
    }

    [Fact]
    public void QueryAvailableFromCombatFrameOrdersTier0FirstAndAllocatesZeroBytes()
    {
        var player = new PlayerSnapshot(
            ObjectId: 10UL,
            JobId: JobId.Dragoon,
            Level: 100,
            PositionYalms: Vector3.Zero,
            FacingRadians: 0f,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u);

        EntitySnapshot[] entities =
        [
            new(50UL, 500u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 15f), 2f, 0f,
                false, false, null, null, true, true, false, true, 100u, 100u, null, null, null),
        ];

        ActionStateSnapshot[] actions =
        [
            new(new("dragonfire-dive"), Availability.Available, 96u, 96u, true, true, 120_000, 0, 1, 1, 0, 0, 800, 21, 20f, ActionTargetCompatibility.Hostile, true, true),
            new(new("winged-glide"), Availability.Available, 36951u, 36951u, true, true, 60_000, 0, 2, 2, 0, 0, 800, 20, 20f, ActionTargetCompatibility.Hostile, true, true),
        ];

        var frame = new CombatFrame(
            new CombatFrameHeader(5_000L, 100u, 1UL),
            player,
            new CurrentTargetSnapshot(50UL),
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            entities,
            ReadOnlyMemory<StatusSnapshot>.Empty,
            null,
            actions,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default);

        var lease = MobilityLease.GrantDamagingEarly(96u, MobilityUsageFlags.ReEngage, 5_000, issuedAtMs: 4_000L);
        JobMobilityCandidateBuffer8 dest = default;

        // 预热后校验顺序与 0 B 堆分配：Tier 0 展翼滑翔 (36951) 排在租约放行的 Tier 2 龙炎冲 (96) 之前。
        var count = JobMobilityProfile.QueryAvailable(
            in frame, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine, in lease, dest);
        Assert.Equal(2, count);
        Assert.Equal(36951u, dest[0].Spec.ActionId);
        Assert.Equal(MobilityTier.Tier0PureUtility, dest[0].Spec.Tier);
        Assert.Equal(96u, dest[1].Spec.ActionId);
        Assert.Equal(MobilityTier.Tier2Damaging, dest[1].Spec.Tier);
        Assert.True(dest[1].Authorization.UsedLease);

        var minAlloc = long.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var c = JobMobilityProfile.QueryAvailable(
                in frame, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine, in lease, dest);
            var delta = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(2, c);
            if (delta < minAlloc)
                minAlloc = delta;
        }

        Assert.Equal(0L, minAlloc);

        // NoMovement 特殊机制在 CombatFrame 入口同样强制拦截。
        var noMoveFrame = frame with { WorldHints = new WorldHints { IsAvailable = true, ImminentSpecialMode = WorldSpecialMode.NoMovement } };
        var blockedCount = JobMobilityProfile.QueryAvailable(
            in noMoveFrame, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.MandatoryHard, in lease, dest);
        Assert.Equal(0, blockedCount);
    }

    [Fact]
    public void EnforcesCasterAndJobSpecificPreconditionsWithZeroHeapAllocationOnRuntimeQuery()
    {
        JobMobilityCandidateBuffer8 dest = default;
        MobilityLease empty = default;

        // 黑魔：以太步 (155) 依赖安全队友，魔纹步 (7419) 依赖黑魔纹状态 + 锚点。
        ReadOnlySpan<JobMobilityActionRuntime> blmRuntime =
        [
            new(155u, CurrentCharges: 1),
            new(7419u, CurrentCharges: 1),
        ];
        ReadOnlySpan<uint> noStatuses = [];
        ReadOnlySpan<uint> withLeyLinesStatus = [JobMobilityProfile.LeyLinesStatusId];

        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.BlackMage, 100, 1_000L, MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, in empty, blmRuntime, noStatuses, default, dest));

        var blmBoth = JobMobilityProfile.QueryAvailable(
            JobId.BlackMage, 100, 1_000L, MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, in empty, blmRuntime, withLeyLinesStatus,
            new JobMobilityEnvironmentState(HasSafeAllyTarget: true, HasSelfStationAnchor: true), dest);
        Assert.Equal(2, blmBoth);

        // 显式运行时重载同样保证 0 B 堆分配。
        var blmEnv = new JobMobilityEnvironmentState(HasSafeAllyTarget: true, HasSelfStationAnchor: true);
        var minAlloc = long.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var c = JobMobilityProfile.QueryAvailable(
                JobId.BlackMage, 100, 1_000L, MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative,
                MobilityUrgency.MechanicAvoidance, in empty, blmRuntime, withLeyLinesStatus, in blmEnv, dest);
            var delta = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(2, c);
            if (delta < minAlloc)
                minAlloc = delta;
        }
        Assert.Equal(0L, minAlloc);

        // 龙骑坠星冲 (16480) 依赖红龙血；忍者雷兽爪 (25777) 依赖雷兽预备；召唤深红旋风 (25835) 依赖火神宠爱。
        var aggressiveLease = MobilityLease.GrantDamagingEarly(0u, MobilityUsageFlags.ReEngage, 5_000, issuedAtMs: 1_000L);
        ReadOnlySpan<JobMobilityActionRuntime> drgRt = [new(16480u, CurrentCharges: 1)];
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.Dragoon, 100, 1_000L, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.Routine, in aggressiveLease, drgRt, noStatuses, new JobMobilityEnvironmentState(HasValidEnemyTarget: true, HasLifeOfTheDragon: false), dest));
        Assert.Equal(1, JobMobilityProfile.QueryAvailable(
            JobId.Dragoon, 100, 1_000L, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.Routine, in aggressiveLease, drgRt, noStatuses, new JobMobilityEnvironmentState(HasValidEnemyTarget: true, HasLifeOfTheDragon: true), dest));

        ReadOnlySpan<JobMobilityActionRuntime> ninRt = [new(25777u, CurrentCharges: 1)];
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.Ninja, 100, 1_000L, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.Routine, in aggressiveLease, ninRt, noStatuses, new JobMobilityEnvironmentState(HasValidEnemyTarget: true), dest));
        Assert.Equal(1, JobMobilityProfile.QueryAvailable(
            JobId.Ninja, 100, 1_000L, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.Routine, in aggressiveLease, ninRt, [JobMobilityProfile.RaijuReadyStatusId], new JobMobilityEnvironmentState(HasValidEnemyTarget: true), dest));

        ReadOnlySpan<JobMobilityActionRuntime> smnRt = [new(25835u, CurrentCharges: 1)];
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.Summoner, 100, 1_000L, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.Routine, in aggressiveLease, smnRt, noStatuses, new JobMobilityEnvironmentState(HasValidEnemyTarget: true), dest));
        Assert.Equal(1, JobMobilityProfile.QueryAvailable(
            JobId.Summoner, 100, 1_000L, MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.Routine, in aggressiveLease, smnRt, [JobMobilityProfile.IfritsFavorStatusId], new JobMobilityEnvironmentState(HasValidEnemyTarget: true), dest));

        // 青魔法师施放若隐若现时需站定并持有至少 200 MP。
        ReadOnlySpan<JobMobilityActionRuntime> bluRt = [new(11401u, CurrentCharges: 1)];
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.BlueMage, 80, 1_000L, MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, in empty, bluRt, noStatuses, new JobMobilityEnvironmentState(CurrentMp: 10_000u, PlayerIsMoving: true), dest));
        Assert.Equal(0, JobMobilityProfile.QueryAvailable(
            JobId.BlueMage, 80, 1_000L, MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, in empty, bluRt, noStatuses, new JobMobilityEnvironmentState(CurrentMp: 199u, PlayerIsMoving: false), dest));
        Assert.Equal(1, JobMobilityProfile.QueryAvailable(
            JobId.BlueMage, 80, 1_000L, MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative,
            MobilityUrgency.MechanicAvoidance, in empty, bluRt, noStatuses, new JobMobilityEnvironmentState(CurrentMp: 200u, PlayerIsMoving: false), dest));
    }
}
