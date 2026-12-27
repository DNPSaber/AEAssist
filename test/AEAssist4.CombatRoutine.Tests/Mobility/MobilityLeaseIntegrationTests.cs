using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mobility;

/// <summary>
/// 端到端验证位移租约通道（<see cref="MobilityLeaseChannel"/>）、回调上下文挂载、
/// 时间轴脚本 <c>GrantMobilityLease</c>/<c>RevokeMobilityLease</c> 缓冲与静态形状检查、
/// 以及 <see cref="MechanicsCoordinator"/> 的租约仲裁与手动覆写兼容性。
/// </summary>
public sealed class MobilityLeaseIntegrationTests : IDisposable
{
    private const ulong PlayerId = 3001UL;
    private const ulong BossId = 4001UL;
    private const uint WarriorOnslaughtId = 7386u;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ae4-mob-lease-" + Guid.NewGuid().ToString("N"));

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class EmptyGeometryData : IMemApiData
    {
        public string? GetActionName(uint id) => null;

        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            info = default;
            return false;
        }
    }

    private sealed class RecordingSink : IMobilityLeaseSink
    {
        public int PublishCount { get; private set; }
        public int ClearCount { get; private set; }
        public MobilityLease LastLease { get; private set; }

        public void PublishMobilityLease(in MobilityLease lease)
        {
            PublishCount++;
            LastLease = lease;
        }

        public void ClearMobilityLease()
        {
            ClearCount++;
            LastLease = default;
        }
    }

    private sealed class ChannelLeaseSink : IMobilityLeaseSink
    {
        private readonly MobilityLeaseChannel _channel;

        public ChannelLeaseSink(MobilityLeaseChannel channel) => _channel = channel;

        public void PublishMobilityLease(in MobilityLease lease)
            => _channel.PublishAcrLease(in lease, lease.IssuedAtMs > 0L ? lease.IssuedAtMs : 0L);

        public void ClearMobilityLease() => _channel.ClearAcrLease();
    }

    private sealed class AutoGazeLeaseData : IMemApiData
    {
        private readonly uint _autoGazeActionId;

        public AutoGazeLeaseData(uint autoGazeActionId) => _autoGazeActionId = autoGazeActionId;

        public string? GetActionName(uint id) => null;

        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            if (id == _autoGazeActionId)
            {
                info = new ActionGeometryInfo(CastType: 1, EffectRange: 50, XAxisModifier: 0, VfxId: 25u, IsAutoGaze: true);
                return true;
            }
            info = default;
            return false;
        }
    }

    [Fact]
    public void Channel_ResolvesRevokePriorityExpiryAndScopedClears()
    {
        var channel = new MobilityLeaseChannel();

        var acrGrant = MobilityLease.GrantDamagingEarly(
            actionId: WarriorOnslaughtId,
            allowedUsage: MobilityUsageFlags.ReEngage,
            validWindowMs: 2_000,
            issuedAtMs: 1_000L,
            maxChargesToConsume: 1,
            priority: 10);
        channel.PublishAcrLease(in acrGrant, 1_000L);
        Assert.Equal(acrGrant, channel.ResolveEffectiveLease(1_500L));

        // 1. 低优先级撤销仍压制高优先级授权（防止任一方误放行非紧急消耗）。
        var timelineRevoke = MobilityLease.Revoke(
            actionId: WarriorOnslaughtId,
            validWindowMs: 1_000,
            issuedAtMs: 1_000L,
            priority: 1);
        channel.PublishTimelineLease(in timelineRevoke, 1_000L, phaseBound: true);
        var resolved = channel.ResolveEffectiveLease(1_500L);
        Assert.True(resolved.IsRevoked);
        Assert.Equal(WarriorOnslaughtId, resolved.ActionId);

        // 2. 切阶段清除 phaseBound 时间轴租约后恢复 ACR 授权。
        channel.ClearTimelinePhaseBound();
        Assert.Equal(acrGrant, channel.ResolveEffectiveLease(1_500L));

        // 3. 同类授权按更高 Priority 仲裁；同优先级时间轴胜出。
        var higherTimelineGrant = MobilityLease.GrantDamagingEarly(
            actionId: WarriorOnslaughtId,
            allowedUsage: MobilityUsageFlags.Evade,
            validWindowMs: 3_000,
            issuedAtMs: 1_000L,
            priority: 20);
        channel.PublishTimelineLease(in higherTimelineGrant, 1_000L, phaseBound: false);
        Assert.Equal(higherTimelineGrant, channel.ResolveEffectiveLease(1_500L));

        // ClearTimelinePhaseBound 不误清非 phaseBound 租约。
        channel.ClearTimelinePhaseBound();
        Assert.Equal(higherTimelineGrant, channel.ResolveEffectiveLease(1_500L));

        // 4. 过期自动清零并回退至 default。
        Assert.Equal(default(MobilityLease), channel.ResolveEffectiveLease(5_000L));
        Assert.Equal(default(MobilityLease), channel.ResolveEffectiveLease(1_500L));

        // 5. ClearAll 同时清理双方。
        channel.PublishAcrLease(in acrGrant, 1_000L);
        channel.PublishTimelineLease(in higherTimelineGrant, 1_000L, phaseBound: false);
        channel.ClearAll();
        Assert.Equal(default(MobilityLease), channel.ResolveEffectiveLease(1_500L));
    }

    [Fact]
    public void Channel_RevokeDoesNotSwallowUnrelatedGrantAndSameSourceRespectsPriorityAndExpiry()
    {
        const uint BetweenTheLinesId = 7419u;
        const uint AetherialManipId = 155u;
        var channel = new MobilityLeaseChannel();

        // 1. 跨源：Revoke(7419) 绝不吞没无关技能 Grant(155)。
        var grantAm = MobilityLease.Grant(AetherialManipId, MobilityUsageFlags.Evade, 2_000, 1_000L, priority: 10);
        var revokeBtl = MobilityLease.Revoke(BetweenTheLinesId, 2_000, 1_000L, priority: 255);
        channel.PublishAcrLease(in grantAm, 1_000L);
        channel.PublishTimelineLease(in revokeBtl, 1_000L, phaseBound: false);
        var resolved = channel.ResolveEffectiveLease(1_500L);
        Assert.True(resolved.IsActive);
        Assert.Equal(AetherialManipId, resolved.ActionId);
        Assert.False(resolved.MatchesAction(BetweenTheLinesId));

        // 2. 同源：Grant(155) 与 Revoke(7419) 并存时同样互不吞没。
        channel.ClearAll();
        channel.PublishAcrLease(in grantAm, 1_000L);
        channel.PublishAcrLease(in revokeBtl, 1_000L);
        resolved = channel.ResolveEffectiveLease(1_500L);
        Assert.True(resolved.IsActive);
        Assert.Equal(AetherialManipId, resolved.ActionId);

        // 3. 高优先级 Grant(7419) 被 Revoke(7419) 拦截时，仍保留无关 Grant(155)。
        var grantBtlHigher = MobilityLease.Grant(BetweenTheLinesId, MobilityUsageFlags.ReturnToAnchor, 2_000, 1_000L, priority: 50);
        channel.PublishTimelineLease(in grantBtlHigher, 1_000L, phaseBound: false);
        resolved = channel.ResolveEffectiveLease(1_500L);
        Assert.True(resolved.IsActive);
        Assert.Equal(AetherialManipId, resolved.ActionId);

        // 4. 同源写入尊重优先级与有效期：低优先级 Grant 不能覆盖未过期高优先级 Grant；过期写入被忽略。
        channel.ClearAll();
        var highGrant = MobilityLease.Grant(AetherialManipId, MobilityUsageFlags.Evade, 2_000, 1_000L, priority: 20);
        var lowGrant = MobilityLease.Grant(AetherialManipId, MobilityUsageFlags.ReEngage, 5_000, 1_100L, priority: 5);
        var expiredGrant = MobilityLease.Grant(AetherialManipId, MobilityUsageFlags.ReEngage, 100, 500L, priority: 99);
        channel.PublishAcrLease(in highGrant, 1_000L);
        channel.PublishAcrLease(in lowGrant, 1_100L);
        channel.PublishAcrLease(in expiredGrant, 1_200L);
        Assert.Equal(highGrant, channel.ResolveEffectiveLease(1_500L));
    }

    [Fact]
    public void CallbackContext_MountsAndClearsMobilityLeaseSinkOnRelease()
    {
        var sink = new RecordingSink();
        var ctx = new LifecycleContext();
        var identity = new InvocationIdentity(new RotationIdentity(new("test.pkg"), new("rot")), InvocationKind.Update, "update");

        Assert.True(ctx.TryRentBase(1L, identity, null, null, sink));
        var lease = MobilityLease.Grant(WarriorOnslaughtId, MobilityUsageFlags.ReEngage, 1_000, 100L);
        ctx.PublishMobilityLease(in lease);
        Assert.Equal(1, sink.PublishCount);
        Assert.Equal(lease, sink.LastLease);

        ctx.ClearMobilityLease();
        Assert.Equal(1, sink.ClearCount);

        ctx.Release();
        // 归还后调用应为空操作，不串扰已释放租约。
        ctx.PublishMobilityLease(in lease);
        ctx.ClearMobilityLease();
        Assert.Equal(1, sink.PublishCount);
        Assert.Equal(1, sink.ClearCount);
    }

    [Fact]
    public void TimelineScript_GrantAndRevokePassShapeAnalysisAndBufferCorrectly()
    {
        Directory.CreateDirectory(_tempDir);
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            public sealed class MobilityLeaseTestScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseFrame("p1").Run(OnFrame);
                }

                private static void OnFrame(in CombatFrame frame, ITimelineJobContext context)
                {
                    var step = frame.Encounter.CombatElapsedMs;
                    if (step == 0)
                    {
                        context.GrantMobilityLease(
                            actionId: 7386u,
                            validWindowMs: 90_000,
                            maxChargesToConsume: 1,
                            minChargesToReserve: 0,
                            allowedUsage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
                            allowEarlyDamaging: true,
                            allowLastCharge: false,
                            phaseBound: true);
                    }
                    else if (step == 100)
                    {
                        context.RevokeMobilityLease(actionId: 7386u, validWindowMs: 4_000, phaseBound: false);
                    }
                    else if (step == 200)
                    {
                        context.GrantMobilityLease(actionId: 7386u, validWindowMs: 0);
                    }
                }
            }
            """;

        var scriptPath = Path.Combine(_tempDir, "MobilityLeaseTestScript.cs");
        File.WriteAllText(scriptPath, source);
        var sourceFile = new TimelineScriptSource("MobilityLeaseTestScript.cs", scriptPath, source);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [sourceFile],
            Path.Combine(_tempDir, ".cache"),
            bypassCache: true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(compile.Success, string.Join(Environment.NewLine, compile.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));
        Assert.DoesNotContain(compile.Diagnostics, d => d.Code.StartsWith("TLPL", StringComparison.Ordinal));
        using var compiled = compile.Compiled!;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        var extraction = TimelineScriptPlanExtractor.Extract(compiled, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics.Select(d => d.Message)));
        var plan = extraction.Plan!;
        using var host = new TimelineScriptHost(
            compiled,
            plan,
            schedule,
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal));
        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("mobility-lease-script-test");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, null, plan, compiled), sessionKey));

        // 0ms: Grant 应被缓冲并将窗口钳位到 60_000ms。
        interpreter.Tick(MakeScriptFrame(1_000L, 0L), null, host);
        Assert.True(host.HasPendingMobilityLease);
        Assert.True(host.PendingMobilityLease.IsActive);
        Assert.True(host.PendingMobilityLease.AllowEarlyDamagingConsumption);
        Assert.Equal(7386u, host.PendingMobilityLease.ActionId);
        Assert.Equal(60_000, host.PendingMobilityLease.ValidWindowMs);
        Assert.True(host.PendingMobilityLeasePhaseBound);
        host.ClearBufferedOutputs();

        // 100ms: Revoke 应被缓冲并标记非 phaseBound。
        interpreter.Tick(MakeScriptFrame(1_100L, 100L), null, host);
        Assert.True(host.HasPendingMobilityLease);
        Assert.True(host.PendingMobilityLease.IsRevoked);
        Assert.Equal(7386u, host.PendingMobilityLease.ActionId);
        Assert.Equal(4_000, host.PendingMobilityLease.ValidWindowMs);
        Assert.False(host.PendingMobilityLeasePhaseBound);
        host.ClearBufferedOutputs();

        // 200ms: 非正窗口被丢弃。
        interpreter.Tick(MakeScriptFrame(1_200L, 200L), null, host);
        Assert.False(host.HasPendingMobilityLease);
    }

    [Fact]
    public void MechanicsCoordinator_ReadsChannelLeaseAndPreservesManualOverride()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;

        var clock = new ZeroClock();
        var channel = new MobilityLeaseChannel();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            mobilityLeaseChannel: channel);

        var warFrame = MakeCombatFrame(10_000L, new Vector3(12f, 0f, 0f));

        // 1. 爆发外：ACR 发布 Grant -> 战士猛攻 (7386u) 放行非紧急消费。
        var grant = MobilityLease.GrantDamagingEarly(
            WarriorOnslaughtId, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade, 600, 10_000L, 1, 1);
        channel.PublishAcrLease(in grant, 10_000L);
        coord.OnCombatFrame(in warFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LastMobilityOptions.Count >= 1);
        Assert.False(coord.LastMobilityOptions[0].IsSurvivalOnly);

        // 2. 爆发期：ACR 发布 Revoke -> 战士猛攻回退为仅救命可用。
        var revoke = MobilityLease.Revoke(WarriorOnslaughtId, 600, 10_100L);
        channel.PublishAcrLease(in revoke, 10_100L);
        var warFrame2 = warFrame with { Header = warFrame.Header with { SampledAtMs = 10_100L } };
        coord.OnCombatFrame(in warFrame2, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LastMobilityOptions.Count >= 1);
        Assert.True(coord.LastMobilityOptions[0].IsSurvivalOnly);

        // 3. 显式 SetMobilityLease 覆写通道（兼容既有测试语义）。
        coord.SetMobilityLease(MobilityLease.GrantDamagingEarly(
            WarriorOnslaughtId, MobilityUsageFlags.ReEngage, 2_000, 10_100L, 1));
        var warFrame3 = warFrame with { Header = warFrame.Header with { SampledAtMs = 10_200L } };
        coord.OnCombatFrame(in warFrame3, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LastMobilityOptions.Count >= 1);
        Assert.False(coord.LastMobilityOptions[0].IsSurvivalOnly);

        // 4. 停用释放清除手动覆写，恢复读取通道（此时通道中为有效撤销租约）。
        config.Mechanics.Enabled = false;
        coord.OnCombatFrame(in warFrame3, isCombatPaused: false, isCombatStopped: false);
        config.Mechanics.Enabled = true;
        var freshRevoke = MobilityLease.Revoke(WarriorOnslaughtId, 600, 10_300L);
        channel.PublishAcrLease(in freshRevoke, 10_300L);
        var warFrame4 = warFrame with { Header = warFrame.Header with { SampledAtMs = 10_300L } };
        coord.OnCombatFrame(in warFrame4, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LastMobilityOptions.Count >= 1);
        Assert.True(coord.LastMobilityOptions[0].IsSurvivalOnly);
    }

    [Fact]
    public void OldPackageLeasePublishedThroughContextStaysVisibleRevocableAndExpiresAcrossAutoGazeSensingAndGate()
    {
        const uint autoGazeActionId = 12345u;
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;

        var clock = new ZeroClock();
        var channel = new MobilityLeaseChannel();
        var sink = new ChannelLeaseSink(channel);
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new AutoGazeLeaseData(autoGazeActionId)),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            mobilityLeaseChannel: channel);

        // 旧包经回调上下文发布租约（非直接写通道）：走 TryRentBase 挂载的 IMobilityLeaseSink 发布面。
        var identity = new InvocationIdentity(new RotationIdentity(new("test.pkg"), new("rot")), InvocationKind.Update, "update");
        var grant = MobilityLease.GrantDamagingEarly(
            WarriorOnslaughtId, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade, 600, 10_000L, 1, 1);
        var grantContext = new LifecycleContext();
        Assert.True(grantContext.TryRentBase(1L, identity, null, null, sink));
        grantContext.PublishMobilityLease(in grant);
        grantContext.Release();

        var baseFrame = MakeCombatFrame(10_000L, new Vector3(12f, 0f, 0f));
        var castingBoss = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 2.0f, 0f,
            false, true, autoGazeActionId, 2500L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        var sensedFrame = baseFrame with { Entities = new[] { castingBoss } };

        // 自动传感 → 接收槽 → 构弧：凝视弧与有效方向快照可见，且旧包租约仍然可见并放行非紧急消费。
        coord.OnCombatFrame(in sensedFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LastFacingGate.IsAvailable);
        Assert.True(coord.LastFacingGate.HasAnyConstraint);
        Assert.True(coord.LastFacingGate.EffectiveArcs.Length >= 1);
        Assert.True(coord.LastForbiddenArcs.Length >= 1);
        Assert.True(coord.LastMobilityOptions.Count >= 1);
        Assert.False(coord.LastMobilityOptions[0].IsSurvivalOnly);

        // 旧包经回调上下文撤销租约：撤销立即对自动传感→接收槽→构弧后的同一帧链路可见。
        var revoke = MobilityLease.Revoke(WarriorOnslaughtId, 600, 10_100L);
        var revokeContext = new LifecycleContext();
        Assert.True(revokeContext.TryRentBase(1L, identity, null, null, sink));
        revokeContext.PublishMobilityLease(in revoke);
        revokeContext.Release();
        var revokeFrame = sensedFrame with { Header = sensedFrame.Header with { SampledAtMs = 10_100L } };
        coord.OnCombatFrame(in revokeFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LastFacingGate.HasAnyConstraint);
        Assert.True(coord.LastMobilityOptions.Count >= 1);
        Assert.True(coord.LastMobilityOptions[0].IsSurvivalOnly);

        // 到期：租约自动失效回退保守默认（不授予新的自动位移，旧租约语义仍可到期清理）。
        Assert.Equal(default(MobilityLease), channel.ResolveEffectiveLease(11_000L));
        var expiredFrame = sensedFrame with { Header = sensedFrame.Header with { SampledAtMs = 11_000L } };
        coord.OnCombatFrame(in expiredFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LastMobilityOptions.Count >= 1);
        Assert.True(coord.LastMobilityOptions[0].IsSurvivalOnly);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // 测试临时目录清理失败不影响结果。
        }
    }

    private static CombatFrame MakeScriptFrame(long sampledAtMs, long combatElapsedMs) =>
        new()
        {
            Header = new CombatFrameHeader(sampledAtMs, 100u, 1UL),
            Player = new PlayerSnapshot(
                PlayerId, JobId.Warrior, 100, Vector3.Zero, 0f, 1000u, 1000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false, IsCasting: false)
            {
                Role = JobRole.Tank
            },
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 100u,
                DutyState = DutyState.InProgress,
                InCombat = true,
                CombatElapsedMs = combatElapsedMs,
                IsHighEndDuty = true,
                IsPvp = false,
            },
        };

    private static CombatFrame MakeCombatFrame(long sampledAtMs, Vector3 playerPos)
    {
        var onslaught = new ActionStateSnapshot(
            new ActionCatalogKey("onslaught"),
            Availability.Available,
            WarriorOnslaughtId,
            WarriorOnslaughtId,
            IsUnlocked: true,
            IsUsable: true,
            CooldownDurationMs: 30_000L,
            CooldownRemainingMs: 0L,
            CurrentCharges: 2,
            MaximumCharges: 2,
            NextChargeRemainingMs: 0L,
            CastTimeMs: 0L,
            AnimationLockMs: 600L,
            RecastGroup: null,
            RangeYalms: 20f,
            TargetCompatibility: ActionTargetCompatibility.Hostile,
            IsOffCooldown: true,
            IsResourceSufficient: true);

        var boss = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 2.0f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };

        return new CombatFrame
        {
            Header = new CombatFrameHeader(sampledAtMs, 100u, 1UL),
            Player = new PlayerSnapshot(
                PlayerId, JobId.Warrior, 100, playerPos, MathF.PI, 100_000u, 100_000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false, IsCasting: false)
            {
                Role = JobRole.Tank
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 100u,
                DutyState = DutyState.InProgress,
                InCombat = true,
                CombatElapsedMs = 15_000L,
                IsHighEndDuty = true,
                IsPvp = false,
            },
            Entities = new[] { boss },
            ActionStates = new[] { onslaught },
        };
    }
}
