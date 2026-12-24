using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using AEAssist4.Scripting;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin;
using Dalamud.Plugin.Internal.Types.Manifest;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Xunit;
using NativeCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 运行时性能、零分配热路径、GC 代次、调用复杂度与可回收 ALC 卸载门禁测试。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
[Trait("gate", "perf")]
public sealed class RuntimePerfGateTests
{
    private const int WarmupIterations = 256;
    private const int MeasureIterations = 2_000;

    private const string ValidTimelineScriptSource = """
        using AEAssist4.CombatRoutine.Contracts;

        namespace PerfGateScripts;

        public sealed class PerfGateScript : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("p1");
                plan.DeclareFlag("gate_started");
                plan.DeclareInt("frame_count");
                plan.OnPhaseEnter("p1").Run(OnEnter);
                plan.OnPhaseFrame("p1").Run(OnEachFrame);
            }

            private static void OnEnter(in CombatFrame frame, ITimelineJobContext context)
                => context.SetFlag("gate_started", true);

            private static void OnEachFrame(in CombatFrame frame, ITimelineJobContext context)
                => context.SetInt("frame_count", context.GetInt("frame_count") + 1);
        }
        """;

    [Fact]
    public void HotkeyFormatterAndCaptureIdleHotPathAllocatesZeroBytes()
    {
        HotkeyFormatter.ClearCachesForTests();
        try
        {
            var chord = new HotkeyChord(VirtualKeys.VK_B, Control: true, Shift: true);
            var capture = new HotkeyCapture();
            var idleKeys = new HashSet<int>();

            // 预热缓存与 JIT。
            for (var i = 0; i < WarmupIterations; i++)
            {
                _ = HotkeyFormatter.Format(chord);
                _ = HotkeyFormatter.Describe(chord);
                capture.Observe(idleKeys);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < MeasureIterations; i++)
            {
                var formatted = HotkeyFormatter.Format(chord);
                var described = HotkeyFormatter.Describe(chord);
                capture.Observe(idleKeys);
                if (formatted.Length == 0 || described.Length == 0)
                    throw new InvalidOperationException("Unexpected empty hotkey text.");
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0, allocated);
        }
        finally
        {
            HotkeyFormatter.ClearCachesForTests();
        }
    }

    [Fact]
    public async Task RotationUiIdleHotkeyEvaluationAndGateDiagnosisAllocateZeroBytes()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        var definition = new RotationUi(
            Controls: [new("burst", "Burst", UiControlKind.Toggle, SettingValue.FromBool(true))],
            Settings: [new("weave", "Weave", UiControlKind.Toggle, SettingValue.FromBool(true))],
            Hotkeys:
            [
                new("hk.combat", "Combat", new(VirtualKeys.VK_J), new(BindingKind.Command, "cmd.a"), CombatOnly: true,
                    Conditions: [new("burst", UiDependencyOperator.Equals, SettingValue.FromBool(true))]),
                new("hk.always", "Always", new(VirtualKeys.VK_K), new(BindingKind.Command, "cmd.b"), CombatOnly: false)
            ]);

        await using var session = ui.CreateSession(
            new(new("perf.pkg"), new("perf.rot")),
            PackageSessionKey.Create("perf-ui"),
            directory.Path,
            definition,
            new HashSet<string>(["cmd.a", "cmd.b"], StringComparer.Ordinal));
        ui.SetCurrent(session);

        var emptyPressed = new HashSet<int>();
        var blockedPressed = new HashSet<int> { VirtualKeys.VK_J };
        var idleInput = new HostInputState(
            IsFocused: true, IsTyping: false, IsPaused: false, InCombat: false,
            PressedKeys: emptyPressed, Control: false, Shift: false, Alt: false, MonotonicMs: 1_000);
        var gatedInput = new HostInputState(
            IsFocused: true, IsTyping: false, IsPaused: true, InCombat: false,
            PressedKeys: blockedPressed, Control: false, Shift: false, Alt: false, MonotonicMs: 1_000);
        IReadOnlyList<(string Key, HotkeyChord Chord, bool CombatOnly)> effectiveList =
        [
            ("hk.combat", new(VirtualKeys.VK_J), true),
            ("hk.always", new(VirtualKeys.VK_K), false)
        ];

        Func<HotkeyDispatch, bool> noDispatch = static _ => false;

        // 预热热键排序、门控诊断缓冲及日志节流首次触发。
        for (var i = 0; i < WarmupIterations; i++)
        {
            session.EvaluateHotkeys(idleInput, noDispatch);
            session.EvaluateHotkeys(gatedInput, noDispatch);
            HotkeyGateDiagnosis.TryDiagnose(gatedInput, inCombat: false, effectiveList, out _, out _, out _);
        }

        // 先跑一帧空输入以排出上一个 gatedInput 留在 _suppressedKeys 的抑制键。
        session.EvaluateHotkeys(idleInput, noDispatch);

