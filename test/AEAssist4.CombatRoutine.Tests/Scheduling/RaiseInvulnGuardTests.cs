using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>复活起身无敌避险停手（<see cref="RaiseInvulnGuard"/>）与宿主调度联动的行为测试。</summary>
public sealed class RaiseInvulnGuardTests
{
    private const uint FillerGcdActionId = 100u;
    private const uint KnownAoeCastId = 9001u;
    private const ulong BossObjectId = 2000UL;

    [Fact]
    public void ToggleIsOptInByDefault()
    {
        Assert.False(new CombatRoutineSettings().PauseOnRaiseDanger);
    }

    [Fact]
    public void HoldsWhenTranscendentAndPositionIsUnsafeOrUpcomingAoeWithinWindow()
    {
        WithFrame(baseFrame =>
        {
            var playerId = baseFrame.Player.ObjectId;
            var nowMs = baseFrame.Header.SampledAtMs;
            var frameWithInvuln = baseFrame with
            {
                Encounter = baseFrame.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress },
                Statuses = new[] { new StatusSnapshot(playerId, RaiseInvulnGuard.TranscendentStatusId, playerId, 4_000, 1) },
                StatusIndex = default
            };

            // 1. WorldHints 报告当前站位不安全。
            var unsafePosHints = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = false },
                HasActiveModule: true);
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in frameWithInvuln, in unsafePosHints, out var rem1));
            Assert.Equal(4_000L, rem1);

            // 2. WorldHints 报告全屏团伤在无敌剩余窗内。
            var raidwideHints = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true, NextRaidwideInMs = 2_500 },
                HasActiveModule: true);
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in frameWithInvuln, in raidwideHints, out _));

            // 3. WorldHints 报告个人/分摊必吃伤害在无敌剩余窗内。
            var personalHints = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true, NextPersonalDamageInMs = 3_800 },
                HasActiveModule: true);
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in frameWithInvuln, in personalHints, out _));

            // 4. WorldHintsFrameOutput.RaidwideAtMs 在无敌剩余窗内。
            var raidwideAtHints = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true },
                RaidwideAtMs: nowMs + 3_000,
                HasActiveModule: true);
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in frameWithInvuln, in raidwideAtHints, out _));

            // 5. CasterMobility 预测脚下将在无敌窗内变为不安全。
            var dwellSoonHints = new WorldHintsFrameOutput(
                WorldHints: new WorldHints
                {
                    IsAvailable = true,
                    IsPositionSafe = true,
                    CasterMobility = new CasterMobilityHints
                    {
                        Flags = CasterMobilityFlags.IsAvailable,
                        ExpectedSafeDwellAtCurrentMs = 2_000
                    }
                },
                HasActiveModule: true);
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in frameWithInvuln, in dwellSoonHints, out _));

            // 6. 机制纯视觉辅助（未开移动接管）报告站位危险或即将团伤。
            WorldHintsFrameOutput emptyHints = default;
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in frameWithInvuln, in emptyHints, out _, visualAssistPositionUnsafe: true));
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in frameWithInvuln, in emptyHints, out _, visualAssistNextAoeInMs: 2_200));

            // 7. 宿主原生兜底：伤害特效标记、敌方 AoE 读条、时间轴 AoE 事件。
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in frameWithInvuln, in emptyHints, out _, partyMarkerImpactAtMs: nowMs + 2_500));

            var enemyCastingAoe = frameWithInvuln with
            {
                Entities = new[]
                {
                    MakeHostile(BossObjectId, new Vector3(0, 0, 5), inCombat: true) with
                    {
                        IsCasting = true,
                        CastActionId = KnownAoeCastId,
                        CastRemainingMs = 2_000
                    }
                },
                EntityIndex = default
            };
            var knownAoes = new HashSet<uint> { KnownAoeCastId };
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in enemyCastingAoe, in emptyHints, out _, knownAoeActions: knownAoes));

            var schedule = new TimelineSchedule(
                60_000, [], [], [], [],
                [new TimelineEncounterEvent("rw1", 8_000, KnownAoeCastId, "Raidwide", 2_000, 2_000,
                    TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High)]);
            var frameAt8s = frameWithInvuln with
            {
                Encounter = frameWithInvuln.Encounter with { CombatElapsedMs = 8_500 }
            };
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in frameAt8s, in emptyHints, out _, timelineSchedule: schedule));
        });
    }

    [Fact]
    public void DoesNotHoldWhenSafeOrAoeArrivesAfterInvulnExpiresOrNoTranscendentOrEdgeCases()
    {
        WithFrame(baseFrame =>
        {
            var playerId = baseFrame.Player.ObjectId;
            var nowMs = baseFrame.Header.SampledAtMs;
            var frameWithShortInvuln = baseFrame with
            {
                Encounter = baseFrame.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress },
                Statuses = new[] { new StatusSnapshot(playerId, RaiseInvulnGuard.TranscendentStatusId, playerId, 1_000, 1) },
                StatusIndex = default
            };

            // 1. 站位安全且无即将到来的 AoE -> 不暂停。
            var safeHints = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true },
                HasActiveModule: true);
            Assert.False(RaiseInvulnGuard.ShouldHoldActions(in frameWithShortInvuln, in safeHints, out _));

            // 2. 无世界提示数据（机制关闭）且无原生 AoE 信号 -> 不暂停。
            WorldHintsFrameOutput emptyHints = default;
            Assert.False(RaiseInvulnGuard.ShouldHoldActions(in frameWithShortInvuln, in emptyHints, out _));

            // 3. 未知地形采样导致的纯地形限制（IsTerrainOnlyCastLimit）不应误判为危险区。
            var terrainOnlyHints = new WorldHintsFrameOutput(
                WorldHints: new WorldHints
                {
                    IsAvailable = true,
                    IsPositionSafe = true,
                    CasterMobility = new CasterMobilityHints
                    {
                        Flags = CasterMobilityFlags.IsAvailable,
                        ExpectedSafeDwellAtCurrentMs = -1
                    }
                },
                HasActiveModule: true)
            {
                IsTerrainOnlyCastLimit = true
            };
            Assert.False(RaiseInvulnGuard.ShouldHoldActions(in frameWithShortInvuln, in terrainOnlyHints, out _));

            // 4. 团伤命中晚于无敌剩余时间（1000ms + 300ms 容差 < 3500ms）-> 无敌保不住，不空等。
            var lateRaidwideHints = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true, NextRaidwideInMs = 3_500 },
                RaidwideAtMs: nowMs + 3_500,
                HasActiveModule: true);
            Assert.False(RaiseInvulnGuard.ShouldHoldActions(in frameWithShortInvuln, in lateRaidwideHints, out _));

            // 5. 无「重生」状态即使处于危险区与即将团伤也不拦截。
            var noTranscendentFrame = frameWithShortInvuln with { Statuses = ReadOnlyMemory<StatusSnapshot>.Empty };
            var dangerHints = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = false, NextRaidwideInMs = 1_000 },
                RaidwideAtMs: nowMs + 1_000,
                HasActiveModule: true);
            Assert.False(RaiseInvulnGuard.ShouldHoldActions(in noTranscendentFrame, in dangerHints, out _));

            // 6. 「重生」已过期（RemainingMs < 0）-> 立即放行。
            var expiredFrame = frameWithShortInvuln with
            {
                Statuses = new[] { new StatusSnapshot(playerId, RaiseInvulnGuard.TranscendentStatusId, playerId, -1, 1) }
            };
            Assert.False(RaiseInvulnGuard.ShouldHoldActions(in expiredFrame, in dangerHints, out _));

            // 7. PvP 或玩家已死亡 -> 不拦截。
            var pvpFrame = frameWithShortInvuln with
            {
                Encounter = frameWithShortInvuln.Encounter with { IsPvp = true }
            };
            Assert.False(RaiseInvulnGuard.ShouldHoldActions(in pvpFrame, in dangerHints, out _));

            var deadFrame = frameWithShortInvuln with
            {
                Player = frameWithShortInvuln.Player with { IsDead = true }
            };
            Assert.False(RaiseInvulnGuard.ShouldHoldActions(in deadFrame, in dangerHints, out _));

            // 8. 无敌剩余时长为 null 时按默认 5s 窗口前瞻；剩余 0ms 时仅覆盖 300ms 容差内即将结算的 AoE。
            var nullRemainingFrame = frameWithShortInvuln with
            {
                Statuses = new[] { new StatusSnapshot(playerId, RaiseInvulnGuard.TranscendentStatusId, playerId, null, 1) },
                StatusIndex = default
            };
            var aoeAt4s = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true, NextRaidwideInMs = 4_000 },
                HasActiveModule: true);
            var aoeAt6s = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true, NextRaidwideInMs = 6_000 },
                HasActiveModule: true);
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in nullRemainingFrame, in aoeAt4s, out var nullRem));
            Assert.Null(nullRem);
            Assert.False(RaiseInvulnGuard.ShouldHoldActions(in nullRemainingFrame, in aoeAt6s, out _));

            var zeroRemainingFrame = frameWithShortInvuln with
            {
                Statuses = new[] { new StatusSnapshot(playerId, RaiseInvulnGuard.TranscendentStatusId, playerId, 0, 1) { IsPermanent = true } },
                StatusIndex = default
            };
            var aoeAt200Ms = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true, NextRaidwideInMs = 200 },
                HasActiveModule: true);
            var aoeAt1000Ms = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true, NextRaidwideInMs = 1_000 },
                HasActiveModule: true);
            Assert.True(RaiseInvulnGuard.ShouldHoldActions(in zeroRemainingFrame, in aoeAt200Ms, out var zeroRem));
            Assert.Equal(0L, zeroRem);
            Assert.False(RaiseInvulnGuard.ShouldHoldActions(in zeroRemainingFrame, in aoeAt1000Ms, out _));
        });
    }

    [Fact]
    public void ServiceSuppressesDispatchDuringTranscendentDangerAndResumesWhenSafeOrExpiredWithoutTouchingManualPause()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Gcd(FillerGcdActionId, castMs: 0));
        world.SetPlayer(world.Player with { Job = JobId.Bard, Role = JobRole.RangedDps, Level = 100 });
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        world.SetEntities([
            new(self, "Player"),
            new(MakeHostile(BossObjectId, new Vector3(0, 0, 5), inCombat: true), "Boss")
        ]);
        world.SetCurrentTarget(BossObjectId);

        var hints = new MutableWorldHintsProvider
        {
            Output = new WorldHintsFrameOutput(
                WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = false },
                HasActiveModule: true,
                IsExclusive: true)
        };
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings
            {
                IsEnabled = true,
                PauseOnRaiseDanger = false
            }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var configDir = new TemporaryDirectory("AEAssist4.RaiseInvulnGuardTests");
        using var service = CombatRoutineTestHost.Create(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(configDir.Path),
            new EncounterTimelineLoader(),
            new CombatTimelineService(),
            new WorldProbe(config, world, auras),
            worldHintsProvider: hints);
        service.IsEnabled = true;

        var fillerKey = new ActionCatalogKey("test.filler");
        InstallHostileGcdRotation(service, fillerKey, FillerGcdActionId);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 1. 开关关闭时：即使持有「重生」且脚下危险，仍正常释放技能。
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, RaiseInvulnGuard.TranscendentStatusId, world.Player.ObjectId, 4_500, 1)]);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.RaiseInvulnHold);
        Assert.False(service.Snapshot.HostState.ActionsSuppressed);
        Assert.Equal(1, world.ActionRequests);

        // 等待 GCD 走完。
        world.Advance(2_600);

        // 2. 开启开关：持有「重生」+ 脚下危险 -> 暂停出手、放宽团伤前瞻窗口、记录活动提示、不篡改手动 IsPaused。
        config.CombatRoutine.PauseOnRaiseDanger = true;
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, RaiseInvulnGuard.TranscendentStatusId, world.Player.ObjectId, 4_000, 1)]);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.HostState.RaiseInvulnHold);
        Assert.True(service.Snapshot.HostState.ActionsSuppressed);
        Assert.False(service.IsPaused);
        Assert.True(hints.LastOptions.RaidwideLeadMs >= RaiseInvulnGuard.MaxUpcomingAoeWindowMs);
        Assert.Equal(1, world.ActionRequests);
        var activity = service.ReadActivitySnapshot();
        Assert.True(activity.HasActive);
        Assert.Equal(CombatActivityKind.HostRaiseInvulnHold, activity.Primary.Kind);

        // 3. 走出危险区（仍持有「重生」但站位安全、无即将团伤）-> 立即恢复出手。
        hints.Output = new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true },
            HasActiveModule: true,
            IsExclusive: true);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.RaiseInvulnHold);
        Assert.False(service.Snapshot.HostState.ActionsSuppressed);
        Assert.Equal(2, world.ActionRequests);

        // 等待 GCD 走完。
        world.Advance(2_600);

        // 4. 再次进入即将团伤（站位安全但 2s 后有团伤）-> 暂停出手；「重生」消失后立刻恢复出手。
        hints.Output = new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true, NextRaidwideInMs = 2_000 },
            HasActiveModule: true,
            IsExclusive: true);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, RaiseInvulnGuard.TranscendentStatusId, world.Player.ObjectId, 3_500, 1)]);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.HostState.RaiseInvulnHold);
        Assert.Equal(2, world.ActionRequests);

        // 去掉「重生」状态（无敌到期或玩家手按解除）-> 立刻恢复出手，并还原默认团伤前瞻窗口。
        world.SetStatuses([]);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.RaiseInvulnHold);
        Assert.False(service.Snapshot.HostState.ActionsSuppressed);
        Assert.Equal(IncomingDamageMitigation.LeadMs, hints.LastOptions.RaidwideLeadMs);
        Assert.Equal(3, world.ActionRequests);

        // 5. 手动暂停不受复活保护解除干扰：IsPaused=true 在无敌/危险消失后保持 true。
        world.Advance(2_600);
        service.IsPaused = true;
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, RaiseInvulnGuard.TranscendentStatusId, world.Player.ObjectId, 4_000, 1)]);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.IsPaused);
        Assert.Equal(3, world.ActionRequests);

        world.SetStatuses([]);
        hints.Output = new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true },
            HasActiveModule: true,
            IsExclusive: true);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.IsPaused);
        Assert.Equal(3, world.ActionRequests);
    }

    private static EntitySnapshot MakeHostile(ulong id, Vector3 position, bool inCombat) =>
        default(EntitySnapshot) with
        {
            ObjectId = id,
            DataId = 100u,
            Category = CombatEntityCategory.Hostile,
            ObjectKind = EntityObjectKind.BattleNpc,
            PositionYalms = position,
            HitboxRadiusYalms = 2f,
            IsTargetable = true,
            IsHostile = true,
            IsDead = false,
            InCombat = inCombat,
            CurrentHp = 100_000,
            MaxHp = 100_000
        };

    private static void InstallHostileGcdRotation(CombatRoutineService service, ActionCatalogKey actionKey, uint actionId)
    {
        var sessionKey = PackageSessionKey.Create("test.raise-guard");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(actionKey, ContractActionKind.Gcd, actionId, ActionTargetCompatibility.Hostile, true)
        ]);
        ResolverCallback resolve = (frame, _) =>
            frame.CurrentTarget.ObjectId is > 0 ? IntentBuild.Gcd(actionKey) : ResolverResult.NoDecision;
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "filler", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("test.raise"), new RotationId("test.raise.rot")),
            "Raise Guard Test",
            "test",
            [JobId.Bard],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                ["Gcd:filler"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve)
            },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("test.raise-guard", "test.raise-guard.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    private static CombatRoutineHotkeys CreateHotkeys(RecordingDispatcher dispatcher) =>
        new(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());

    private sealed class MutableWorldHintsProvider : IWorldHintsProvider
    {
        public WorldHintsFrameOutput Output { get; set; }
        public WorldHintsReadOptions LastOptions { get; private set; }
        public bool IsActiveFor(in CombatFrame frame) => true;
        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options)
        {
            LastOptions = options;
            return Output;
        }
        public void Reset() { }
    }
}
