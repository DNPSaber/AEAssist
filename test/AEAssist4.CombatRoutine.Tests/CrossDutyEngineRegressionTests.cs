using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;
using MechanicsIComputeClock = AEAssist4.Mechanics.IComputeClock;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 跨副本 Layer 1/6 引擎、MemApiAction 与 T1345 脚本综合回归测试：
/// 覆盖死亡期脚本事件观测、迟入场/断帧补发 CastStarted 去重、24 人团本分散容量、
/// Voidzone RenderFlags==0 过滤、AutoHazardSensor 忽略 136 / 识别 93 分摊、
/// MechanicsUnplannedHitTracker 机制惩罚命中与安全击退豁免、MemApiAction 500ms 队列窗对齐及 T1345 脚本修复。
/// </summary>
public sealed class CrossDutyEngineRegressionTests
{
    private const ulong LocalPlayerId = 1000UL;
    private const ulong BossId = 9001UL;
    private const ulong HelperId = 9002UL;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private static IMemApiData CreateStubData(params (uint ActionId, ActionGeometryInfo Geom)[] geometries)
    {
        var map = new Dictionary<uint, ActionGeometryInfo>();
        foreach (var (actionId, geom) in geometries)
            map[actionId] = geom;

        return DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 } && args[0] is uint aid)
            {
                if (map.TryGetValue(aid, out var geom))
                {
                    args[1] = geom;
                    return true;
                }
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });
    }

    private static EncounterScriptLoadResult CompileDutyScript(string relativePath, out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_cross_engine_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([fullPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Script compile failed ({relativePath}): {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static void TryDeleteTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static PlayerSnapshot MakePlayer(Vector3 pos, bool isDead = false, bool inCombat = true, uint maxHp = 150_000u) =>
        new(LocalPlayerId, JobId.Samurai, 100, pos, 0f, isDead ? 0u : maxHp, maxHp, 10_000u, 10_000u,
            IsDead: isDead, InCombat: inCombat)
        {
            Role = JobRole.MeleeDps
        };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job = JobId.Machinist, JobRole role = JobRole.RangedDps) =>
        new(slot, id, job, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
        };

    private static EntitySnapshot MakeHostileEntity(
        ulong id,
        uint dataId,
        Vector3 pos,
        bool isBoss = true,
        bool isTargetable = true,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        Vector3? castLocation = null,
        float? castRotation = null,
        ulong? castTargetId = null,
        int? renderFlags = null) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 4f, 0f, false, isCasting,
            isCasting ? castActionId : null,
            isCasting ? castRemainingMs : null,
            isTargetable, true, false, true, 10_000_000u, 10_000_000u, 0u, 0u, LocalPlayerId)
        {
            IsBoss = isBoss,
            ObjectKind = EntityObjectKind.BattleNpc,
            CastLocation = castLocation,
            CastRotation = castRotation,
            CastTargetObjectId = castTargetId,
            RenderFlags = renderFlags
        };

    private sealed class ZeroComputeClock : MechanicsIComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class CastSpyModule : EncounterModule
    {
        private readonly CastSpyComponent _spy;

        public CastSpyModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 25f))
        {
            _spy = new CastSpyComponent(this);
            ActivatePersistentComponent(_spy);
        }

        public List<(ulong CasterId, ActorCastInfo Cast)> CastStarts => _spy.CastStarts;

        private sealed class CastSpyComponent : EncounterComponent
        {
            public List<(ulong CasterId, ActorCastInfo Cast)> CastStarts { get; } = [];

            public CastSpyComponent(EncounterModule module) : base(module) { }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
                CastStarts.Add((caster.EntityId, cast));
        }
    }

    private sealed class EmptyModule : EncounterModule
    {
        public EmptyModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 30f)) { }
    }

    // ── 1. 死亡期事件观测（EncounterPerceptionPipeline） ──

    [Fact]
    public void DeadPlayerStillAdvancesEncounterScriptObservationWithoutActuation()
    {
        var cacheDir = Path.Combine(Path.GetTempPath(), $"ae4_dead_obs_{Guid.NewGuid():N}");
        Directory.CreateDirectory(cacheDir);
        try
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.CustomDutiesDirectory = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties");

            using var host = new EncounterHost(config, computeClock: new ZeroComputeClock(), scriptCacheDirectoryOverride: cacheDir);
            Assert.True(host.PrewarmTerritoryForReplay(1345u, TimeSpan.FromSeconds(30)));

            var sensor = new AutoHazardSensor(CreateStubData());
            var pipeline = new EncounterPerceptionPipeline(config, host, sensor);
            var center = new Vector2(660f, -141f);
            var safePos = new Vector3(center.X, -15f, center.Y + 6f);
            var boss = MakeHostileEntity(BossId, 0x4C3Fu, new Vector3(center.X, -15f, center.Y));

            // Frame 1: alive in combat on Boss 2 floor -> baseline arena radius 20f.
            var frame1 = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, 1345u, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = 1345u },
                Player = MakePlayer(safePos, isDead: false, inCombat: true),
                Entities = new[] { boss },
                Events = new CombatEventBatch(984L, 1_000L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty)
            };
            var p1 = pipeline.EnsurePerceivedForFrame(in frame1);
            Assert.True(p1.IsFrameExecutable);
            Assert.Equal(20f, p1.Arena.Param1, precision: 2);

            // Frame 2: player dies in combat while MapEffect 0x0B=0x00020001 (bleed ring shrink) AND CastStarted 50400 fire.
            var castingBoss = boss with
            {
                IsCasting = true,
                CastActionId = 50400u,
                CastRemainingMs = 4_000L,
                CastLocation = new Vector3(center.X, -15f, center.Y),
                CastRotation = 0f
            };
            var frame2Dead = new CombatFrame
            {
                Header = new CombatFrameHeader(2_000L, 1345u, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = 1345u },
                Player = MakePlayer(safePos, isDead: true, inCombat: true),
                Entities = new[] { castingBoss },
                Events = new CombatEventBatch(1_984L, 2_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                {
                    new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 2_000L, 1, 1, AuxiliaryValue: 0x0Bu),
                    new(CombatEventKind.CastStarted, BossId, 50400u, 2_000L, 1, 2)
                })
            };
            var p2 = pipeline.EnsurePerceivedForFrame(in frame2Dead);
            // Movement/actuation must stay disabled while dead.
            Assert.False(p2.IsFrameExecutable);

            // Frame 3: player resurrects with NO MapEffect/CastStarted events on this frame.
            // Both the bleed ring arena shrink (15f) and the active 50400 rect hazard must survive immediately.
            var frame3Revived = new CombatFrame
            {
                Header = new CombatFrameHeader(3_000L, 1345u, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = 1345u },
                Player = MakePlayer(safePos, isDead: false, inCombat: true),
                Entities = new[] { castingBoss with { CastRemainingMs = 3_000L } },
                Events = new CombatEventBatch(2_984L, 3_000L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty)
            };
            var p3 = pipeline.EnsurePerceivedForFrame(in frame3Revived);
            Assert.True(p3.IsFrameExecutable);
            Assert.Equal(15f, p3.Arena.Param1, precision: 2);
            Assert.Contains(pipeline.Sink.Hazards.ToArray(), h => h.Kind == HazardKind.Rect);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    // ── 2. 迟入场/重置后补发 CastStarted 且与显式事件严格去重 ──

    [Fact]
    public void EncounterWorldTrackerSynthesizesLateJoinMidCastWithoutDuplicatingExplicitCastStarted()
    {
        var tracker = new EncounterWorldTracker();
        var module = new CastSpyModule();
        var castLoc = new Vector3(12f, 0f, -8f);
        var castingBoss = MakeHostileEntity(
            BossId, 0x460Fu, new Vector3(0f, 0f, 0f),
            isCasting: true, castActionId: 44370u, castRemainingMs: 3_500L,
            castLocation: castLoc, castRotation: 1.25f, castTargetId: LocalPlayerId) with
        {
            CastTotalMs = 5_000L
        };

        // 1) Late-join mid-cast with NO explicit CastStarted event -> must synthesize exactly once.
        var f1 = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1304u, 1UL),
            Player = MakePlayer(Vector3.Zero),
            Entities = new[] { castingBoss },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty)
        };
        tracker.ProcessFrame(in f1, module);
        var first = Assert.Single(module.CastStarts);
        Assert.Equal(BossId, first.CasterId);
        Assert.Equal(44370u, first.Cast.ActionId);
        Assert.True(first.Cast.HasLocation);
        Assert.Equal(new Vector2(12f, -8f), first.Cast.LocationXZ);
        Assert.Equal(1.25f, first.Cast.RotationRad, precision: 3);
        Assert.Equal(LocalPlayerId, first.Cast.TargetEntityId);
        Assert.InRange(first.Cast.EndSec - first.Cast.StartSec, 3.45f, 3.55f);

        // 2) Next frame still in the same cast -> must NOT re-synthesize.
        var f2 = f1 with
        {
            Header = new CombatFrameHeader(10_500L, 1304u, 1UL),
            Entities = new[] { castingBoss with { CastRemainingMs = 3_000L } }
        };
        tracker.ProcessFrame(in f2, module);
        Assert.Single(module.CastStarts);

        // 3) After Reset (zone-in / module switch), still mid-cast -> must synthesize again.
        tracker.Reset();
        var f3 = f2 with { Header = new CombatFrameHeader(11_000L, 1304u, 1UL) };
        tracker.ProcessFrame(in f3, module);
        Assert.Equal(2, module.CastStarts.Count);

        // 4) Same-frame explicit CastStarted + IsCasting=true -> must NOT duplicate.
        tracker.Reset();
        var f4ExplicitSameFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(20_000L, 1304u, 1UL),
            Player = MakePlayer(Vector3.Zero),
            Entities = new[] { castingBoss with { CastActionId = 44371u, CastRemainingMs = 4_000L } },
            Events = new CombatEventBatch(19_984L, 20_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                { new(CombatEventKind.CastStarted, BossId, 44371u, 20_000L, 1, 1) })
        };
        tracker.ProcessFrame(in f4ExplicitSameFrame, module);
        Assert.Equal(3, module.CastStarts.Count);

        // 5) Explicit CastStarted arrives 1 frame BEFORE EntitySnapshot.IsCasting flips true -> still no duplicate.
        var idleBoss = MakeHostileEntity(BossId, 0x460Fu, Vector3.Zero, isCasting: false);
        var f5LeadEvent = new CombatFrame
        {
            Header = new CombatFrameHeader(25_000L, 1304u, 1UL),
            Player = MakePlayer(Vector3.Zero),
            Entities = new[] { idleBoss },
            Events = new CombatEventBatch(24_984L, 25_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                { new(CombatEventKind.CastStarted, BossId, 44372u, 25_000L, 1, 2) })
        };
        tracker.ProcessFrame(in f5LeadEvent, module);
        Assert.Equal(4, module.CastStarts.Count);

        var f6SnapshotCatchesUp = new CombatFrame
        {
            Header = new CombatFrameHeader(25_050L, 1304u, 1UL),
            Player = MakePlayer(Vector3.Zero),
            Entities = new[] { castingBoss with { CastActionId = 44372u, CastRemainingMs = 3_950L } },
            Events = new CombatEventBatch(25_034L, 25_050L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty)
        };
        tracker.ProcessFrame(in f6SnapshotCatchesUp, module);
        Assert.Equal(4, module.CastStarts.Count);

        // 6) Sub-threshold CastRemainingSec (<= 0.05f) or same-frame CastFinished must NOT synthesize.
        tracker.Reset();
        var f7TinyRem = new CombatFrame
        {
            Header = new CombatFrameHeader(30_000L, 1304u, 1UL),
            Player = MakePlayer(Vector3.Zero),
            Entities = new[] { castingBoss with { CastActionId = 44373u, CastRemainingMs = 40L } },
            Events = new CombatEventBatch(29_984L, 30_000L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty)
        };
        tracker.ProcessFrame(in f7TinyRem, module);
        Assert.Equal(4, module.CastStarts.Count);

        var f8FinishedSameFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(31_000L, 1304u, 1UL),
            Player = MakePlayer(Vector3.Zero),
            Entities = new[] { castingBoss with { CastActionId = 44374u, CastRemainingMs = 1_500L } },
            Events = new CombatEventBatch(30_984L, 31_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                { new(CombatEventKind.CastFinished, BossId, 44374u, 31_000L, 1, 3) })
        };
        tracker.ProcessFrame(in f8FinishedSameFrame, module);
        Assert.Equal(4, module.CastStarts.Count);
    }

    // ── 3. 24 人大型团队任务分散组件容量 ──

    [Fact]
    public void SpreadFromCastAndIconSupportUpTo24AllianceRaidSpreads()
    {
        Assert.Equal(24, SpreadFromCastComponent.MaxSpreads);
        Assert.Equal(24, SpreadFromIconComponent.MaxSpreads);

        var actors = new EncounterActor[24];
        actors[0] = new EncounterActor
        {
            EntityId = LocalPlayerId,
            PositionYalms = Vector3.Zero,
            IsPlayer = true,
            PartySlot = 0
        };
        for (var i = 1; i < 24; i++)
        {
            actors[i] = new EncounterActor
            {
                EntityId = 20_000UL + (ulong)i,
                PositionYalms = new Vector3(i * 2f, 0f, 5f),
                IsPlayer = false
            };
        }

        var world = new EncounterWorldView
        {
            NowSec = 10f,
            Player = actors[0],
            PlayerSlot = 0,
            Actors = actors,
            Arena = ArenaBoundsSpec.Circle(Vector2.Zero, 40f)
        };

        // 3a. SpreadFromCastComponent with 24 simultaneous spreads.
        var moduleCast = new EmptyModule();
        var spreadCast = new SpreadFromCastComponent(moduleCast, 44400u, 5f);
        for (var i = 0; i < 24; i++)
        {
            var helper = new EncounterActor { EntityId = 50_000UL + (ulong)i };
            var cast = new ActorCastInfo { ActionId = 44400u, TargetEntityId = actors[i].EntityId, EndSec = 15f };
            spreadCast.OnCastStarted(in helper, in cast, 10f);
        }
        Assert.Equal(24, spreadCast.SpreadCount);
        var sinkCast = new EncounterMechanicSink();
        sinkCast.BeginFrame(10f);
        spreadCast.Emit(in world, sinkCast);
        Assert.Equal(23, sinkCast.Hazards.Length);
        Assert.NotNull(sinkCast.NextPersonalDamageInSec);

        // 3b. SpreadFromIconComponent with 18 and 24 simultaneous spreads.
        var moduleIcon = new EmptyModule();
        var spreadIcon = new SpreadFromIconComponent(moduleIcon, 466u, 5f, durationSec: 5f, clearActionId: 44381u);
        for (var i = 0; i < 18; i++)
            spreadIcon.OnEventIcon(in actors[i], 466u, actors[i].EntityId, 10f);
        Assert.Equal(18, spreadIcon.SpreadCount);
        for (var i = 18; i < 24; i++)
            spreadIcon.OnEventIcon(in actors[i], 466u, actors[i].EntityId, 10f);
        Assert.Equal(24, spreadIcon.SpreadCount);

        var sinkIcon = new EncounterMechanicSink();
        sinkIcon.BeginFrame(10f);
        spreadIcon.Emit(in world, sinkIcon);
        Assert.Equal(23, sinkIcon.Hazards.Length);
        Assert.NotNull(sinkIcon.NextPersonalDamageInSec);
    }

    // ── 4. Voidzone / VoidzoneComponent requireZeroRenderFlags 支持 ──

    [Fact]
    public void VoidzoneAndVoidzoneComponentRequireZeroRenderFlagsFiltersFadingActors()
    {
        const uint voidzoneDataId = 0x493Bu;
        const ulong vzEntityId = 70_001UL;
        var module = new EmptyModule();

        // 4a. Default backward compatibility (requireZeroRenderFlags: false) keeps non-zero RenderFlags active.
        var compatVoidzone = new Voidzone(module, 3f, entityDataId: voidzoneDataId);
        Assert.False(compatVoidzone.RequireZeroRenderFlags);
        var fadingActor = new EncounterActor
        {
            EntityId = vzEntityId,
            DataId = voidzoneDataId,
            PositionYalms = new Vector3(5f, 0f, -5f),
            RenderFlags = 256u
        };
        compatVoidzone.OnActorCreated(in fadingActor, 10f);
        Assert.Equal(1, compatVoidzone.ZoneCount);

        // 4b. VoidzoneComponent with requireZeroRenderFlags: true ignores non-zero creation and clears on transition.
        var strictComp = new VoidzoneComponent(module, 3f, entityDataId: voidzoneDataId, requireZeroRenderFlags: true);
        Assert.True(strictComp.RequireZeroRenderFlags);
        strictComp.OnActorCreated(in fadingActor, 10f);
        Assert.Equal(0, strictComp.ZoneCount);

        // Transition RenderFlags 256 -> 0 activates zone.
        var visibleActor = fadingActor with { RenderFlags = 0u };
        strictComp.OnActorRenderFlagsChanged(in visibleActor, 256u, 0u, 11f);
        Assert.Equal(1, strictComp.ZoneCount);

        var sink = new EncounterMechanicSink();
        sink.BeginFrame(11f);
        var worldVisible = new EncounterWorldView { NowSec = 11f, Actors = [visibleActor] };
        strictComp.Update(in worldVisible);
        strictComp.Emit(in worldVisible, sink);
        Assert.Equal(1, sink.Hazards.Length);

        // Transition RenderFlags 0 -> 256 clears zone immediately.
        strictComp.OnActorRenderFlagsChanged(in fadingActor, 0u, 256u, 12f);
        Assert.Equal(0, strictComp.ZoneCount);

        sink.BeginFrame(12f);
        var worldFading = new EncounterWorldView { NowSec = 12f, Actors = [fadingActor] };
        strictComp.Emit(in worldFading, sink);
        Assert.Equal(0, sink.Hazards.Length);

        // Update also prunes any tracked zone whose live actor snapshot now reports non-zero RenderFlags.
        strictComp.OnActorCreated(in visibleActor, 13f);
        Assert.Equal(1, strictComp.ZoneCount);
        strictComp.Update(in worldFading);
        Assert.Equal(0, strictComp.ZoneCount);
    }

    // ── 5. AutoHazardSensor 忽略 136u 头标并识别 93u 圆形分摊头标 ──

    [Fact]
    public void AutoHazardSensorIgnoresHeadmarker136AndRecognizesHeadmarker93AsCircleStack()
    {
        const ulong allyId = 2001UL;
        const ulong ally2Id = 2002UL;
        var data = CreateStubData((44224u, new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 30, TargetArea: false, OmenId: 0)));
        var sensor = new AutoHazardSensor(data);
        var player = MakePlayer(new Vector3(0f, 0f, 0f));
        var party = new[]
        {
            MakePartyMember(1, LocalPlayerId, Vector3.Zero, JobId.Samurai, JobRole.MeleeDps),
            MakePartyMember(2, allyId, new Vector3(4f, 0f, 0f)),
            MakePartyMember(3, ally2Id, new Vector3(-6f, 0f, 0f))
        };

        // 5a. Headmarker 136u (pass/clear VFX) on ally & self must produce 0 hazards.
        var frame136 = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1345u, 1UL),
            Player = player,
            Party = party,
            Entities = new[]
            {
                new EntitySnapshot(allyId, 0u, CombatEntityCategory.PartyMember, new Vector3(4f, 0f, 0f), 0.5f, 0f, false, false, null, null,
                    true, false, false, true, 120_000u, 120_000u, 0u, 0u, null),
                new EntitySnapshot(ally2Id, 0u, CombatEntityCategory.PartyMember, new Vector3(-6f, 0f, 0f), 0.5f, 0f, false, false, null, null,
                    true, false, false, true, 120_000u, 120_000u, 0u, 0u, null)
            },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, allyId, 136u, 10_000L, 1, 1, TargetObjectId: allyId),
                new(CombatEventKind.Headmarker, LocalPlayerId, 136u, 10_000L, 1, 2, TargetObjectId: LocalPlayerId)
            })
        };
        var dest = new HazardPrimitive[16];
        var meta = new HazardMetadata[16];
        var count136 = sensor.SenseHazards(in frame136, dest, meta, nowSec: 10f);
        Assert.Equal(0, count136);

        // 5b. Headmarker 93u (0x005D) must produce 0 avoid hazards AND suppress non-Omen target-centered stack cast on that carrier.
        var onlineAoe = new HashSet<uint> { 44224u };
        var castingOnStackCarrier = MakeHostileEntity(
            BossId, 0x48F8u, new Vector3(0f, 0f, -10f),
            isCasting: true, castActionId: 44224u, castRemainingMs: 4_000L,
            castTargetId: allyId);
        var frame93 = frame136 with
        {
            Header = new CombatFrameHeader(11_000L, 1304u, 1UL),
            Entities = new[]
            {
                castingOnStackCarrier,
                new EntitySnapshot(allyId, 0u, CombatEntityCategory.PartyMember, new Vector3(4f, 0f, 0f), 0.5f, 0f, false, false, null, null,
                    true, false, false, true, 120_000u, 120_000u, 0u, 0u, null),
                new EntitySnapshot(ally2Id, 0u, CombatEntityCategory.PartyMember, new Vector3(-6f, 0f, 0f), 0.5f, 0f, false, false, null, null,
                    true, false, false, true, 120_000u, 120_000u, 0u, 0u, null)
            },
            Events = new CombatEventBatch(10_984L, 11_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                { new(CombatEventKind.Headmarker, allyId, 93u, 11_000L, 1, 3, TargetObjectId: allyId) })
        };
        var count93 = sensor.SenseHazards(in frame93, dest, meta, nowSec: 11f, onlineAoeActions: onlineAoe);
        Assert.Equal(0, count93);

        // Sanity check: the exact same cast on a non-stack-carrier ally still produces a hazard (proving 93u specifically suppressed allyId).
        var castingOnOtherAlly = castingOnStackCarrier with { CastTargetObjectId = ally2Id };
        var frameOther = frame93 with
        {
            Header = new CombatFrameHeader(11_200L, 1304u, 1UL),
            Entities = new[]
            {
                castingOnOtherAlly,
                new EntitySnapshot(allyId, 0u, CombatEntityCategory.PartyMember, new Vector3(4f, 0f, 0f), 0.5f, 0f, false, false, null, null,
                    true, false, false, true, 120_000u, 120_000u, 0u, 0u, null),
                new EntitySnapshot(ally2Id, 0u, CombatEntityCategory.PartyMember, new Vector3(-6f, 0f, 0f), 0.5f, 0f, false, false, null, null,
                    true, false, false, true, 120_000u, 120_000u, 0u, 0u, null)
            },
            Events = new CombatEventBatch(11_184L, 11_200L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty)
        };
        var countOther = sensor.SenseHazards(in frameOther, dest, meta, nowSec: 11.2f, onlineAoeActions: onlineAoe);
        Assert.Equal(1, countOther);
    }

    // ── 6. MechanicsUnplannedHitTracker 惩罚命中记录 & 安全击退豁免 ──

    [Fact]
    public void UnplannedHitTrackerCatchesUntargetableAndHighDamagePunishHitsWhileIgnoringBasicAutoAttack()
    {
        var data = CreateStubData(
            (43328u, new ActionGeometryInfo(CastType: 1, EffectRange: 0, XAxisModifier: 0, Range: 25, TargetArea: false, OmenId: 0)),
            (48895u, new ActionGeometryInfo(CastType: 1, EffectRange: 0, XAxisModifier: 0, Range: 100, TargetArea: false, OmenId: 0)));
        var tracker = new MechanicsUnplannedHitTracker(data);
        var player = MakePlayer(Vector3.Zero, maxHp: 150_000u);
        var ctx = new UnplannedHitContext
        {
            NowSec = 10f,
            PlayerThoughtSafe = true,
            SolverTier = SolveTier.L0Stay,
            ControlMovement = true,
            Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f)
        };

        // 1) Targetable boss moderate hit -> ignored as basic auto-attack.
        var targetableBoss = MakeHostileEntity(BossId, 0x4C2Cu, new Vector3(0f, 0f, -5f), isTargetable: true);
        var fAuto = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1345u, 1UL),
            Player = player,
            Entities = new[] { targetableBoss },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                { new(CombatEventKind.ActionEffect, BossId, 43328u, 10_000L, 1, 1, TargetObjectId: LocalPlayerId, AuxiliaryValue: 25_000u) })
        };
        tracker.ObserveFrame(in fAuto, in ctx);
        Assert.Equal(0, tracker.TotalHitCount);

        // 2) Untargetable helper punish hit (48895-like) -> must be recorded even with CastType=1, OmenId=0.
        var untargetableHelper = MakeHostileEntity(HelperId, 9020u, new Vector3(0f, 0f, -10f), isBoss: false, isTargetable: false);
        var fHelperPunish = new CombatFrame
        {
            Header = new CombatFrameHeader(11_000L, 1345u, 1UL),
            Player = player,
            Entities = new[] { untargetableHelper },
            Events = new CombatEventBatch(10_984L, 11_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                { new(CombatEventKind.ActionEffect, HelperId, 48895u, 11_000L, 1, 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 30_000u) })
        };
        tracker.ObserveFrame(in fHelperPunish, ctx with { NowSec = 11f });
        Assert.Equal(1, tracker.TotalHitCount);

        // 3) High-damage punish hit (>= 50% MaxHp) even after helper despawned -> must be recorded.
        var fHighDmg = new CombatFrame
        {
            Header = new CombatFrameHeader(12_000L, 1345u, 1UL),
            Player = player,
            Entities = ReadOnlyMemory<EntitySnapshot>.Empty,
            Events = new CombatEventBatch(11_984L, 12_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                { new(CombatEventKind.ActionEffect, HelperId, 48895u, 12_000L, 1, 3, TargetObjectId: LocalPlayerId, AuxiliaryValue: 93_532u) })
        };
        tracker.ObserveFrame(in fHighDmg, ctx with { NowSec = 12f });
        Assert.Equal(2, tracker.TotalHitCount);
    }

    [Fact]
    public void UnplannedHitTrackerExemptsSafeTrackedKnockbackAndCatchesUnsafeKnockback()
    {
        var tracker = new MechanicsUnplannedHitTracker();
        var center = new Vector2(660f, -141f);
        var arena = ArenaBounds.CreateCircle(center, 15f);
        var kbSpec = new KinematicsSpec
        {
            Kind = KinematicsKind.Knockback,
            OriginXZ = center,
            DistanceYalms = 8f,
            StartSec = 25f,
            EndSec = 29.8f,
            IsRadial = true,
            ImmuneCanNegate = true,
            TargetPartyMask = PartyBitMask.All8
        };
        var kbPreImage = kbSpec.ToKnockbackPreImage().ToHazardPrimitive(in arena, id: 0x4B42_0000u);
        var kbMeta = new HazardMetadata(0u, kbPreImage.Id, HazardSourceKind.Declarative);

        // 1) Player stands at 2y from center (pushed 8y -> lands at 10y < 15y -> safe sdf > 0) -> exempted.
        var safePos = new Vector3(center.X + 2f, 0f, center.Y);
        var fSafeHit = new CombatFrame
        {
            Header = new CombatFrameHeader(29_300L, 1345u, 1UL),
            Player = MakePlayer(safePos),
            Events = new CombatEventBatch(29_284L, 29_300L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                { new(CombatEventKind.ActionEffect, BossId, 48878u, 29_300L, 1, 1, TargetObjectId: LocalPlayerId, AuxiliaryValue: 41_900u) })
        };
        var ctxSafe = new UnplannedHitContext
        {
            NowSec = 29.3f,
            PlayerThoughtSafe = true,
            SolverTier = SolveTier.L0Stay,
            ControlMovement = true,
            Arena = arena,
            ActiveHazards = [kbPreImage],
            ActiveHazardMeta = [kbMeta],
            EngineOwnedActionIds = [48878u]
        };
        Assert.True(kbPreImage.SignedDistanceAt(new Vector2(safePos.X, safePos.Z), 29.3f) > 0f);
        tracker.ObserveFrame(in fSafeHit, in ctxSafe);
        Assert.Equal(0, tracker.TotalHitCount);

        // 2) Delayed hit arriving 0.25s after KnockbackPreImage cleared (still within 1s grace) -> exempted.
        var fDelayedHit = fSafeHit with
        {
            Header = new CombatFrameHeader(30_050L, 1345u, 1UL),
            Events = new CombatEventBatch(30_034L, 30_050L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                { new(CombatEventKind.ActionEffect, BossId, 48878u, 30_050L, 1, 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 41_900u) })
        };
        var ctxAfterClear = ctxSafe with
        {
            NowSec = 30.05f,
            ActiveHazards = ReadOnlySpan<HazardPrimitive>.Empty,
            ActiveHazardMeta = ReadOnlySpan<HazardMetadata>.Empty
        };
        tracker.ObserveFrame(in fDelayedHit, in ctxAfterClear);
        Assert.Equal(0, tracker.TotalHitCount);

        // 3) Player stands at 11y from center (pushed 8y -> lands at 19y > 15y -> unsafe sdf < 0) -> must be recorded!
        tracker.Reset();
        var unsafePos = new Vector3(center.X + 11f, 0f, center.Y);
        var fUnsafeHit = new CombatFrame
        {
            Header = new CombatFrameHeader(29_300L, 1345u, 1UL),
            Player = MakePlayer(unsafePos),
            Events = new CombatEventBatch(29_284L, 29_300L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                { new(CombatEventKind.ActionEffect, BossId, 48878u, 29_300L, 1, 3, TargetObjectId: LocalPlayerId, AuxiliaryValue: 41_900u) })
        };
        Assert.True(kbPreImage.SignedDistanceAt(new Vector2(unsafePos.X, unsafePos.Z), 29.3f) < 0f);
        tracker.ObserveFrame(in fUnsafeHit, in ctxSafe);
        Assert.Equal(1, tracker.TotalHitCount);
    }

    // ── 7. MemApiAction 500ms 队列窗对齐 ──

    [Fact]
    public void MemApiActionGcdQueueLeadMatchesCombatSchedulerActionQueueWindow()
    {
        Assert.Equal(500f, MemApiAction.GcdQueueLeadMs);
        Assert.Equal(CombatScheduler.ActionQueueWindowMs, MemApiAction.GcdQueueLeadMs);
    }

    // ── 8. T1345 脚本修复（Boss 1 48899 / MotionTracker / Boss 3 50314 / StringUp） ──

    [Fact]
    public void D13theClyteumScriptFixesMotionTrackerSpread48899AndBoss3Headmarkers()
    {
        using var loaded = CompileDutyScript("data/packs/_official/duties/scripts/d13the_clyteum/D13theClyteumEncounterScript.cs", out var cache);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            // ── Boss 1: Eye of the Scorpion (0x4C2C) ──
            var b1Center = new Vector3(-615f, 0f, 575f);
            var allyId = 2001UL;
            var scannerId = 8001UL;
            var b1Boss = MakeHostileEntity(BossId, 0x4C2Cu, b1Center);
            var b1Ally = new EntitySnapshot(allyId, 0u, CombatEntityCategory.PartyMember, new Vector3(-608f, 0f, 575f), 0.5f, 0f, false, false, null, null,
                true, false, false, true, 120_000u, 120_000u, 0u, 0u, null);
            var scannerInactive = MakeHostileEntity(scannerId, 0x4C2Du, b1Center, isBoss: false, isTargetable: false, renderFlags: 16384);
            var scannerActive = scannerInactive with { RenderFlags = 0 };

            // Frame 1: seed scanner inactive + register owned headmarkers + start 48899 cast on ally.
            var f1 = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, 1345u, 1UL),
                Player = MakePlayer(b1Center),
                Entities = new[] { b1Boss, b1Ally, scannerInactive },
                Events = new CombatEventBatch(984L, 1_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                    { new(CombatEventKind.CastStarted, BossId, 48899u, 1_000L, 1, 1, TargetObjectId: allyId) })
            };
            var mod1 = script.SyncActiveBoss(in f1);
            var w1 = tracker.ProcessFrame(in f1, mod1);
            sink.BeginFrame(w1.NowSec);
            script.Update(in w1);
            script.Emit(in w1, sink);

            // Verify 48899 radius = 6f (+ 0.5f player hitbox = 6.5f) and owned headmarkers 139u & 136u.
            Assert.Contains(139u, sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Contains(136u, sink.EngineOwnedHeadmarkerIds.ToArray());
            var spreadHz = Assert.Single(sink.Hazards.ToArray(), h => h.Kind == HazardKind.Circle);
            Assert.Equal(6.5f, spreadHz.Param1, precision: 2);

            // Frame 2: scanner RenderFlags -> 0u and StatusApplied 5191u -> Pyretic active.
            var f2 = new CombatFrame
            {
                Header = new CombatFrameHeader(2_000L, 1345u, 1UL),
                Player = MakePlayer(b1Center),
                Entities = new[] { b1Boss, b1Ally, scannerActive },
                Statuses = new[] { new StatusSnapshot(LocalPlayerId, 5191u, BossId, 4_000L, 0) },
                Events = new CombatEventBatch(1_984L, 2_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                    { new(CombatEventKind.StatusApplied, BossId, 5191u, 2_000L, 1, 2, TargetObjectId: LocalPlayerId) })
            };
            var w2 = tracker.ProcessFrame(in f2, script.SyncActiveBoss(in f2));
            sink.BeginFrame(w2.NowSec);
            script.Update(in w2);
            script.Emit(in w2, sink);
            Assert.Equal(WorldSpecialMode.Pyretic, sink.ImminentSpecialMode);

            // Frame 3: StatusRemoved 5191u fires while scanner RenderFlags is STILL 0u -> Pyretic MUST stop immediately!
            var f3 = new CombatFrame
            {
                Header = new CombatFrameHeader(3_000L, 1345u, 1UL),
                Player = MakePlayer(b1Center),
                Entities = new[] { b1Boss, b1Ally, scannerActive },
                Statuses = ReadOnlyMemory<StatusSnapshot>.Empty,
                Events = new CombatEventBatch(2_984L, 3_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                    { new(CombatEventKind.StatusRemoved, BossId, 5191u, 3_000L, 1, 3, TargetObjectId: LocalPlayerId) })
            };
            var w3 = tracker.ProcessFrame(in f3, script.SyncActiveBoss(in f3));
            sink.BeginFrame(w3.NowSec);
            script.Update(in w3);
            script.Emit(in w3, sink);
            Assert.NotEqual(WorldSpecialMode.Pyretic, sink.ImminentSpecialMode);

            // Frame 4: subsequent frame still with RenderFlags==0u -> Pyretic stays cleared (no 1.23s stale tail).
            var f4 = f3 with
            {
                Header = new CombatFrameHeader(3_500L, 1345u, 1UL),
                Events = new CombatEventBatch(3_484L, 3_500L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty)
            };
            var w4 = tracker.ProcessFrame(in f4, script.SyncActiveBoss(in f4));
            sink.BeginFrame(w4.NowSec);
            script.Update(in w4);
            script.Emit(in w4, sink);
            Assert.NotEqual(WorldSpecialMode.Pyretic, sink.ImminentSpecialMode);

            // ── Boss 3: Malphas (0x4C28) ──
            tracker.Reset();
            var b3Center = new Vector3(760f, 0f, -803f);
            var b3Boss = MakeHostileEntity(BossId + 100UL, 0x4C28u, b3Center);
            var fB3 = new CombatFrame
            {
                Header = new CombatFrameHeader(50_000L, 1345u, 1UL),
                Player = MakePlayer(b3Center),
                Entities = new[] { b3Boss },
                Events = new CombatEventBatch(49_984L, 50_000L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty)
            };
            var wB3 = tracker.ProcessFrame(in fB3, script.SyncActiveBoss(in fB3));
            sink.BeginFrame(wB3.NowSec);
            script.Update(in wB3);
            script.Emit(in wB3, sink);

            var b3OwnedHeadmarkers = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(344u, b3OwnedHeadmarkers);
            Assert.Contains(706u, b3OwnedHeadmarkers);
            Assert.Contains(136u, b3OwnedHeadmarkers);
            Assert.Contains(48931u, sink.EngineOwnedActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(cache);
        }
    }
}
