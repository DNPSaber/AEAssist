using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 契约 ABI 的行为回归：验证声明身份按 rotation 隔离、回调上下文原样承载调用身份与请求标识、预设与冻结及距离边界。
// B04 追加 v3 加法协作面：只读视图默认未知、候选注册/写入器/冻结校验、WithOutlook、受理通知、会话代理与声明版本门控。
public sealed class ContractsAbiPhaseOneTests
{
    [Fact]
    public void EveryAppDeclarationKindHasAStableRotationScopedIdentity()
    {
        var rotation = new RotationIdentity(new("package"), new("rotation"));
        var kinds = new[]
        {
            InvocationKind.Resolver,
            InvocationKind.NamedCommand,
            InvocationKind.Plan,
            InvocationKind.PlanStep,
            InvocationKind.PriorityRequestSource,
            InvocationKind.Hotkey,
            InvocationKind.Timeline,
            InvocationKind.Lifecycle,
            InvocationKind.Update,
            InvocationKind.ExecutionEvent,
            InvocationKind.CandidateBuild,
            InvocationKind.Outlook,
        };
        var identities = kinds.Select(kind => new InvocationIdentity(rotation, kind, "stable-key")).ToArray();

        Assert.Equal(kinds.Length, identities.Distinct().Count());
        Assert.All(identities, identity => Assert.Equal(rotation, identity.Rotation));
        // 既有枚举值不变，v3 只在末尾追加。
        Assert.Equal(10, (int)InvocationKind.CandidateBuild);
        Assert.Equal(11, (int)InvocationKind.Outlook);

        var lifecycleId = identities[(int)InvocationKind.Lifecycle];
        var eventId = identities[(int)InvocationKind.ExecutionEvent];
        var lifecycleCtx = new LifecycleContext(7, lifecycleId);
        var eventCtx = new ExecutionEventContext(7, eventId);
        Assert.Equal(lifecycleId, lifecycleCtx.Invocation);
        Assert.Equal(eventId, eventCtx.Invocation);

        var requestId = new RequestId(42);
        var requestResult = new PriorityRequestResult(PriorityRequestSubmitOutcome.Accepted, requestId, PriorityRequestReason.None);
        Assert.Equal(requestId, requestResult.RequestId);
    }

    [Fact]
    public void NamedSettingPresetWithMutationKeysFrozenRotationClearAndHitboxDistanceNullRadiusWork()
    {
        var preset = new NamedSettingPreset("opener", ["m1"]);
        var updated = preset with { MutationKeys = ["m2", "m3"] };
        Assert.Equal(["m2", "m3"], updated.MutationKeys);

        var frozen = Rotation.Create()
            .Resolver(ResolverLane.Gcd, "main", static (_, _) => ResolverResult.NoDecision)
            .Command("burst", static (_, _) => NamedCommandResult.Completed)
            .Freeze();
        Assert.IsType<Dictionary<string, ResolverCallback>>(frozen.ResolverHandlers);
        Assert.IsType<Dictionary<string, NamedCommandCallback>>(frozen.CommandHandlers);
        Assert.Single(frozen.ResolverHandlers);
        Assert.Single(frozen.CommandHandlers);

        frozen.ClearDelegates();
        Assert.Empty(frozen.ResolverHandlers);
        Assert.Empty(frozen.CommandHandlers);

        var p = new PlayerSnapshot(1, JobId.Bard, 100, Vector3.Zero, 0f, 100, 100, 100, 100) { HitboxRadiusYalms = null };
        var e = default(EntitySnapshot) with { PositionYalms = new Vector3(3f, 0f, 4f), HitboxRadiusYalms = null };
        Assert.Equal(5f, FrameQuery.HitboxDistanceYalms(p, e));

        var nanPlayer = p with { PositionYalms = new Vector3(float.NaN, 0f, 0f) };
        Assert.Null(FrameQuery.HitboxDistanceYalms(nanPlayer, e));
        var infRadius = e with { HitboxRadiusYalms = float.PositiveInfinity };
        Assert.Null(FrameQuery.HitboxDistanceYalms(p, infRadius));
        var negRadius = e with { HitboxRadiusYalms = -1f };
        Assert.Null(FrameQuery.HitboxDistanceYalms(p, negRadius));
    }

    [Fact]
    public void V3ReadOnlyViewsDefaultToUnknownAndNeverFakePermission()
    {
        var view = default(DecisionView);
        Assert.False(view.Forecast.IsAvailable);
        Assert.False(view.Constraints.IsAvailable);
        Assert.False(view.Constraints.HoldCasts);
        Assert.False(view.Constraints.ActionLocked);
        Assert.Null(view.Constraints.MaxCastTimeMs);
        Assert.Null(view.Constraints.MaxStationaryMs);
        Assert.Equal(0L, view.ExecutionEpoch);
        Assert.Equal(default, view.InvocationKey);
        Assert.False(view.SettingsRead.IsAvailable);
        foreach (var partition in new[] { ForecastPartition.Movement, ForecastPartition.Station, ForecastPartition.Hazard, ForecastPartition.Targetable })
            Assert.Equal(ForecastCoverage.Unknown, view.Forecast.GetCoverage(partition));

        // 未启用（IsAvailable=false）时，即使分区字段被写成 Known/Truncated，也不得给出肯定覆盖。
        var unavailable = new EncounterForecastView
        {
            IsAvailable = false,
            MovementCoverage = ForecastCoverage.Known,
            StationCoverage = ForecastCoverage.Truncated,
            HazardCoverage = ForecastCoverage.Known,
            TargetableCoverage = ForecastCoverage.Known,
        };
        Assert.Equal(ForecastCoverage.Unknown, unavailable.GetCoverage(ForecastPartition.Movement));
        Assert.Equal(ForecastCoverage.Unknown, unavailable.GetCoverage(ForecastPartition.Station));
        Assert.Equal(ForecastCoverage.Unknown, unavailable.GetCoverage(ForecastPartition.Hazard));
        Assert.Equal(ForecastCoverage.Unknown, unavailable.GetCoverage(ForecastPartition.Targetable));

        var available = new EncounterForecastView
        {
            IsAvailable = true,
            ContentRevision = 9,
            MovementCoverage = ForecastCoverage.Known,
            StationCoverage = ForecastCoverage.Truncated,
            HazardCoverage = ForecastCoverage.Known,
            TargetableCoverage = ForecastCoverage.Unknown,
        };
        Assert.Equal(9L, available.ContentRevision);
        Assert.Equal(ForecastCoverage.Known, available.GetCoverage(ForecastPartition.Movement));
        Assert.Equal(ForecastCoverage.Truncated, available.GetCoverage(ForecastPartition.Station));
        Assert.Equal(ForecastCoverage.Known, available.GetCoverage(ForecastPartition.Hazard));
        Assert.Equal(ForecastCoverage.Unknown, available.GetCoverage(ForecastPartition.Targetable));
        Assert.Equal(ForecastCoverage.Unknown, available.GetCoverage((ForecastPartition)99));

        // 枚举语义锁定（供 B07 消费）。
        Assert.Equal(1, (int)ForecastCoverage.Known);
        Assert.Equal(2, (int)ForecastCoverage.Truncated);
        Assert.Equal((byte)0, (byte)ForecastAnswer.Unknown);
        Assert.Equal((byte)1, (byte)ForecastAnswer.Allowed);
        Assert.Equal((byte)2, (byte)ForecastAnswer.Blocked);

        var constraints = new ActionConstraintView
        {
            IsAvailable = true,
            MaxCastTimeMs = 1_500,
            MaxStationaryMs = 800,
            HoldCasts = true,
            ActionLocked = true,
        };
        Assert.True(constraints.IsAvailable);
        Assert.Equal(1_500L, constraints.MaxCastTimeMs);
        Assert.Equal(800L, constraints.MaxStationaryMs);
        Assert.True(constraints.HoldCasts);
        Assert.True(constraints.ActionLocked);
        Assert.Equal(constraints, constraints with { });
    }