        var idleBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MeasureIterations; i++)
            session.EvaluateHotkeys(idleInput, noDispatch);
        var idleAllocated = GC.GetAllocatedBytesForCurrentThread() - idleBefore;

        var gatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MeasureIterations; i++)
            session.EvaluateHotkeys(gatedInput, noDispatch);
        var gatedAllocated = GC.GetAllocatedBytesForCurrentThread() - gatedBefore;

        var diagBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MeasureIterations; i++)
        {
            if (!HotkeyGateDiagnosis.TryDiagnose(gatedInput, inCombat: false, effectiveList, out _, out _, out _))
                throw new InvalidOperationException("Expected blocked hotkey gate.");
        }
        var diagAllocated = GC.GetAllocatedBytesForCurrentThread() - diagBefore;

        Assert.Equal(0, idleAllocated);
        Assert.Equal(0, gatedAllocated);
        Assert.Equal(0, diagAllocated);
        Assert.Equal(HotkeyGateReason.Paused, ui.LastGateDiagnosis.Reason);
    }

    [Fact]
    public void CardHeightCacheSteadyStateUpdatesAndEvictionsAllocateZeroBytes()
    {
        CardHeightCache.Clear();
        try
        {
            var keys = new string[CardHeightCache.Capacity + 2];
            for (var i = 0; i < keys.Length; i++)
                keys[i] = $"perf-card-{i}";

            for (var i = 0; i < CardHeightCache.Capacity; i++)
                CardHeightCache.Remember(keys[i], 80f + i);
            for (var round = 0; round < 8; round++)
            {
                for (var i = 0; i < keys.Length; i++)
                {
                    CardHeightCache.Remember(keys[i], 90f + i);
                    _ = CardHeightCache.TryGet(keys[i], out _);
                }
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < MeasureIterations; i++)
            {
                var key = keys[i % keys.Length];
                CardHeightCache.Remember(key, 120f + (i & 31));
                _ = CardHeightCache.TryGet(key, out _);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0, allocated);
            Assert.Equal(CardHeightCache.Capacity, CardHeightCache.Count);
        }
        finally
        {
            CardHeightCache.Clear();
        }
    }

    [Fact]
    public async Task OnlineDataCenterDamageVfxMatchingAndClassificationAllocateZeroBytes()
    {
        using var directory = new TemporaryDirectory();
        var onlineDataDir = Path.Combine(directory.Path, "OnlineData");
        Directory.CreateDirectory(onlineDataDir);
        await File.WriteAllTextAsync(
            Path.Combine(onlineDataDir, OnlineDataCenter.MultiHitSharedVfxFile),
            """{"formatVersion":1,"revision":1,"payload":{"data":["vfx/lockon/eff/com_share4a1"],"eTag":null}}""",
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            Path.Combine(onlineDataDir, OnlineDataCenter.SharedDamageVfxFile),
            """{"formatVersion":1,"revision":1,"payload":{"data":["vfx/lockon/eff/com_share"],"eTag":null}}""",
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            Path.Combine(onlineDataDir, OnlineDataCenter.SpreadDamageVfxFile),
            """{"formatVersion":1,"revision":1,"payload":{"data":["vfx/lockon/eff/x6r9_loc01_t0a1"],"eTag":null}}""",
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            Path.Combine(onlineDataDir, OnlineDataCenter.TankBusterVfxFile),
            """{"formatVersion":1,"revision":1,"payload":{"data":["vfx/lockon/eff/tank_lockon"],"eTag":null}}""",
            TestContext.Current.CancellationToken);

        var pluginInterface = new TempConfigPluginInterface(directory.Path);
        using var onlineData = new OnlineDataCenter(pluginInterface);
        await onlineData.RestoreFromCacheAsync(TestContext.Current.CancellationToken);

        var multiHit = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/com_share4a1"]);
        var shared = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/com_share"]);
        var spread = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/x6r9_loc01_t0a1"]);
        var tankBuster = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/tank_lockon"]);

        ReadOnlySpan<byte> stackPath = "VFX/LockOn/Eff/com_share4a1_t0.avfx"u8;
        ReadOnlySpan<byte> missPath = "vfx/common/eff/footstep.avfx"u8;

        for (var i = 0; i < WarmupIterations; i++)
        {
            _ = onlineData.MatchesAnyDamageVfx(stackPath);
            _ = onlineData.ClassifyDamageVfx(stackPath);
            _ = onlineData.ClassifyDamageVfx(missPath);
            _ = OnlineDataCenter.ClassifyDamageVfx(stackPath, multiHit, shared, spread, tankBuster);
            _ = OnlineDataCenter.ClassifyDamageVfx(missPath, multiHit, shared, spread, tankBuster);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MeasureIterations; i++)
        {
            if (!onlineData.MatchesAnyDamageVfx(stackPath))
                throw new InvalidOperationException("Expected seeded match.");
            if (onlineData.ClassifyDamageVfx(stackPath) != DamageMarkerKind.MultiHitStack)
                throw new InvalidOperationException("Expected seeded MultiHitStack.");
            if (onlineData.ClassifyDamageVfx(missPath) != DamageMarkerKind.None)
                throw new InvalidOperationException("Expected None.");
            if (OnlineDataCenter.ClassifyDamageVfx(stackPath, multiHit, shared, spread, tankBuster) != DamageMarkerKind.MultiHitStack)
                throw new InvalidOperationException("Expected MultiHitStack.");
            if (OnlineDataCenter.ClassifyDamageVfx(missPath, multiHit, shared, spread, tankBuster) != DamageMarkerKind.None)
                throw new InvalidOperationException("Expected None.");
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void EvaluateNoCastingStatusAllocatesZeroBytes()
    {
        var rules = NoCastingStatusTable.Create(
        [
            new(639, NoCastingStopMode.FullDuration),
            new(3793, NoCastingStopMode.OnExpire)
        ]);
        SchedulerScaffold.WithFrame(baseFrame =>
        {
            var playerId = baseFrame.Player.ObjectId;
            StatusSnapshot[] fullHit = [new(playerId, 639, null, 5_000, null)];
            StatusSnapshot[] countdown = [new(playerId, 3793, null, 4_000, null)];
            StatusSnapshot[] expireHit = [new(playerId, 3793, null, 1_000, null)];
            StatusSnapshot[] miss = [new(playerId, 99_999, null, 5_000, null)];

            var fullFrame = baseFrame with { Statuses = fullHit };
            var countdownFrame = baseFrame with { Statuses = countdown };
            var expireFrame = baseFrame with { Statuses = expireHit };
            var missFrame = baseFrame with { Statuses = miss };

            for (var i = 0; i < WarmupIterations; i++)
            {
                _ = CombatRoutineService.EvaluateNoCastingStatus(in fullFrame, rules);
                _ = CombatRoutineService.EvaluateNoCastingStatus(in countdownFrame, rules);
                _ = CombatRoutineService.EvaluateNoCastingStatus(in expireFrame, rules);
                _ = CombatRoutineService.EvaluateNoCastingStatus(in missFrame, rules);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < MeasureIterations; i++)
            {
                if (CombatRoutineService.EvaluateNoCastingStatus(in fullFrame, rules).SuppressingStatusId != 639u)
                    throw new InvalidOperationException("Expected 639.");
                if (CombatRoutineService.EvaluateNoCastingStatus(in countdownFrame, rules).MaxCastTimeMs != 2_500L)
                    throw new InvalidOperationException("Expected 2500.");
                if (CombatRoutineService.EvaluateNoCastingStatus(in expireFrame, rules).SuppressingStatusId != 3793u)
                    throw new InvalidOperationException("Expected 3793.");
                // 逐字段检查空结果，避免记录相等比较首次初始化两个可空值比较器干扰分配计量。
                var missResult = CombatRoutineService.EvaluateNoCastingStatus(in missFrame, rules);
                if (missResult.SuppressingStatusId.HasValue || missResult.MaxCastTimeMs.HasValue)
                    throw new InvalidOperationException("Expected miss.");
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0, allocated);
        });
    }

    [Fact]
    public void SchedulerDiagnosticsStructuredRecordingAllocatesZeroBytes()
    {
        var diagnostics = new SchedulerDiagnostics(enabled: true);
        diagnostics.NoteFrame(1_000);

        for (var i = 0; i < WarmupIterations; i++)
        {
            diagnostics.RecordResolver("r1", ResolverOutcome.StopForFrame);
            diagnostics.RecordPlanRequest("burst", PlanRequestResult.Busy);
            diagnostics.RecordSubmitted(1, 42);
            diagnostics.RecordAttemptState(ActionAttemptState.Confirmed, 42);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MeasureIterations; i++)
        {
            diagnostics.RecordResolver("r1", ResolverOutcome.StopForFrame);
            diagnostics.RecordPlanRequest("burst", PlanRequestResult.Busy);
            diagnostics.RecordSubmitted(1, 42);
            diagnostics.RecordAttemptState(ActionAttemptState.Confirmed, 42);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(128, diagnostics.Diagnostics.Count);
    }

    [Fact]
    public void BossModRebornIpcSteadyStateDutyFramesQueryPluginsOnceAndAllocateZeroBytes()
    {
        using var plugins = new StubBmrPluginInterface();
        using var ipc = new BossModRebornIpc(plugins);
        var frame = default(CombatFrame) with
        {
            Header = new(1_000, 1, 1),
            Encounter = default(EncounterSnapshot) with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress }
        };

        for (var i = 0; i < WarmupIterations; i++)
            _ = ipc.Read(in frame);

        var queriesAfterWarmup = plugins.InstalledPluginQueries;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1_000; i++)
        {
            var hint = ipc.Read(in frame);
            if (!hint.HoldCasts || hint.RaidwideAtMs != 2_400)
                throw new InvalidOperationException("Unexpected BMR IPC hint.");
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(1, queriesAfterWarmup);
        Assert.Equal(1, plugins.InstalledPluginQueries);
        Assert.Equal(0, allocated);

        plugins.RaiseActivePluginsChanged();
        _ = ipc.Read(in frame);
        Assert.Equal(2, plugins.InstalledPluginQueries);
    }

    [Fact]
    public void TargetSelectorOutOfCombatIdleWith512StatusesAllocatesZeroBytes()
    {
        var invincibleQueries = 0;
        var configuration = new Configuration
        {
            TargetSelector = new()
            {
                Enabled = true,
                KeepCurrentTarget = false,
                ExcludeIgnoreMarkedTargets = true,
                ExcludeTrainingDummies = true
            }
        };
        var selector = new TargetSelectorService(configuration, new StubMemApiTarget(), [], () =>
        {
            invincibleQueries++;
            return new HashSet<uint> { 325 };
        });

        var friendlies = new EntitySnapshot[8];
        for (var i = 0; i < friendlies.Length; i++)
        {
            friendlies[i] = new EntitySnapshot(
                ObjectId: (ulong)(10 + i),
                DataId: (uint)(100 + i),
                Category: CombatEntityCategory.Friendly,
                PositionYalms: new Vector3(i + 1, 0, 0),
                HitboxRadiusYalms: 0.5f,
                FacingRadians: 0f,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: false,
                IsDead: false,
                InCombat: false,
                CurrentHp: 100,
                MaxHp: 100,
                CurrentMp: 0,
                MaxMp: 0,
                CurrentTargetObjectId: null);
        }

        var statuses = new StatusSnapshot[512];
        for (var i = 0; i < statuses.Length; i++)
            statuses[i] = new StatusSnapshot((ulong)(10 + (i % 8)), (uint)(300 + i), 1, 10_000, 0);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000, 70, 1),
            Player = default(PlayerSnapshot) with { ObjectId = 1, InCombat = false },
            Encounter = default(EncounterSnapshot) with { InCombat = false, DutyState = DutyState.None, IsPvp = false },
            Entities = friendlies,
            Statuses = statuses,
            EnemyList = new(Availability.Available, default)
        };

        for (var i = 0; i < WarmupIterations; i++)
        {
            frame = frame with { Header = frame.Header with { SampledAtMs = 1_000 + i * 16L } };
            _ = selector.TrySelectTarget(in frame, out _);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MeasureIterations; i++)
        {
            frame = frame with { Header = frame.Header with { SampledAtMs = 1_000 + (WarmupIterations + i) * 16L } };
            if (selector.TrySelectTarget(in frame, out _))
                throw new InvalidOperationException("Unexpected target selection out of combat.");
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(0, invincibleQueries);
    }

    [Fact]
    public unsafe void MemApiSnapshotSourceWith200EntitiesAnd8PartyMembersAvoidsSearchByIdAndTargetObjectGetters()
    {
        var searchByIdCalls = 0;
        var searchByEntityIdCalls = 0;
        var targetObjectGetterCalls = 0;
        var partyMemberGameObjectCalls = 0;

        var castVtable = new NativeCharacter.CharacterVirtualTable { GetCastInfo = &PresentCastInfo };
        var castingActor = new CharacterWithCast
        {
            Character = new() { VirtualTable = &castVtable },
            Cast = new()
            {
                IsCasting = true,
                ActionId = 42,
                TargetId = new() { Id = 0x100000001UL },
                CurrentCastTime = 1.0f,
                TotalCastTime = 2.0f
            }
        };
        var castingAddress = (nint)(&castingActor);

        var objects = new IGameObject[200];
        for (var i = 0; i < objects.Length; i++)
        {
            var entityId = (uint)(i + 1);
            var gameObjectId = 0x100000000UL + entityId;
            var targetGameObjectId = 0x100000000UL + (uint)((i + 1) % 200 + 1);
            var address = i % 10 == 0 ? castingAddress : nint.Zero;
            objects[i] = DispatchProxyStub.Create<IBattleNpc>((method, _) =>
            {
                switch (method.Name)
                {
                    case "get_Address":
                        return address;
                    case "get_EntityId":
                        return entityId;
                    case "get_GameObjectId":
                        return gameObjectId;
                    case "get_BaseId":
                        return 1000u + entityId;
                    case "get_ObjectKind":
                        return ObjectKind.BattleNpc;
                    case "get_Position":
                        return new Vector3(i, 0, 0);
                    case "get_HitboxRadius":
                        return 0.5f;
                    case "get_IsTargetable":
                        return true;
                    case "get_CurrentHp":
                    case "get_MaxHp":
                        return 10_000u;
                    case "get_StatusFlags":
                        return StatusFlags.Hostile | StatusFlags.InCombat;
                    case "get_TargetObjectId":
                        return targetGameObjectId;
                    case "get_TargetObject":
                        targetObjectGetterCalls++;
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });
        }

        var partyMembers = new Dalamud.Game.ClientState.Party.IPartyMember[8];
        for (var i = 0; i < partyMembers.Length; i++)
        {
            var memberEntityId = (uint)(i + 1);
            partyMembers[i] = DispatchProxyStub.Create<Dalamud.Game.ClientState.Party.IPartyMember>((method, _) =>
                method.Name switch
                {
                    "get_EntityId" => memberEntityId,
                    "get_GameObject" => CountPartyGameObject(ref partyMemberGameObjectCalls),
                    _ => DispatchProxyStub.Default(method.ReturnType)
                });
        }

        var table = DispatchProxyStub.Create<IObjectTable>((method, _) => method.Name switch
        {
            "get_LocalPlayer" => null,
            "GetEnumerator" => ((IEnumerable<IGameObject>)objects).GetEnumerator(),
            "SearchById" => CountSearchById(ref searchByIdCalls),
            "SearchByEntityId" => CountSearchById(ref searchByEntityIdCalls),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var party = DispatchProxyStub.Create<IPartyList>((method, args) => method.Name switch
        {
            "get_Length" => partyMembers.Length,
            "get_Item" => partyMembers[(int)args![0]!],
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var combat = DispatchProxyStub.Create<IMemApiCombat>((_, _) => false);
        var target = DispatchProxyStub.Create<IMemApiTarget>((method, _) => method.Name == nameof(IMemApiTarget.CanAttackBattleNpc)
            ? true
            : DispatchProxyStub.Default(method.ReturnType));
        var data = DispatchProxyStub.Create<IMemApiData>((_, _) => false);

        var source = new MemApiCombatFrameSnapshotSource(
            clientState: null!, playerState: null!, objectTable: table, partyList: party, targetManager: null!,
            condition: null!, jobGauges: null!, countdown: null!, duty: null!, actions: null!, combat: combat,
            target: target, potions: null!, clock: null!, data: data);

        var entityBuffer = new EntitySnapshot[256];
        var partyBuffer = new PartyMemberSnapshot[8];
        var statusBuffer = new StatusSnapshot[64];

        Assert.True(source.TryCopyEntities(entityBuffer, out var entityCount));
        Assert.True(source.TryCopyParty(partyBuffer, out var partyCount));
        Assert.True(source.TryCopyStatuses(statusBuffer, out var statusCount));

        Assert.Equal(200, entityCount);
        Assert.Equal(8, partyCount);
        Assert.Equal(0, statusCount);
        Assert.Equal(0, searchByIdCalls);
        Assert.Equal(0, searchByEntityIdCalls);
        Assert.Equal(0, targetObjectGetterCalls);
        Assert.Equal(0, partyMemberGameObjectCalls);
        Assert.Equal(1u, entityBuffer[0].CastTargetObjectId);
        Assert.Equal(2u, entityBuffer[0].CurrentTargetObjectId);
    }

    [Fact]
    public void MemApiSnapshotSourceIdleStoppedSamplingSkipsAllTableScans()
    {
        var enumeratorCalls = 0;
        var partyLengthCalls = 0;
        var isDummyCalls = 0;

        var npc = DispatchProxyStub.Create<IBattleNpc>((method, _) => method.Name switch
        {
            "get_EntityId" => 11u,
            "get_ObjectKind" => ObjectKind.BattleNpc,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        IGameObject[] objects = [npc];

        var player = DispatchProxyStub.Create<Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter>(
            (method, _) => method.Name == "get_EntityId" ? 1u : DispatchProxyStub.Default(method.ReturnType));
        var table = DispatchProxyStub.Create<IObjectTable>((method, _) => method.Name switch
        {
            "get_LocalPlayer" => player,
            "GetEnumerator" => CountAndReturnEnumerator(ref enumeratorCalls, objects),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var party = DispatchProxyStub.Create<IPartyList>((method, _) =>
        {
            if (method.Name == "get_Length")
                partyLengthCalls++;
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var client = DispatchProxyStub.Create<IClientState>((method, _) => method.Name == "get_IsLoggedIn"
            ? true
            : DispatchProxyStub.Default(method.ReturnType));
        var condition = DispatchProxyStub.Create<ICondition>((_, _) => false);
        var countdown = DispatchProxyStub.Create<IMemApiCountdown>((method, _) => method.Name == "IsActive"
            ? false
            : DispatchProxyStub.Default(method.ReturnType));
        var combat = DispatchProxyStub.Create<IMemApiCombat>((method, _) =>
        {
            if (method.Name == "IsDummy")
                isDummyCalls++;
            return DispatchProxyStub.Default(method.ReturnType);
        });

        var source = new MemApiCombatFrameSnapshotSource(
            clientState: client, playerState: null!, objectTable: table, partyList: party, targetManager: null!,
            condition: condition, jobGauges: null!, countdown: countdown, duty: null!, actions: null!,
            combat: combat, target: null!, potions: null!, clock: null!, data: null!);

        source.SetIdleSampling(true);

        var entities = new EntitySnapshot[16];
        var partyMembers = new PartyMemberSnapshot[8];
        var statuses = new StatusSnapshot[16];
        var actions = new ActionStateSnapshot[1];
        var enemies = new EnemyListEntry[8];

        Assert.True(source.TryCopyEntities(entities, out var entityCount));
        Assert.True(source.TryCopyParty(partyMembers, out var partyCount));
        Assert.True(source.TryCopyStatuses(statuses, out var statusCount));
        Assert.True(source.TryCopyActionStates([new ActionSamplerEntry(new("a"), 1, 0, 0, false)], actions, out var actionCount));
        Assert.True(source.TryCopyEnemyList(enemies, out var enemyCount));

        Assert.Equal(0, entityCount);
        Assert.Equal(0, partyCount);
        Assert.Equal(0, statusCount);
        Assert.Equal(1, actionCount);
        Assert.Equal(Availability.Unavailable, actions[0].Availability);
        Assert.Equal(0, enemyCount);
        Assert.Equal(0, enumeratorCalls);
        Assert.Equal(0, partyLengthCalls);
        Assert.Equal(0, isDummyCalls);
    }

    [Fact]
    public void HotPathsProduceZeroGcCollectionsAcrossBurstIterations()
    {
        HotkeyFormatter.ClearCachesForTests();
        CardHeightCache.Clear();
        try
        {
            var chord = new HotkeyChord(VirtualKeys.VK_B, Control: true);
            var capture = new HotkeyCapture();
            var emptyKeys = new HashSet<int>();
            var diagnostics = new SchedulerDiagnostics(enabled: true);
            diagnostics.NoteFrame(1_000);
            var multiHit = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/com_share4a1"]);
            var shared = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/com_share"]);
            var spread = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/x6r9_loc01_t0a1"]);
            var tankBuster = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/tank_lockon"]);
            var cardKeys = new string[CardHeightCache.Capacity];
            for (var i = 0; i < cardKeys.Length; i++)
                cardKeys[i] = $"gc-card-{i}";

            for (var i = 0; i < WarmupIterations; i++)
            {
                _ = HotkeyFormatter.Format(chord);
                _ = HotkeyFormatter.Describe(chord);
                capture.Observe(emptyKeys);
                CardHeightCache.Remember(cardKeys[i % cardKeys.Length], 100f);
                _ = CardHeightCache.TryGet(cardKeys[i % cardKeys.Length], out _);
                diagnostics.RecordResolver("r1", ResolverOutcome.NoDecision);
                _ = OnlineDataCenter.ClassifyDamageVfx("vfx/lockon/eff/com_share2i.avfx"u8, multiHit, shared, spread, tankBuster);
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            var gen0Before = GC.CollectionCount(0);
            var gen1Before = GC.CollectionCount(1);
            var gen2Before = GC.CollectionCount(2);
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < MeasureIterations; i++)
            {
                _ = HotkeyFormatter.Format(chord);
                _ = HotkeyFormatter.Describe(chord);
                capture.Observe(emptyKeys);
                CardHeightCache.Remember(cardKeys[i % cardKeys.Length], 100f);
                _ = CardHeightCache.TryGet(cardKeys[i % cardKeys.Length], out _);
                diagnostics.RecordResolver("r1", ResolverOutcome.NoDecision);
                _ = OnlineDataCenter.ClassifyDamageVfx("vfx/lockon/eff/com_share2i.avfx"u8, multiHit, shared, spread, tankBuster);
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            var gen0Delta = GC.CollectionCount(0) - gen0Before;
            var gen1Delta = GC.CollectionCount(1) - gen1Before;
            var gen2Delta = GC.CollectionCount(2) - gen2Before;

            Assert.Equal(0, allocated);
            Assert.Equal(0, gen0Delta);
            Assert.Equal(0, gen1Delta);
            Assert.Equal(0, gen2Delta);
        }
        finally
        {
            CardHeightCache.Clear();
            HotkeyFormatter.ClearCachesForTests();
        }
    }

    [Fact]
    public void BoundedCachesStayWithinCapacityUnder1000DistinctKeys()
    {
        CardHeightCache.Clear();
        HotkeyFormatter.ClearCachesForTests();
        try
        {
            for (var i = 0; i < 1_000; i++)
            {
                CardHeightCache.Remember($"bounded-card-{i}", 100f + i);
                var chord = new HotkeyChord(0x100 + i, Control: (i & 1) != 0, Shift: (i & 2) != 0, Alt: (i & 4) != 0);
                _ = HotkeyFormatter.Format(chord);
                _ = HotkeyFormatter.Describe(chord);
            }

            Assert.InRange(CardHeightCache.Count, 1, CardHeightCache.Capacity);
            Assert.InRange(HotkeyFormatter.FormatCacheCount, 1, 256);
            Assert.InRange(HotkeyFormatter.DescribeCacheCount, 1, 256);
        }
        finally
        {
            CardHeightCache.Clear();
            HotkeyFormatter.ClearCachesForTests();
        }
    }

    [Fact]
    public void TimelineScriptLoadContextUnloadsCleanlyAfterCompileAndDispose()
    {
        using var temp = new TemporaryDirectory();
        var weakContext = CompileRunAndDisposeTimelineScript(temp.Path);

        CollectUntilUnloaded(weakContext);

        Assert.False(weakContext.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CompileRunAndDisposeTimelineScript(string tempRoot)
    {
        var scriptPath = Path.Combine(tempRoot, "PerfGateScript.cs");
        File.WriteAllText(scriptPath, ValidTimelineScriptSource);
        var source = new TimelineScriptSource("PerfGateScript.cs", scriptPath, ValidTimelineScriptSource);
        var result = TimelineScriptCompiler.CompileOrLoadFromCache([source], Path.Combine(tempRoot, ".cache"));
        Assert.True(result.Success, string.Join(" | ", result.Diagnostics));

        var compiled = result.Compiled!;
        var weakRef = compiled.CreateLoadContextWeakReference();
        Assert.True(weakRef.IsAlive);

        var schedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "Phase 1", null, [], [], [], [])]));
        var extraction = TimelineScriptPlanExtractor.Extract(compiled, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        var plan = extraction.Plan!;

        var interpreter = new TimelineInterpreter();
        var owner = PackageSessionKey.Create("perf-script");
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new TimelinePublication(owner, schedule, ["PerfGateScript.cs"], plan, compiled), owner));

        using (var host = new TimelineScriptHost(
            compiled,
            plan,
            schedule,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal)))
        {
            var frame = default(CombatFrame) with
            {
                Header = new CombatFrameHeader(1_000, 1, 1),
                Encounter = new EncounterSnapshot(true, 100, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
                Player = new PlayerSnapshot(1, JobId.Bard, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000)
            };
            interpreter.Tick(in frame, null, host);
            Assert.True(interpreter.Variables["gate_started"].Bool);
            Assert.Equal(1L, interpreter.Variables["frame_count"].Int64);
        }

        interpreter.Clear();
        return weakRef;
    }

    private static void CollectUntilUnloaded(WeakReference weakRef)
    {
        for (var i = 0; i < 12 && weakRef.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }

    [UnmanagedCallersOnly]
    private static unsafe CastInfo* PresentCastInfo(NativeCharacter* character) =>
        &((CharacterWithCast*)character)->Cast;

    private struct CharacterWithCast
    {
        public NativeCharacter Character;
        public CastInfo Cast;
    }

    private static IGameObject? CountSearchById(ref int counter)
    {
        counter++;
        return null;
    }

    private static IGameObject? CountPartyGameObject(ref int counter)
    {
        counter++;
        return null;
    }

    private static IEnumerator<IGameObject> CountAndReturnEnumerator(ref int counter, IGameObject[] objects)
    {
        counter++;
        return ((IEnumerable<IGameObject>)objects).GetEnumerator();
    }

    // 使用无 DispatchProxy 的轻量桩对象，保证零分配测量不受反射代理干扰。
    private sealed class TempConfigPluginInterface(string configDirectory) : MockPluginInterface(new MockUiBuilder(), configDirectory);

    private sealed class StubBmrPluginInterface : MockPluginInterface, IDalamudPluginInterface
    {
        private readonly IExposedPlugin[] _plugins = [new StubExposedPlugin()];
        private readonly StubCallGateSubscriber<bool> _movement = new(true);
        private readonly StubCallGateSubscriber<float> _timelineRaidwide = new(2.3f);
        private readonly StubCallGateSubscriber<float> _predictedRaidwide = new(1.4f);
        private readonly StubCallGateSubscriber<float> _timelineTankBuster = new(2.75f);
        private readonly StubCallGateSubscriber<float> _predictedTankBuster = new(1.75f);
        private readonly StubCallGateSubscriber<float> _maxCastTime = new(1.25f);
        private readonly StubCallGateSubscriber<bool> _forceCancelCast = new(false);
        private readonly StubCallGateSubscriber<bool> _forceCancelCastAi = new(false);
        private readonly StubCallGateSubscriber<int> _specialModeType = new(0);
        private readonly StubCallGateSubscriber<float> _specialModeIn = new(float.MaxValue);
        private readonly StubCallGateSubscriber<float> _timelineKnockback = new(float.MaxValue);
        private readonly StubCallGateSubscriber<float> _predictedKnockback = new(float.MaxValue);

        public StubBmrPluginInterface() : base(new MockUiBuilder()) { }

        public int InstalledPluginQueries { get; private set; }

        public new IEnumerable<IExposedPlugin> InstalledPlugins
        {
            get
            {
                InstalledPluginQueries++;
                return _plugins;
            }
        }

        public new event IDalamudPluginInterface.ActivePluginsChangedDelegate? ActivePluginsChanged;

        public void RaiseActivePluginsChanged() => ActivePluginsChanged?.Invoke(null!);

        public new ICallGateSubscriber<TRet> GetIpcSubscriber<TRet>(string name) => name switch
        {
            "BossMod.Movement.IsMoving" => (ICallGateSubscriber<TRet>)(object)_movement,
            "BossMod.Timeline.NextRaidwideIn" => (ICallGateSubscriber<TRet>)(object)_timelineRaidwide,
            "BossMod.Hints.NextRaidwideDamageIn" => (ICallGateSubscriber<TRet>)(object)_predictedRaidwide,
            "BossMod.Timeline.NextTankbusterIn" => (ICallGateSubscriber<TRet>)(object)_timelineTankBuster,
            "BossMod.Hints.NextTankbusterDamageIn" => (ICallGateSubscriber<TRet>)(object)_predictedTankBuster,
            "BossMod.Hints.MaxCastTime" => (ICallGateSubscriber<TRet>)(object)_maxCastTime,
            "BossMod.Hints.ForceCancelCastMechanic" => (ICallGateSubscriber<TRet>)(object)_forceCancelCast,
            "BossMod.Hints.ForceCancelCastMechanicAI" => (ICallGateSubscriber<TRet>)(object)_forceCancelCastAi,
            "BossMod.Hints.SpecialModeType" => (ICallGateSubscriber<TRet>)(object)_specialModeType,
            "BossMod.Hints.SpecialModeIn" => (ICallGateSubscriber<TRet>)(object)_specialModeIn,
            "BossMod.Timeline.NextKnockbackIn" => (ICallGateSubscriber<TRet>)(object)_timelineKnockback,
            "BossMod.Hints.NextKnockbackIn" => (ICallGateSubscriber<TRet>)(object)_predictedKnockback,
            _ => throw new InvalidOperationException($"Unexpected IPC channel: {name}")
        };
    }

    private sealed class StubExposedPlugin : IExposedPlugin
    {
        public string Name => "BossModReborn";
        public string InternalName => "BossModReborn";
        public bool IsLoaded => true;
        public bool IsOutdated => false;
        public bool IsTesting => false;
        public bool IsOrphaned => false;
        public bool IsDecommissioned => false;
        public bool IsBanned => false;
        public bool IsDev => false;
        public bool IsThirdParty => true;
        public Version Version => new(1, 0);
        public ILocalPluginManifest Manifest => null!;
        public bool HasMainUi => false;
        public bool HasConfigUi => false;
        public void OpenMainUi() { }
        public void OpenConfigUi() { }
    }

    private sealed class StubCallGateSubscriber<TRet>(TRet value) : ICallGateSubscriber<TRet>
    {
        public bool HasAction => false;
        public bool HasFunction => true;
        public void InvokeAction() { }
        public TRet InvokeFunc() => value;
        public void Subscribe(Action action) { }
        public void Unsubscribe(Action action) { }
    }

    private sealed class StubMemApiTarget : IMemApiTarget
    {
        public void SetTarget(IGameObject? target) { }
        public void ClearTarget() { }
        public bool TrySetHostileTarget(ulong objectId, uint dataId, ulong? expectedCurrentTargetId) => false;
        public bool TrySetMechanicTarget(ulong objectId, uint dataId, ulong? expectedCurrentTargetId) => false;
        public bool TryClearTarget(ulong objectId, uint dataId) => false;
        public bool CanAttackBattleNpc(IGameObject target) => false;
        public bool CanAttackPlayer(IGameObject target) => false;
        public bool CanAttackUnflaggedBattleNpc(ulong objectId, uint dataId) => false;
        public Vector3 FrontPosition(IBattleChara? target) => Vector3.Zero;
        public Vector3 BehindPosition(IBattleChara? target) => Vector3.Zero;
        public Vector3 SidePosition(IBattleChara? target) => Vector3.Zero;
        public Vector3 ClosestAttackPosition(IBattleChara? target) => Vector3.Zero;
        public Vector3 FlankPosition(IBattleChara? target) => Vector3.Zero;
        public List<IGameObject> FindByDataId(uint dataId) => [];
        public bool TryFindByName(string name, float range, out IGameObject? result) { result = null; return false; }
        public bool InStoryline(IBattleChara? target) => false;
        public bool CanUseActionOn(IGameObject? target, uint actionId) => false;
        public bool HasPositional(IBattleChara? target) => false;
        public uint ShieldPercent(IGameObject? obj) => 0;
        public float DistanceTo(IGameObject? source, IGameObject? target) => 0f;
        public float DistanceToPlayer(IGameObject? obj) => 0f;
        public bool InRange(IGameObject? obj, float rangeYalms) => false;
        public bool IsPlayer(IGameObject? obj) => false;
    }
}