    [Fact]
    public void V3DecisionSettingsReadMatchesOldReaderContract()
    {
        var settings = new Dictionary<string, SettingValue>
        {
            ["flag"] = SettingValue.FromBool(true),
            ["count"] = SettingValue.FromInt64(7),
            ["ratio"] = SettingValue.FromFiniteDouble(0.5),
            ["text"] = SettingValue.FromText("hello"),
            ["option"] = SettingValue.FromOptionKey("a"),
            ["list"] = SettingValue.FromOrderedUniqueList(["a", "b"]),
            ["steps"] = SettingValue.FromCustomOpenerSteps([new CustomOpenerStep("s1", "gcd-a", 100, WeaveTiming.Asap)]),
        };
        var read = new DecisionSettingsRead(settings);
        Assert.True(read.IsAvailable);
        Assert.True(read.ReadBool("flag"));
        Assert.Equal(7L, read.ReadInt("count"));
        Assert.Equal(0.5d, read.ReadFloat("ratio"));
        Assert.Equal("hello", read.ReadString("text"));
        Assert.Equal("a", read.ReadOption("option"));
        Assert.Equal(["a", "b"], read.ReadStringList("list"));
        var step = Assert.Single(read.ReadSteps("steps"));
        Assert.Equal("s1", step.StepKey);
        Assert.Equal("gcd-a", step.ActionKey);
        Assert.Equal(100L, step.CountdownOffsetMs);
        Assert.True(read.TryGetSetting("count", out var countValue));
        Assert.Equal(SettingValueKind.Int64, countValue.Kind);
        Assert.False(read.TryGetSetting("missing", out _));

        var missing = Assert.Throws<SettingAccessException>(() => read.ReadBool("missing"));
        Assert.Equal("missing", missing.Key);
        Assert.Equal(SettingValueKind.Bool, missing.Expected);
        Assert.Null(missing.Actual);
        var wrong = Assert.Throws<SettingAccessException>(() => read.ReadInt("flag"));
        Assert.Equal("flag", wrong.Key);
        Assert.Equal(SettingValueKind.Int64, wrong.Expected);
        Assert.Equal(SettingValueKind.Bool, wrong.Actual);

        var notAvailable = new DecisionSettingsRead(null);
        Assert.False(notAvailable.IsAvailable);
        Assert.False(notAvailable.TryGetSetting("flag", out _));
        Assert.Throws<SettingAccessException>(() => notAvailable.ReadString("text"));
    }

    [Fact]
    public void V3CandidateAndOutlookRegistrationFreezeAtomicallyAndKeepOldApi()
    {
        CandidateBuildCallback build = EmptyBuild;
        CandidateAcceptedCallback accepted = EmptyAccepted;
        OutlookCallback outlook = EmptyOutlook;
        var frozen = Rotation.Create()
            .ActionCatalog(Catalog())
            .Resolver(ResolverLane.Gcd, "main", static (_, _) => ResolverResult.NoDecision)
            .Resolver(ResolverLane.Ogcd, "weave", static (_, _) => ResolverResult.NoDecision)
            .Command("legacy.cmd", static (_, _) => NamedCommandResult.Completed)
            .WithCandidates(ResolverLane.Gcd, "main", build, accepted)
            .WithCandidates(ResolverLane.Ogcd, "weave", build, accepted)
            .WithOutlook(outlook)
            .Freeze();

        // 冻结面按声明顺序保留候选能力。
        Assert.Equal(2, frozen.CandidateRegistrations.Count);
        Assert.Equal("Gcd:main", frozen.CandidateRegistrations[0].ResolverKey);
        Assert.Equal(ResolverLane.Gcd, frozen.CandidateRegistrations[0].Lane);
        Assert.Same(build, frozen.CandidateRegistrations[0].Build);
        Assert.Same(accepted, frozen.CandidateRegistrations[0].Accepted);
        Assert.Equal("Ogcd:weave", frozen.CandidateRegistrations[1].ResolverKey);
        Assert.Equal(ResolverLane.Ogcd, frozen.CandidateRegistrations[1].Lane);
        Assert.Same(outlook, frozen.Outlook);

        // 旧 API 冻结面保持可用：resolver 顺序、handler 表与 command 不变。
        Assert.Equal(["Gcd:main", "Ogcd:weave"], frozen.Resolvers.Select(item => item.Key).ToArray());
        Assert.Equal(2, frozen.ResolverHandlers.Count);
        Assert.Single(frozen.CommandHandlers);
        Assert.True(frozen.CommandHandlers.ContainsKey("legacy.cmd"));

        frozen.ClearDelegates();
        Assert.Empty(frozen.CandidateRegistrations);
        Assert.Null(frozen.Outlook);
        Assert.Empty(frozen.ResolverHandlers);
        Assert.Empty(frozen.CommandHandlers);
    }

    [Fact]
    public void V3InvalidCandidateDeclarationsAreRejectedAsAWholeAtFreeze()
    {
        static void AssertRejected(Rotation rotation) => Assert.Throws<InvalidOperationException>(() => rotation.Freeze());

        // 悬空键（同键 resolver 不存在）。
        AssertRejected(CreateBaseRotation().WithCandidates(ResolverLane.Gcd, "missing", EmptyBuild, EmptyAccepted));
        // 重复键（同一 "Gcd:main" 声明两次）。
        AssertRejected(CreateBaseRotation()
            .WithCandidates(ResolverLane.Gcd, "main", EmptyBuild, EmptyAccepted)
            .WithCandidates(ResolverLane.Gcd, "main", EmptyBuild, EmptyAccepted));
        // 一批中一条合法、一条悬空：整批拒绝，不产生部分注册。
        AssertRejected(CreateBaseRotation()
            .WithCandidates(ResolverLane.Gcd, "main", EmptyBuild, EmptyAccepted)
            .WithCandidates(ResolverLane.Gcd, "missing", EmptyBuild, EmptyAccepted));
        // 非普通 Gcd/Ogcdn lane（Always 上挂了同键 resolver 也不得附加候选）。
        AssertRejected(Rotation.Create()
            .ActionCatalog(Catalog())
            .Resolver(ResolverLane.Always, "main", static (_, _) => ResolverResult.NoDecision)
            .WithCandidates(ResolverLane.Always, "main", EmptyBuild, EmptyAccepted));
        AssertRejected(CreateBaseRotation().WithCandidates(ResolverLane.Always, "main", EmptyBuild, EmptyAccepted));
        // 空/空白名称、名称含 ':'。
        AssertRejected(CreateBaseRotation().WithCandidates(ResolverLane.Gcd, "", EmptyBuild, EmptyAccepted));
        AssertRejected(CreateBaseRotation().WithCandidates(ResolverLane.Gcd, "   ", EmptyBuild, EmptyAccepted));
        AssertRejected(CreateBaseRotation().WithCandidates(ResolverLane.Gcd, "bad:name", EmptyBuild, EmptyAccepted));
        // 空回调。
        AssertRejected(CreateBaseRotation().WithCandidates(ResolverLane.Gcd, "main", null!, EmptyAccepted));
        AssertRejected(CreateBaseRotation().WithCandidates(ResolverLane.Gcd, "main", EmptyBuild, null!));
        // WithOutlook：null 在 Freeze 拒绝；重复声明在调用时立即拒绝。
        AssertRejected(CreateBaseRotation().WithOutlook(null!));
        Assert.Throws<InvalidOperationException>(() => CreateBaseRotation().WithOutlook(EmptyOutlook).WithOutlook(EmptyOutlook));
        // 已冻结的 Rotation 不接受新协作声明（EnsureMutable）。
        var mutable = CreateBaseRotation().WithCandidates(ResolverLane.Gcd, "main", EmptyBuild, EmptyAccepted);
        _ = mutable.Freeze();
        Assert.Throws<InvalidOperationException>(() => mutable.WithCandidates(ResolverLane.Gcd, "main", EmptyBuild, EmptyAccepted));
        Assert.Throws<InvalidOperationException>(() => mutable.WithOutlook(EmptyOutlook));
    }

    [Fact]
    public void V3CandidateWriterRejectsInvalidBatchWritesAndCandidateBatchKeepsPreferenceOrder()
    {
        var catalog = Catalog();
        var slots = new Candidate[3];
        var writer = new CandidateWriter(slots, catalog, ResolverLane.Gcd);
        Assert.True(writer.IsEmpty);
        Assert.Equal(CandidateWriteError.None, writer.Error);
        Assert.True(writer.TryAdd(10, Intent("gcd-a", ActionLane.Gcd, "a")));
        Assert.True(writer.Count == 1);
        Assert.True(writer.TryAdd(new Candidate(11, Intent("gcd-b", ActionLane.Gcd, "b"))
        {
            Plan = PlannedGcdPlan.Create(new[] { new PlannedGcdStep { ActionKey = new("gcd-a"), Target = ActionTarget.Self } }),
        }));
        Assert.True(writer.TryAdd(12, Intent("gcd-b", ActionLane.Gcd, "c")));
        Assert.Equal(3, writer.Count);
        // 第 4 项超容量：返回 false、保留首个错误；已写槽仍在 writer 内，但宿主按整批拒绝。
        Assert.False(writer.TryAdd(13, Intent("gcd-a", ActionLane.Gcd, "d")));
        Assert.Equal(CandidateWriteError.CapacityExceeded, writer.Error);
        Assert.Equal(3, writer.Count);

        // 局部 ID 重复。
        var duplicate = new CandidateWriter(new Candidate[3], catalog, ResolverLane.Gcd);
        Assert.True(duplicate.TryAdd(1, Intent("gcd-a", ActionLane.Gcd, "a")));
        Assert.False(duplicate.TryAdd(1, Intent("gcd-b", ActionLane.Gcd, "b")));
        Assert.Equal(CandidateWriteError.DuplicateLocalId, duplicate.Error);
        Assert.True(duplicate.Count == 1);
        Assert.False(duplicate.TryAdd(2, Intent("gcd-a", ActionLane.Gcd, "c")));
        Assert.Equal(CandidateWriteError.DuplicateLocalId, duplicate.Error);
        Assert.True(duplicate.Count == 1);

        // 跨 lane：Gcd 附加键拒绝 Ogcd 意图；Ogcd 附加键接受 Ogcd。
        var lane = new CandidateWriter(new Candidate[3], catalog, ResolverLane.Gcd);
        Assert.False(lane.TryAdd(1, Intent("ogcd-a", ActionLane.Ogcd, "x")));
        Assert.Equal(CandidateWriteError.LaneMismatch, lane.Error);
        var ogcd = new CandidateWriter(new Candidate[3], catalog, ResolverLane.Ogcd);
        Assert.True(ogcd.TryAdd(1, Intent("ogcd-a", ActionLane.Ogcd, "x")));

        // 目录键无效 / 缺失。
        var key = new CandidateWriter(new Candidate[3], catalog, ResolverLane.Gcd);
        Assert.False(key.TryAdd(1, Intent("missing-action", ActionLane.Gcd, "x")));
        Assert.Equal(CandidateWriteError.InvalidActionKey, key.Error);
        var blankKey = new CandidateWriter(new Candidate[3], catalog, ResolverLane.Gcd);
        Assert.False(blankKey.TryAdd(1, new ActionIntent(default, ActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self, Source: "x")));
        Assert.Equal(CandidateWriteError.InvalidActionKey, blankKey.Error);

        // 后续计划超过 8 步。
        var plan = new CandidateWriter(new Candidate[3], catalog, ResolverLane.Gcd);
        Assert.False(plan.TryAdd(new Candidate(1, Intent("gcd-a", ActionLane.Gcd, "x")) { Plan = new PlannedGcdPlan { Count = PlannedGcdPlan.MaxSteps + 1 } }));
        Assert.Equal(CandidateWriteError.InvalidPlan, plan.Error);

        // 批次按偏好顺序暴露；Create 截断到 3 项；索引/越界语义。
        var batch = CandidateBatch.Create(new[]
        {
            new Candidate(7, Intent("gcd-a", ActionLane.Gcd, "a")),
            new Candidate(8, Intent("gcd-b", ActionLane.Gcd, "b")),
            new Candidate(9, Intent("gcd-b", ActionLane.Gcd, "c")),
            new Candidate(10, Intent("gcd-a", ActionLane.Gcd, "d")),
        });
        Assert.Equal(3, batch.Count);
        Assert.Equal(7, batch.First.LocalId);
        Assert.Equal(8, batch.Second.LocalId);
        Assert.Equal(9, batch.Third.LocalId);
        Assert.Equal(8, batch[1].LocalId);
        Assert.True(batch.TryGet(2, out var third));
        Assert.Equal(9, third.LocalId);
        Assert.False(batch.TryGet(3, out var overflow));
        Assert.Equal(default(Candidate), overflow);
        Assert.False(batch.TryGet(-1, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = batch[3]; });
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = batch[-1]; });
        Assert.Equal(CandidateBatch.Empty, default(CandidateBatch));
        Assert.False(CandidateBatch.Empty.TryGet(0, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = CandidateBatch.Empty[0]; });

        var invalid = batch with { Count = -1 };
        Assert.False(invalid.TryGet(0, out var missing));
        Assert.Equal(default(Candidate), missing);
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = invalid[0]; });
    }

    [Fact]
    public void V3OutlookPlanAndPlannedGcdPlanValueSemantics()
    {
        var steps = new PlannedGcdStep[10];
        for (var index = 0; index < steps.Length; index++)
        {
            steps[index] = new PlannedGcdStep
            {
                ActionKey = new("gcd-a"),
                Target = ActionTarget.Self,
                StartOffsetMs = index * 100,
                EffectOffsetMs = index * 100 + (index % 2 == 0 ? 0 : 200),
                CastTimeMs = index % 2 == 0 ? 0 : 200,
                DesiredPositional = (byte)(index % 4),
                LostPotency = (ushort)index,
            };
        }

        // Create 只保留可信前 8 步，不填造其余步骤。
        var plan = PlannedGcdPlan.Create(steps);
        Assert.Equal(PlannedGcdPlan.MaxSteps, plan.Count);
        Assert.Equal(8, plan.Count);
        Assert.False(plan.IsEmpty);
        Assert.Equal(0, plan.GetStep(0).StartOffsetMs);
        Assert.Equal(700, plan.GetStep(7).StartOffsetMs);
        Assert.Equal(3, plan.GetStep(7).DesiredPositional);
        Assert.True(plan.TryGetStep(7, out var seventh));
        Assert.Equal(700, seventh.StartOffsetMs);
        Assert.False(plan.TryGetStep(8, out var overflow));
        Assert.Equal(default(PlannedGcdStep), overflow);
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.GetStep(8));
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.GetStep(-1));

        var same = PlannedGcdPlan.Create(steps.AsSpan(0, 8));
        Assert.Equal(plan, same);
        Assert.True(plan == same);
        Assert.False(plan != same);
        Assert.Equal(plan.GetHashCode(), same.GetHashCode());
        var different = new PlannedGcdPlan { Count = plan.Count };
        Assert.NotEqual(plan, different);
        Assert.True(default(PlannedGcdPlan).IsEmpty);

        // OutlookPlan：空判定、视界上限、驻留偏好与 with。
        Assert.True(default(OutlookPlan).IsEmpty);
        Assert.Equal(500, OutlookPlan.MaxHorizonMs);
        var horizonOnly = new OutlookPlan { HorizonMs = 250 };
        Assert.False(horizonOnly.IsEmpty);
        var station = new StationPreference
        {
            IsAvailable = true,
            Anchor = new Vector3(1f, 2f, 3f),
            RadiusYalms = 3f,
            ExpiresAtMs = 1_000,
            LeaveCostPotency = 50,
        };
        var stationOnly = new OutlookPlan { Station = station };
        Assert.False(stationOnly.IsEmpty);
        Assert.True(stationOnly.Station.IsAvailable);
        Assert.Equal(new Vector3(1f, 2f, 3f), stationOnly.Station.Anchor);
        Assert.Equal(3f, stationOnly.Station.RadiusYalms);
        Assert.Equal(1_000L, stationOnly.Station.ExpiresAtMs);
        Assert.Equal(50, stationOnly.Station.LeaveCostPotency);
        var combined = new OutlookPlan { HorizonMs = 500, Gcd = plan, Station = station };
        Assert.Equal(plan, combined.Gcd);
        Assert.Equal(station, combined.Station);

        // FrozenTarget / AcceptedCandidate 字段与可选后续计划。
        Assert.False(default(FrozenTarget).HasObjectId);
        Assert.False(default(FrozenTarget).HasLocation);
        var target = new FrozenTarget(ObjectId: 0x1234UL, LocationYalms: new Vector3(1f, 0f, 2f));
        Assert.True(target.HasObjectId);
        Assert.True(target.HasLocation);
        Assert.Equal(0x1234UL, target.ObjectId);
        Assert.Equal(new Vector3(1f, 0f, 2f), target.LocationYalms);
        Assert.True(new FrozenTarget(ObjectId: 0x1234UL).HasObjectId);
        Assert.False(new FrozenTarget(ObjectId: 0x1234UL).HasLocation);
        Assert.True(new FrozenTarget(LocationYalms: Vector3.Zero).HasLocation);
        Assert.False(new FrozenTarget(LocationYalms: Vector3.Zero).HasObjectId);

        var accepted = new AcceptedCandidate(5, new AttemptId(9, 3), 777, target, 1234);
        Assert.Equal(5, accepted.LocalId);
        Assert.Equal(new AttemptId(9, 3), accepted.AttemptId);
        Assert.Equal(777u, accepted.ActualId);
        Assert.Equal(target, accepted.FrozenTarget);
        Assert.Equal(1234L, accepted.SubmittedAtMs);
        Assert.Null(accepted.Plan);
        var acceptedWithPlan = accepted with { Plan = plan };
        Assert.Equal(plan, acceptedWithPlan.Plan);
        Assert.Equal(5, acceptedWithPlan.LocalId);
        Assert.Equal(acceptedWithPlan, accepted with { Plan = plan });
    }

    [Fact]
    public void V3ProxyRunsCandidatesAcceptedNotificationAndOutlookOnlyWhenExplicitlyV3()
    {
        var identity = new RotationIdentity(new("test"), new("v3"));
        var probe = new V3Probe();
        using var proxy = CreateProxy(identity, 3, probe, out _, out _, out _);
        proxy.SettingsValues = new Dictionary<string, SettingValue> { ["flag"] = SettingValue.FromBool(true) };
        var frame = Frame(JobId.Bard);

        Assert.Equal(3, proxy.ContractVersion);
        Assert.True(proxy.SupportsCandidates("Gcd:main"));
        Assert.False(proxy.SupportsCandidates("Gcd:other"));
        Assert.True(proxy.SupportsOutlook);

        var build = proxy.BuildCandidates(frame, "Gcd:main", 17);
        Assert.Equal(CandidateBuildOutcome.Candidates, build.Outcome);
        Assert.True(build.HasCandidates);
        Assert.Equal(2, build.Batch.Count);
        Assert.Equal(11, build.Batch.First.LocalId);
        Assert.Equal(12, build.Batch.Second.LocalId);
        Assert.Equal("cand-11", build.Batch.First.Intent.Source);
        Assert.Equal("cand-12", build.Batch.Second.Intent.Source);
        Assert.Equal(default(Candidate), build.Batch.Third);
        var buildView = Assert.Single(probe.BuildViews);
        Assert.Equal(new InvocationIdentity(identity, InvocationKind.CandidateBuild, "Gcd:main"), buildView.InvocationKey);
        Assert.Equal(17L, buildView.ExecutionEpoch);
        Assert.False(buildView.Forecast.IsAvailable);
        Assert.Equal(ForecastCoverage.Unknown, buildView.Forecast.GetCoverage(ForecastPartition.Movement));
        Assert.False(buildView.Constraints.IsAvailable);
        Assert.True(buildView.SettingsRead.ReadBool("flag"));
        Assert.Empty(probe.AcceptedNotifications);

        // 受理通知按值传递全字段（含可选后续计划），仅启用键可调用。
        var acceptedPlan = PlannedGcdPlan.Create(new[] { new PlannedGcdStep { ActionKey = new("gcd-a"), Target = ActionTarget.Self } });
        var accepted = new AcceptedCandidate(12, new AttemptId(7, 3), 101, new FrozenTarget(0x1234UL, null), 1234) { Plan = acceptedPlan };
        Assert.True(proxy.NotifyCandidateAccepted("Gcd:main", in accepted));
        var notification = Assert.Single(probe.AcceptedNotifications);
        Assert.Equal(accepted, notification);
        Assert.Equal(12, notification.LocalId);
        Assert.Equal(new AttemptId(7, 3), notification.AttemptId);
        Assert.Equal(101u, notification.ActualId);
        Assert.Equal(new FrozenTarget(0x1234UL, null), notification.FrozenTarget);
        Assert.Equal(1234L, notification.SubmittedAtMs);
        Assert.Equal(acceptedPlan, notification.Plan);
        Assert.False(proxy.NotifyCandidateAccepted("Gcd:other", in accepted));
        Assert.Single(probe.AcceptedNotifications);

        // 纯前瞻：调用身份、epoch、计划与驻留偏好按值返回。
        var outlook = proxy.InvokeOutlook(frame, 23);
        Assert.Equal(OutlookInvocationOutcome.Plan, outlook.Outcome);
        Assert.True(outlook.HasPlan);
        Assert.Equal(250, outlook.Plan.HorizonMs);
        Assert.Equal(2, outlook.Plan.Gcd.Count);
        Assert.Equal("gcd-b", outlook.Plan.Gcd.GetStep(1).ActionKey.Value);
        Assert.True(outlook.Plan.Station.IsAvailable);
        var outlookView = Assert.Single(probe.OutlookViews);
        Assert.Equal(new InvocationIdentity(identity, InvocationKind.Outlook, "outlook"), outlookView.InvocationKey);
        Assert.Equal(23L, outlookView.ExecutionEpoch);
        Assert.False(outlookView.Forecast.IsAvailable);
        Assert.Equal(17L, probe.BuildViews[0].ExecutionEpoch);

        // 旧回调入口在 B04 保持原样可用（调度器接线由 B09 完成）。
        var old = proxy.Resolve(frame, "Gcd:main", 5);
        Assert.Equal(ResolverOutcome.Execute, old.Outcome);
        Assert.Equal("old", old.Intent.Source);
        Assert.Equal(1, probe.OldResolveCalls);
        Assert.Equal(NamedCommandResult.Completed, proxy.InvokeNamedCommand(frame, "legacy.cmd", 5));
        Assert.Equal(1, probe.OldCommandCalls);
        Assert.Equal(["build", "accepted", "outlook", "old.resolve", "old.command"], probe.Trace);
    }

    [Fact]
    public void V1OrV2ProxyIgnoresInjectedCollaborationCallbacksAndKeepsOldPath()
    {
        foreach (var version in new[] { 1, 2 })
        {
            var identity = new RotationIdentity(new("test"), new($"legacy-{version}"));
            var probe = new V3Probe();
            using var proxy = CreateProxy(identity, version, probe, out _, out _, out _);
            var frame = Frame(JobId.Bard);

            Assert.Equal(version, proxy.ContractVersion);
            Assert.False(proxy.SupportsCandidates("Gcd:main"));
            Assert.False(proxy.SupportsOutlook);
            Assert.Equal(CandidateBuildOutcome.Unsupported, proxy.BuildCandidates(frame, "Gcd:main", 1).Outcome);
            Assert.Equal(OutlookInvocationOutcome.Unsupported, proxy.InvokeOutlook(frame, 1).Outcome);
            var accepted = new AcceptedCandidate(1, new AttemptId(0, 1), 1, new FrozenTarget(), 0);
            Assert.False(proxy.NotifyCandidateAccepted("Gcd:main", in accepted));
            Assert.Empty(probe.BuildViews);
            Assert.Empty(probe.OutlookViews);
            Assert.Empty(probe.AcceptedNotifications);
            Assert.Empty(probe.Trace);

            // 旧 resolver/command 仍走旧路径。
            var old = proxy.Resolve(frame, "Gcd:main", 2);
            Assert.Equal(ResolverOutcome.Execute, old.Outcome);
            Assert.Equal("old", old.Intent.Source);
            Assert.Equal(1, probe.OldResolveCalls);
            Assert.Equal(NamedCommandResult.Completed, proxy.InvokeNamedCommand(frame, "legacy.cmd", 2));
            Assert.Equal(1, probe.OldCommandCalls);
        }
    }

    [Fact]
    public void V3ProxyRejectsInvalidBatchesAndIsolatesCallbackFailures()
    {
        var identity = new RotationIdentity(new("test"), new("v3-invalid"));
        var probe = new V3Probe();
        using var proxy = CreateProxy(identity, 3, probe, out var registry, out _, out _);
        var frame = Frame(JobId.Bard);

        // 内容非法：整批拒绝（不返回部分结果），并记录首个错误码诊断。
        foreach (var (mode, error) in new[]
        {
            ("four", CandidateWriteError.CapacityExceeded),
            ("duplicate", CandidateWriteError.DuplicateLocalId),
            ("lane", CandidateWriteError.LaneMismatch),
            ("catalog", CandidateWriteError.InvalidActionKey),
            ("plan", CandidateWriteError.InvalidPlan),
        })
        {
            probe.BuildMode = mode;
            var result = proxy.BuildCandidates(frame, "Gcd:main", 3);
            Assert.Equal(CandidateBuildOutcome.Invalid, result.Outcome);
            Assert.False(result.HasCandidates);
            Assert.Equal(CandidateBatch.Empty, result.Batch);
            Assert.Contains($"CandidateBatchRejected:Gcd:main:{error}", registry.Diagnostics);
        }

        // 构建抛异常：丢弃已写部分，边界隔离不抛出，记录 CallbackFailed。
        probe.BuildMode = "throw";
        var faulted = proxy.BuildCandidates(frame, "Gcd:main", 4);
        Assert.Equal(CandidateBuildOutcome.Faulted, faulted.Outcome);
        Assert.False(faulted.HasCandidates);
        Assert.Equal(CandidateBatch.Empty, faulted.Batch);
        Assert.Contains("CallbackFailed:CandidateBuild", registry.Diagnostics);
        Assert.False(proxy.Faulted);

        // 异常后会话继续可用，且没有上一次的候选残留。
        probe.BuildMode = "empty";
        var empty = proxy.BuildCandidates(frame, "Gcd:main", 5);
        Assert.Equal(CandidateBuildOutcome.NoCandidates, empty.Outcome);
        Assert.False(empty.HasCandidates);
        Assert.Equal(CandidateBatch.Empty, empty.Batch);
        probe.BuildMode = "two";
        var recovered = proxy.BuildCandidates(frame, "Gcd:main", 6);
        Assert.Equal(CandidateBuildOutcome.Candidates, recovered.Outcome);
        Assert.Equal(2, recovered.Batch.Count);
        Assert.Equal(11, recovered.Batch.First.LocalId);

        // 受理通知抛异常：隔离为 false，不撤销请求、不重发/重复通知。
        probe.ThrowOnAccepted = true;
        var accepted = new AcceptedCandidate(11, new AttemptId(1, 2), 100, new FrozenTarget(), 50);
        Assert.False(proxy.NotifyCandidateAccepted("Gcd:main", in accepted));
        Assert.Single(probe.AcceptedNotifications);
        Assert.Contains("CallbackFailed:CandidateAccepted", registry.Diagnostics);
        probe.ThrowOnAccepted = false;
        Assert.True(proxy.NotifyCandidateAccepted("Gcd:main", in accepted));
        Assert.Equal(2, probe.AcceptedNotifications.Count);
    }

    [Fact]
    public void V3ProxySettingFaultInCandidateBuildDisablesRotationAndRejectsNewCalls()
    {
        var identity = new RotationIdentity(new("test"), new("v3-setting-fault"));
        var probe = new V3Probe { BuildMode = "setting-fault" };
        using var proxy = CreateProxy(identity, 3, probe, out var registry, out _, out _);
        var frame = Frame(JobId.Bard);

        var result = proxy.BuildCandidates(frame, "Gcd:main", 3);
        Assert.Equal(CandidateBuildOutcome.Faulted, result.Outcome);
        Assert.True(proxy.Faulted);
        Assert.Contains(registry.Diagnostics, diagnostic => diagnostic.StartsWith("SettingFault:", StringComparison.Ordinal));
        Assert.False(proxy.SupportsCandidates("Gcd:main"));
        Assert.False(proxy.SupportsOutlook);
        var accepted = new AcceptedCandidate(1, new AttemptId(0, 1), 1, new FrozenTarget(), 0);
        Assert.Equal(CandidateBuildOutcome.Rejected, proxy.BuildCandidates(frame, "Gcd:main", 4).Outcome);
        Assert.Equal(OutlookInvocationOutcome.Rejected, proxy.InvokeOutlook(frame, 4).Outcome);
        Assert.False(proxy.NotifyCandidateAccepted("Gcd:main", in accepted));
        Assert.Equal(ResolverOutcome.NoDecision, proxy.Resolve(frame, "Gcd:main", 4).Outcome);
        Assert.Equal(NamedCommandResult.Rejected, proxy.InvokeNamedCommand(frame, "legacy.cmd", 4));
        Assert.Empty(probe.AcceptedNotifications);
    }

    [Fact]
    public void V3ProxyHandlesOutlookOutcomesIncludingInvalidEmptyAndFaulted()
    {
        var identity = new RotationIdentity(new("test"), new("v3-outlook"));
        var probe = new V3Probe();
        using var proxy = CreateProxy(identity, 3, probe, out var registry, out _, out _);
        var frame = Frame(JobId.Bard);

        // 空计划 → NoPlan。
        probe.OutlookResult = default;
        var empty = proxy.InvokeOutlook(frame, 1);
        Assert.Equal(OutlookInvocationOutcome.NoPlan, empty.Outcome);
        Assert.False(empty.HasPlan);
        Assert.Equal(default(OutlookPlan), empty.Plan);

        // 视界越界 (0, 500]：0 与 501 都整份丢弃并记录。
        probe.OutlookResult = new OutlookPlan { HorizonMs = 0, Gcd = PlannedGcdPlan.Create(new[] { new PlannedGcdStep { ActionKey = new("gcd-a") } }) };
        Assert.Equal(OutlookInvocationOutcome.Invalid, proxy.InvokeOutlook(frame, 2).Outcome);
        probe.OutlookResult = new OutlookPlan { HorizonMs = OutlookPlan.MaxHorizonMs + 1 };
        var overHorizon = proxy.InvokeOutlook(frame, 3);
        Assert.Equal(OutlookInvocationOutcome.Invalid, overHorizon.Outcome);
        Assert.Equal(default(OutlookPlan), overHorizon.Plan);
        Assert.Contains("OutlookPlanRejected:Horizon=501:Steps=0", registry.Diagnostics);

        // 步骤超过 8：不截断伪造可用计划，整份丢弃。
        probe.OutlookResult = new OutlookPlan { HorizonMs = 250, Gcd = new PlannedGcdPlan { Count = PlannedGcdPlan.MaxSteps + 1 } };
        var tooMany = proxy.InvokeOutlook(frame, 4);
        Assert.Equal(OutlookInvocationOutcome.Invalid, tooMany.Outcome);
        Assert.Contains("OutlookPlanRejected:Horizon=250:Steps=9", registry.Diagnostics);

        // 边界 500ms 且 8 步 → 合法计划。
        var steps = new PlannedGcdStep[PlannedGcdPlan.MaxSteps];
        for (var index = 0; index < steps.Length; index++)
            steps[index] = new PlannedGcdStep { ActionKey = new("gcd-a"), Target = ActionTarget.Self };
        probe.OutlookResult = new OutlookPlan { HorizonMs = OutlookPlan.MaxHorizonMs, Gcd = PlannedGcdPlan.Create(steps) };
        var valid = proxy.InvokeOutlook(frame, 5);
        Assert.Equal(OutlookInvocationOutcome.Plan, valid.Outcome);
        Assert.True(valid.HasPlan);
        Assert.Equal(500, valid.Plan.HorizonMs);
        Assert.Equal(8, valid.Plan.Gcd.Count);

        // 回调异常 → Faulted（隔离），之后拒绝新调用。
        probe.ThrowOnOutlook = true;
        var faulted = proxy.InvokeOutlook(frame, 6);
        Assert.Equal(OutlookInvocationOutcome.Faulted, faulted.Outcome);
        Assert.Contains("CallbackFailed:Outlook", registry.Diagnostics);
        Assert.False(proxy.Faulted);
        probe.ThrowOnOutlook = false;
        Assert.Equal(OutlookInvocationOutcome.Plan, proxy.InvokeOutlook(frame, 7).Outcome);
    }

    [Fact]
    public void V3ProxyWithoutOutlookOrAfterCloseReturnsExpectedOutcomes()
    {
        var identity = new RotationIdentity(new("test"), new("v3-close"));
        var probe = new V3Probe { BuildMode = "empty" };
        var proxy = CreateProxy(identity, 3, probe, out var registry, out var session, out _, withOutlook: false);
        var frame = Frame(JobId.Bard);

        Assert.False(proxy.SupportsOutlook);
        Assert.Equal(OutlookInvocationOutcome.Unsupported, proxy.InvokeOutlook(frame, 1).Outcome);
        Assert.Equal(CandidateBuildOutcome.NoCandidates, proxy.BuildCandidates(frame, "Gcd:main", 1).Outcome);
        Assert.Equal(CandidateBuildOutcome.Unsupported, proxy.BuildCandidates(frame, "Gcd:other", 1).Outcome);
        // 候选与 Outlook 相互独立：未声明 Outlook 不影响候选受理通知。
        Assert.True(proxy.NotifyCandidateAccepted("Gcd:main", new AcceptedCandidate(1, new AttemptId(0, 1), 1, new FrozenTarget(), 0)));
        Assert.Single(probe.AcceptedNotifications);

        // 关闭会话后：候选/受理拒绝，旧回调也不得进入旧包。
        registry.Close(session);
        Assert.Equal(CandidateBuildOutcome.Rejected, proxy.BuildCandidates(frame, "Gcd:main", 2).Outcome);
        Assert.False(proxy.NotifyCandidateAccepted("Gcd:main", new AcceptedCandidate(1, new AttemptId(0, 1), 1, new FrozenTarget(), 0)));
        Assert.Equal(ResolverOutcome.NoDecision, proxy.Resolve(frame, "Gcd:main", 2).Outcome);
        Assert.Equal(NamedCommandResult.Rejected, proxy.InvokeNamedCommand(frame, "legacy.cmd", 2));
        Assert.Single(probe.AcceptedNotifications);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Equal(0, probe.OldCommandCalls);
        proxy.Dispose();
    }

    [Fact]
    public void V3DeclaredPackageRegistersCollaborationCapabilitiesThroughRotationManager()
    {
        using var root = new TemporaryDirectory();
        const string folder = "TestB04V3Caps";
        var dir = Path.Combine(root.Path, folder);
        Directory.CreateDirectory(dir);
        EmitDynamicPackage(Path.Combine(dir, folder + ".dll"), BuildV3CapabilitiesPackageSource());
        const string acceptedKey = "AEASSIST.B04.ACCEPTED";
        AppDomain.CurrentDomain.SetData(acceptedKey, null);
        try
        {
            using var harness = new RotationManagerTestHarness(acrRootDirectory: root.Path);
            var manager = harness.Manager;
            manager.ReloadAll();

            Assert.Equal(1, manager.Snapshot.LoadedRotationCount);
            Assert.Equal(RotationLoadState.Loaded, Assert.Single(manager.Snapshot.Records, item => item.FolderName == folder).State);
            var loaded = Assert.Single(manager.Snapshot.LoadedRotations);
            Assert.Equal(3, loaded.ContractVersion);
            var rotation = loaded.Rotation;
            Assert.Equal(3, rotation.ContractVersion);
            Assert.True(rotation.SupportsCandidates("Gcd:main"));
            Assert.False(rotation.SupportsCandidates("Gcd:other"));
            Assert.True(rotation.SupportsOutlook);

            var frame = Frame(JobId.Bard);
            var build = rotation.BuildCandidates(frame, "Gcd:main", 9);
            Assert.Equal(CandidateBuildOutcome.Candidates, build.Outcome);
            Assert.Equal(2, build.Batch.Count);
            Assert.Equal(21, build.Batch.First.LocalId);
            Assert.Equal("cand-21", build.Batch.First.Intent.Source);
            Assert.Equal(22, build.Batch.Second.LocalId);

            var accepted = new AcceptedCandidate(22, new AttemptId(4, 2), 101, new FrozenTarget(0x55UL, null), 999);
            Assert.True(rotation.NotifyCandidateAccepted("Gcd:main", in accepted));
            Assert.Equal("22:101:999", AppDomain.CurrentDomain.GetData(acceptedKey) as string);

            var outlook = rotation.InvokeOutlook(frame, 11);
            Assert.Equal(OutlookInvocationOutcome.Plan, outlook.Outcome);
            Assert.Equal(300, outlook.Plan.HorizonMs);
            Assert.Equal(1, outlook.Plan.Gcd.Count);
            Assert.Equal("gcd-a", outlook.Plan.Gcd.GetStep(0).ActionKey.Value);

            // 旧 resolver/command 照常可用（B04 不改调度接线）。
            var old = rotation.Resolve(frame, "Gcd:main", 12);
            Assert.Equal(ResolverOutcome.Execute, old.Outcome);
            Assert.Equal("old-v3", old.Intent.Source);
            Assert.Equal(NamedCommandResult.Completed, rotation.InvokeNamedCommand(frame, "legacy.cmd", 12));
        }
        finally
        {
            AppDomain.CurrentDomain.SetData(acceptedKey, null);
        }
    }

    [Fact]
    public void V1OrV2DeclaredPackageUsingCollaborationCapabilitiesIsRejectedAsInvalidDefinition()
    {
        using var root = new TemporaryDirectory();
        using var harness = new RotationManagerTestHarness(acrRootDirectory: root.Path);
        var manager = harness.Manager;
        foreach (var (folder, versionArgument, declared) in new[]
        {
            ("TestB04V1Caps", "", 1),
            ("TestB04V2Caps", ", ContractVersion = 2", 2),
        })
        {
            var dir = Path.Combine(root.Path, folder);
            Directory.CreateDirectory(dir);
            EmitDynamicPackage(Path.Combine(dir, folder + ".dll"), BuildInvalidCapabilitiesPackageSource(folder, versionArgument));
            manager.Reload(folder);

            var record = Assert.Single(manager.Snapshot.Records, item => item.FolderName == folder);
            Assert.Equal(RotationLoadState.Failed, record.State);
            Assert.Equal(PackageResultReason.InvalidDefinition, record.Reason);
            Assert.Contains("require ContractVersion 3", record.Message, StringComparison.Ordinal);
            Assert.Contains($"declared {declared}", record.Message, StringComparison.Ordinal);
            Assert.Equal(0, manager.Snapshot.LoadedRotationCount);
            Assert.NotNull(manager.LastFailedCandidateContext);
            var weak = manager.LastFailedCandidateContext!;
            CollectUntilUnloaded(weak);
            Assert.False(weak.IsAlive, $"声明 v{declared} 却使用 v3 协作能力的候选 ALC 未被 GC 回收");
        }
    }

    // ── B04 测试辅助 ──

    private static ActionCatalog Catalog() => new(new[]
    {
        new ActionCatalogEntry(new("gcd-a"), ActionKind.Gcd, 100, ActionTargetCompatibility.Any, false),
        new ActionCatalogEntry(new("gcd-b"), ActionKind.Gcd, 101, ActionTargetCompatibility.Any, false),
        new ActionCatalogEntry(new("ogcd-a"), ActionKind.Ogcd, 200, ActionTargetCompatibility.Any, false),
    });

    private static ActionIntent Intent(string key, ActionLane lane, string source)
        => new(new ActionCatalogKey(key), lane == ActionLane.Gcd ? ActionKind.Gcd : ActionKind.Ogcd, lane, ActionTarget.Self, Source: source);

    private static Rotation CreateBaseRotation() => Rotation.Create()
        .ActionCatalog(Catalog())
        .Resolver(ResolverLane.Gcd, "main", static (_, _) => ResolverResult.NoDecision)
        .Resolver(ResolverLane.Ogcd, "weave", static (_, _) => ResolverResult.NoDecision);

    private static void EmptyBuild(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer) { }

    private static void EmptyAccepted(in AcceptedCandidate accepted) { }

    private static OutlookPlan EmptyOutlook(ICombatFrame frame, in DecisionView view) => default;

    private static FrameView Frame(JobId job)
    {
        var frame = new CombatFrame { Player = new() { JobId = job } };
        var view = new FrameView();
        view.Update(in frame);
        return view;
    }

    private static OutlookPlan DefaultOutlook()
    {
        var steps = new[]
        {
            new PlannedGcdStep { ActionKey = new("gcd-a"), Target = ActionTarget.Self, StartOffsetMs = 0, EffectOffsetMs = 0, CastTimeMs = 0 },
            new PlannedGcdStep { ActionKey = new("gcd-b"), Target = ActionTarget.Self, StartOffsetMs = 500, EffectOffsetMs = 700, CastTimeMs = 200, PositionLockMs = 0, RangeYalms = 3f },
        };
        return new OutlookPlan
        {
            HorizonMs = 250,
            Gcd = PlannedGcdPlan.Create(steps),
            Station = new StationPreference
            {
                IsAvailable = true,
                Anchor = new Vector3(1f, 0f, 2f),
                RadiusYalms = 3f,
                ExpiresAtMs = 1_000,
                LeaveCostPotency = 120,
            },
        };
    }

    private static PackageRotationProxy CreateProxy(
        RotationIdentity identity,
        int contractVersion,
        V3Probe probe,
        out PackageInvocationRegistry registry,
        out PackageSessionKey session,
        out ActionCatalog catalog,
        bool withOutlook = true)
    {
        registry = new PackageInvocationRegistry();
        session = PackageSessionKey.Create("b04-" + Guid.NewGuid().ToString("N"));
        registry.RegisterSession(session, static () => { });
        catalog = Catalog();
        var metadata = new RotationMetadata(
            identity,
            "B04",
            "Tests",
            [JobId.Bard],
            1,
            100,
            "Combat",
            ResolverRegistrations: [new("Gcd:main", ResolverLane.Gcd)],
            Commands: [new("legacy.cmd")],
            ActionCatalog: catalog)
        {
            ContractVersion = contractVersion,
        };
        var resolverId = registry.Register(session, PackageCallbackKind.Resolve, (ResolverCallback)probe.OldResolve);
        var commandId = registry.Register(session, PackageCallbackKind.NamedCommand, (NamedCommandCallback)probe.Command);
        var buildId = registry.Register(session, PackageCallbackKind.CandidateBuild, (CandidateBuildCallback)probe.Build);
        var acceptedId = registry.Register(session, PackageCallbackKind.CandidateAccepted, (CandidateAcceptedCallback)probe.Accepted);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new(StringComparer.Ordinal) { ["Gcd:main"] = resolverId },
            Commands = new(StringComparer.Ordinal) { ["legacy.cmd"] = commandId },
            Plans = new(StringComparer.Ordinal),
            CandidateBuilds = new(StringComparer.Ordinal) { ["Gcd:main"] = buildId },
            CandidateAccepted = new(StringComparer.Ordinal) { ["Gcd:main"] = acceptedId },
            Outlook = withOutlook ? registry.Register(session, PackageCallbackKind.Outlook, (OutlookCallback)probe.Outlook) : null,
        };
        return new PackageRotationProxy(registry, session, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
    }

    private static void EmitDynamicPackage(string outputPath, string source)
    {
        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var references = new MetadataReference[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Runtime.dll")),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Collections.dll")),
            MetadataReference.CreateFromFile(typeof(IRoutinePackage).Assembly.Location),
        };
        var compilation = CSharpCompilation.Create(
            Path.GetFileNameWithoutExtension(outputPath),
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var result = compilation.Emit(outputPath);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
    }

    private static string BuildV3CapabilitiesPackageSource() => """
        using System;
        using System.Collections.Generic;
        using AEAssist4.CombatRoutine.Contracts;

        [assembly: CombatRoutinePackage("test.b04.v3caps", ContractVersion = 3)]

        namespace TestB04V3Caps;

        public sealed class Entry : IRoutinePackage
        {
            public PackageId PackageId => new("test.b04.v3caps");

            public IReadOnlyList<RotationInfo> GetRotations() => new RotationInfo[]
            {
                new RotationInfo(new RotationId("main"), "V3 Caps", "Tests", new[] { JobId.Bard }, 1, 100),
            };

            public Rotation CreateRotation(RotationId rotationId) => Rotation.Create()
                .ActionCatalog(new ActionCatalog(new[]
                {
                    new ActionCatalogEntry(new ActionCatalogKey("gcd-a"), ActionKind.Gcd, 100, ActionTargetCompatibility.Any, false),
                    new ActionCatalogEntry(new ActionCatalogKey("gcd-b"), ActionKind.Gcd, 101, ActionTargetCompatibility.Any, false),
                }))
                .Resolver(ResolverLane.Gcd, "main", OldGcd)
                .Command("legacy.cmd", OldCommand)
                .WithCandidates(ResolverLane.Gcd, "main", Build, Accepted)
                .WithOutlook(Outlook);

            private static ResolverResult OldGcd(ICombatFrame frame, IResolverContext context) =>
                ResolverResult.Execute(new ActionIntent(new ActionCatalogKey("gcd-a"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self, Source: "old-v3"));

            private static NamedCommandResult OldCommand(ICombatFrame frame, INamedCommandContext context) => NamedCommandResult.Completed;

            private static void Build(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer)
            {
                writer.TryAdd(21, new ActionIntent(new ActionCatalogKey("gcd-a"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self, Source: "cand-21"));
                writer.TryAdd(22, new ActionIntent(new ActionCatalogKey("gcd-b"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self, Source: "cand-22"));
            }

            private static void Accepted(in AcceptedCandidate accepted) =>
                AppDomain.CurrentDomain.SetData("AEASSIST.B04.ACCEPTED", accepted.LocalId + ":" + accepted.ActualId + ":" + accepted.SubmittedAtMs);

            private static OutlookPlan Outlook(ICombatFrame frame, in DecisionView view) => new OutlookPlan
            {
                HorizonMs = 300,
                Gcd = PlannedGcdPlan.Create(new[] { new PlannedGcdStep { ActionKey = new ActionCatalogKey("gcd-a"), Target = ActionTarget.Self, CastTimeMs = 0 } }),
            };
        }
        """;

    private static string BuildInvalidCapabilitiesPackageSource(string packageId, string versionArgument) => $$"""
        using System.Collections.Generic;
        using AEAssist4.CombatRoutine.Contracts;

        [assembly: CombatRoutinePackage("{{packageId}}"{{versionArgument}})]

        namespace TestB04InvalidCaps;

        public sealed class Entry : IRoutinePackage
        {
            public PackageId PackageId => new("{{packageId}}");

            public IReadOnlyList<RotationInfo> GetRotations() => new RotationInfo[]
            {
                new RotationInfo(new RotationId("main"), "Caps", "Tests", new[] { JobId.Bard }, 1, 100),
            };

            public Rotation CreateRotation(RotationId rotationId) => Rotation.Create()
                .Resolver(ResolverLane.Gcd, "main", static (_, _) => ResolverResult.NoDecision)
                .WithCandidates(ResolverLane.Gcd, "main", Build, Accepted);

            private static void Build(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer) { }

            private static void Accepted(in AcceptedCandidate accepted) { }
        }
        """;

    private static void CollectUntilUnloaded(WeakReference weak)
    {
        var retries = int.TryParse(Environment.GetEnvironmentVariable("AEASSIST_UNLOAD_GC_RETRIES"), out var configured)
            ? configured
            : 10;
        for (var attempt = 0; weak.IsAlive && attempt < retries; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }

    // 代理行为探针：记录 v3 回调调用身份/视图/值，并可按模式构造各类非法/异常批次。
    private sealed class V3Probe
    {
        public List<string> Trace { get; } = [];
        public List<DecisionView> BuildViews { get; } = [];
        public List<DecisionView> OutlookViews { get; } = [];
        public List<AcceptedCandidate> AcceptedNotifications { get; } = [];
        public string BuildMode { get; set; } = "two";
        public bool ThrowOnAccepted { get; set; }
        public bool ThrowOnOutlook { get; set; }
        public OutlookPlan OutlookResult { get; set; } = DefaultOutlook();
        public int OldResolveCalls;
        public int OldCommandCalls;

        public ResolverResult OldResolve(ICombatFrame frame, IResolverContext context)
        {
            OldResolveCalls++;
            Trace.Add("old.resolve");
            return ResolverResult.Execute(Intent("gcd-a", ActionLane.Gcd, "old"));
        }

        public NamedCommandResult Command(ICombatFrame frame, INamedCommandContext context)
        {
            OldCommandCalls++;
            Trace.Add("old.command");
            return NamedCommandResult.Completed;
        }

        public void Build(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer)
        {
            Trace.Add("build");
            BuildViews.Add(view);
            switch (BuildMode)
            {
                case "empty":
                    break;
                case "two":
                    writer.TryAdd(11, Intent("gcd-a", ActionLane.Gcd, "cand-11"));
                    writer.TryAdd(12, Intent("gcd-b", ActionLane.Gcd, "cand-12"));
                    break;
                case "four":
                    writer.TryAdd(1, Intent("gcd-a", ActionLane.Gcd, "c1"));
                    writer.TryAdd(2, Intent("gcd-b", ActionLane.Gcd, "c2"));
                    writer.TryAdd(3, Intent("gcd-a", ActionLane.Gcd, "c3"));
                    writer.TryAdd(4, Intent("gcd-b", ActionLane.Gcd, "c4"));
                    break;
                case "duplicate":
                    writer.TryAdd(1, Intent("gcd-a", ActionLane.Gcd, "c1"));
                    writer.TryAdd(1, Intent("gcd-b", ActionLane.Gcd, "c2"));
                    break;
                case "lane":
                    writer.TryAdd(1, Intent("ogcd-a", ActionLane.Ogcd, "c1"));
                    break;
                case "catalog":
                    writer.TryAdd(1, Intent("missing-action", ActionLane.Gcd, "c1"));
                    break;
                case "plan":
                    writer.TryAdd(new Candidate(1, Intent("gcd-a", ActionLane.Gcd, "c1"))
                    {
                        Plan = new PlannedGcdPlan { Count = PlannedGcdPlan.MaxSteps + 1 },
                    });
                    break;
                case "throw":
                    writer.TryAdd(1, Intent("gcd-a", ActionLane.Gcd, "c1"));
                    throw new InvalidOperationException("candidate build failure");
                case "setting-fault":
                    _ = view.SettingsRead.ReadBool("missing-setting");
                    break;
                default:
                    throw new InvalidOperationException($"Unknown build mode '{BuildMode}'.");
            }
        }

        public void Accepted(in AcceptedCandidate accepted)
        {
            Trace.Add("accepted");
            AcceptedNotifications.Add(accepted);
            if (ThrowOnAccepted)
                throw new InvalidOperationException("accepted callback failure");
        }

        public OutlookPlan Outlook(ICombatFrame frame, in DecisionView view)
        {
            Trace.Add("outlook");
            OutlookViews.Add(view);
            if (ThrowOnOutlook)
                throw new InvalidOperationException("outlook callback failure");
            return OutlookResult;
        }
    }
}
