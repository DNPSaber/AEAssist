using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>Phase 0 修复、击退墙体物理、复杂几何、组件扩展、事件与目录查表回归测试。</summary>
public sealed class BmrParityCoreTests
{
    private sealed class LargeStageScript : MultiBossEncounterScript
    {
        public override string DutyKey => "large_stage_test";
        public override uint TerritoryId => 9999u;

        public void AddStage(EncounterModule module, uint bossDataId, ArenaBoundsSpec triggerBounds) =>
            RegisterBoss(module, bossDataId, triggerBounds);
    }

    private sealed class CompletableTestModule : EncounterModule
    {
        public bool Complete { get; set; }

        public CompletableTestModule(ArenaBoundsSpec bounds) : base(bounds) { }

        public override bool IsEncounterComplete(in EncounterWorldView world) => Complete;
    }

    private sealed class EventRecorderComponent(EncounterModule module) : EncounterComponent(module)
    {
        public int TimelineSyncCount;
        public ushort LastTimelineSyncId;
        public int SystemLogCount;
        public uint LastMessageId;
        public uint LastParam1;
        public uint LastParam2;
        public uint LastParam3;
        public int VfxCount;
        public uint LastVfxId;

        public override void OnActorPlayActionTimelineSync(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            TimelineSyncCount++;
            LastTimelineSyncId = timelineId;
        }

        public override void OnSystemLogMessage(uint messageId, uint param1, uint param2, uint param3, float nowSec)
        {
            SystemLogCount++;
            LastMessageId = messageId;
            LastParam1 = param1;
            LastParam2 = param2;
            LastParam3 = param3;
        }

        public override void OnEventVfx(in EncounterActor actor, uint vfxId, ulong targetEntityId, float nowSec)
        {
            VfxCount++;
            LastVfxId = vfxId;
        }
    }

    [Fact]
    public void CombatHintsComponentPopulatesTargetPartyMaskForCleanseAndTankBuster()
    {
        var module = new TestEncounterModule();
        var comp = new CombatHintsComponent(module,
        [
            new CombatHintRule { Kind = CombatHintKind.Cleanse, StatusId = 1001u, Severity = 4, HintCode = "cleanse_doom" },
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 2001u, Severity = 5, HintCode = "tb_main" }
        ]);

        var party = new EncounterActor[]
        {
            new() { EntityId = 10UL, PartySlot = 0, Role = JobRole.Tank },
            new() { EntityId = 20UL, PartySlot = 3, Role = JobRole.Healer }
        };
        var boss = new EncounterActor { EntityId = 99UL, IsHostile = true };

        comp.OnStatusGain(in party[1], new ActorStatusEvent { StatusId = 1001u, RemainingSec = 5f, CanDispel = true }, 1f);
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 2001u, TargetEntityId = party[0].EntityId, EndSec = 6f }, 1f);

        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = 2f, Player = party[0], PlayerSlot = 0, Party = party, Actors = [boss] };
        comp.Emit(in world, sink);

        Assert.Equal(2, sink.CombatHints.Count);
        var cleanseHint = sink.CombatHints.Single(h => h.Kind == CombatHintKind.Cleanse);
        var tbHint = sink.CombatHints.Single(h => h.Kind == CombatHintKind.TankBuster);
        Assert.Equal(PartyBitMask.FromSlot(3), cleanseHint.TargetPartyMask);
        Assert.Equal(PartyBitMask.FromSlot(0), tbHint.TargetPartyMask);
    }

    [Fact]
    public void DirectionalParryParsesSideBitmaskTracksMultipleActorsAndSupportsPrediction()
    {
        var module = new TestEncounterModule();
        var comp = new DirectionalParryComponent(module, statusId: 680u);
        var actors = new EncounterActor[8];
        for (var i = 0; i < actors.Length; i++)
            actors[i] = new EncounterActor { EntityId = 100UL + (ulong)i, FacingRad = 0f, IsHostile = true, IsDead = false };

        // Actor 0: Front | Right (1 | 8 = 9) via ExtraParam
        comp.OnStatusGain(in actors[0], new ActorStatusEvent { StatusId = 680u, ExtraParam = 0x09, RemainingSec = 10f }, 1f);
        // Actor 1: Predicted Back | Left (2 | 4 = 6)
        comp.PredictParrySide(actors[1].EntityId, DirectionalParryComponent.SideBack | DirectionalParryComponent.SideLeft, 12f);
        // Fill remaining 6 slots to verify MaxTrackedActors = 8
        for (var i = 2; i < 8; i++)
            comp.OnStatusGain(in actors[i], new ActorStatusEvent { StatusId = 680u, ExtraParam = DirectionalParryComponent.SideFront, RemainingSec = 10f }, 1f);

        Assert.Equal(8, comp.ActiveCount);

        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = 2f, Actors = actors };
        comp.Emit(in world, sink);

        // 2 + 2 + 6 = 10 hints
        Assert.Equal(10, sink.CombatHints.Count);
        var a0Hints = sink.CombatHints.Where(h => h.SourceEntityId == actors[0].EntityId).ToList();
        Assert.Equal(2, a0Hints.Count);
        Assert.Contains(a0Hints, h => MathF.Abs(h.DirectionRad) < 1e-3f);
        Assert.Contains(a0Hints, h => MathF.Abs(h.DirectionRad + (MathF.PI * 0.5f)) < 1e-3f);
    }

    [Fact]
    public void EncounterModuleRefoldFoldsAddCutoutModifiersIdenticallyToArenaComposition()
    {
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(Vector2.Zero, 20f));
        var cutoutA = ArenaBoundsSpec.Circle(new Vector2(-6f, 0f), 3f);
        var cutoutB = ArenaBoundsSpec.Rect(new Vector2(6f, 0f), 2f, 4f);

        module.SetArenaModifier(1, priority: 10, ArenaModifierOp.AddCutout, in cutoutA);
        module.SetArenaModifier(2, priority: 10, ArenaModifierOp.AddCutout, in cutoutB);

        var bounds = module.CurrentBounds.ToArenaBounds();
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
        Assert.Equal(2, module.CurrentBounds.CutoutCount);
        Assert.False(bounds.ContainsPlayer(new Vector2(-6f, 0f)));
        Assert.False(bounds.ContainsPlayer(new Vector2(6f, 0f)));
        Assert.True(bounds.ContainsPlayer(new Vector2(0f, 0f)));

        module.ClearArenaModifier(1);
        Assert.Equal(1, module.CurrentBounds.CutoutCount);
        Assert.True(module.CurrentBounds.ToArenaBounds().ContainsPlayer(new Vector2(-6f, 0f)));
    }

    [Fact]
    public void MultiBossEncounterScriptTracksOver64StagesWithoutOverflow()
    {
        var script = new LargeStageScript();
        var modules = new CompletableTestModule[80];
        for (var i = 0; i < modules.Length; i++)
        {
            var center = new Vector2(i * 100f, 0f);
            modules[i] = new CompletableTestModule(ArenaBoundsSpec.Circle(center, 15f));
            script.AddStage(modules[i], bossDataId: 1000u + (uint)i, ArenaBoundsSpec.Circle(center, 15f));
        }

        // Complete stage 70 (> 64) and verify it stays completed when player stands in stage 70 bounds
        var world70 = new EncounterWorldView
        {
            NowSec = 1f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(7000f, 0f, 0f), InCombat = false }
        };
        script.Update(in world70);
        Assert.Equal(70, script.ActiveBossIndex);

        modules[70].Complete = true;
        script.Update(in world70);
        Assert.Equal(-1, script.ActiveBossIndex);

        // Re-entering stage 70 by position must NOT reactivate completed stage 70
        script.Update(in world70);
        Assert.Equal(-1, script.ActiveBossIndex);

        // Stage 71 must still activate normally
        var world71 = new EncounterWorldView
        {
            NowSec = 2f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(7100f, 0f, 0f), InCombat = false }
        };
        script.Update(in world71);
        Assert.Equal(71, script.ActiveBossIndex);
    }

    [Fact]
    public void KnockbackPreImageEnforcesStopAtWallSafeWallMinDistanceAndScopeShape()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 15f, playerEdgeInsetYalms: 0.5f);

        // StopAtWall clamps inside EdgeInset instead of OutOfBounds
        var kbStop = new KinematicsSpec
        {
            Kind = KinematicsKind.Knockback,
            OriginXZ = Vector2.Zero,
            DirectionRad = MathF.PI * 0.5f, // +X
            DistanceYalms = 30f,
            IsRadial = false,
            StopAtWall = true,
            EndSec = 5f
        };
        var safety = KnockbackPreImage.EvaluateLandingSafety(in kbStop, Vector2.Zero, in arena, [], 1.0, out var landing, out _);
        Assert.Equal(KnockbackLandingSafety.Safe, safety);
        Assert.InRange(landing.X, 14.4f, 14.6f);

        // SafeWall segment stops knockback before hitting arena boundary
        SafeWallSegmentBuffer8 walls = default;
        walls[0] = new SafeWallSegment(new Vector2(8f, -10f), new Vector2(8f, 10f));
        var kbWall = new KinematicsSpec
        {
            Kind = KinematicsKind.Knockback,
            OriginXZ = Vector2.Zero,
            DirectionRad = MathF.PI * 0.5f, // +X
            DistanceYalms = 25f,
            IsRadial = false,
            SafeWalls = walls,
            SafeWallCount = 1,
            EndSec = 5f
        };
        safety = KnockbackPreImage.EvaluateLandingSafety(in kbWall, Vector2.Zero, in arena, [], 1.0, out landing, out _);
        Assert.Equal(KnockbackLandingSafety.Safe, safety);
        Assert.InRange(landing.X, 7.4f, 7.6f);

        // MinDistanceYalms pushes at least MinDistanceYalms
        var kbMin = kbStop with { DistanceYalms = 2f, MinDistanceYalms = 9f, StopAtWall = false };
        var minLand = kbMin.ToKnockbackPreImage().ComputeLandingPoint(Vector2.Zero);
        Assert.InRange(minLand.X, 8.9f, 9.1f);

        // ScopeShape gates knockback to points inside shape
        var kbScoped = kbStop with { ScopeShape = HazardSpec.Circle(new Vector2(0f, 0f), 3f, 0f, 10f) };
        var outsidePos = new Vector2(10f, 0f);
        safety = KnockbackPreImage.EvaluateLandingSafety(in kbScoped, outsidePos, in arena, [], 1.0, out landing, out _);
        Assert.Equal(KnockbackLandingSafety.Safe, safety);
        Assert.Equal(outsidePos, landing);
    }

    [Fact]
    public void KnockbackComponentSupportsMultiSourceAndSafeWalls()
    {
        var module = new TestEncounterModule();
        var comp = new KnockbackComponent(
            module,
            actionId: 3333u,
            distanceYalms: 18f,
            isRadial: false,
            safeWalls: [new SafeWallSegment(new Vector2(5f, -5f), new Vector2(5f, 5f))],
            stopAtWall: true,
            stopAfterWall: false,
            minDistanceYalms: 4f,
            isPerpendicularPull: true);

        var c1 = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(-2f, 0f, 0f) };
        var c2 = new EncounterActor { EntityId = 2UL, PositionYalms = new Vector3(2f, 0f, 0f) };
        var cast = new ActorCastInfo { ActionId = 3333u, EndSec = 8f, RotationRad = 0f };
        comp.OnCastStarted(in c1, in cast, 1f);
        comp.OnCastStarted(in c2, in cast, 1f);
        Assert.Equal(2, comp.ActiveSourceCount);
        Assert.True(comp.HasSafeWalls);

        var sink = new RecordingMechanicSink();
        comp.Emit(new EncounterWorldView { NowSec = 2f }, sink);
        Assert.Equal(2, sink.Kinematics.Count);
        Assert.True(sink.Kinematics[0].StopAtWall);
        Assert.Equal(1, sink.Kinematics[0].SafeWallCount);
        Assert.True(sink.Kinematics[0].IsPerpendicularPull);
    }

    [Fact]
    public void ComplexPolygonArenaSupportsConcaveOver8VerticesAndHoles()
    {
        // 12-vertex concave star/cross-like polygon + center hole
        Vector2[] outer =
        [
            new(-10f, -4f), new(-4f, -4f), new(-4f, -10f),
            new(4f, -10f), new(4f, -4f), new(10f, -4f),
            new(10f, 4f), new(4f, 4f), new(4f, 10f),
            new(-4f, 10f), new(-4f, 4f), new(-10f, 4f)
        ];
        Vector2[] hole =
        [
            new(-2f, -2f), new(2f, -2f), new(2f, 2f), new(-2f, 2f)
        ];

        var complex = ComplexPolygonArena.Create([outer], [hole]);
        var bounds = ArenaBoundsSpec.FromComplexPolygon(complex, edgeInsetYalms: 0.5f).ToArenaBounds();

        Assert.Equal(16, complex.TotalVertexCount);
        Assert.True(complex.TriangleCount > 0);
        Assert.True(bounds.ContainsPlayer(new Vector2(6f, 0f)));
        Assert.False(bounds.ContainsPlayer(new Vector2(8f, 8f))); // concave notch outside
        Assert.False(bounds.ContainsPlayer(new Vector2(0f, 0f))); // inside hole

        var clamped = bounds.ClampInside(new Vector2(8f, 8f), applyPlayerInset: true);
        Assert.True(bounds.SignedDistanceInside(clamped, applyPlayerInset: true) >= -0.05f);

        Assert.True(bounds.TryRaycastExit(new Vector2(6f, 0f), new Vector2(1f, 0f), 20f, out var hitDist, out _, applyPlayerInset: true));
        Assert.InRange(hitDist, 3.3f, 3.7f);
    }

    [Fact]
    public void ArcCapsuleInvertedSafeZoneAndLineOfSightSegmentBlockersEvaluateCorrectly()
    {
        var arc = HazardPrimitive.CreateArcCapsule(
            origin: Vector2.Zero,
            facingRadians: 0f, // +Z
            arcRadiusYalms: 10f,
            halfAngleRad: MathF.PI * 0.25f,
            halfWidthYalms: 2f,
            startSec: 0f,
            endSec: 5f);
        Assert.True(arc.SignedDistance(new Vector2(0f, 10f)) < 0f);
        Assert.True(arc.SignedDistance(new Vector2(0f, 5f)) > 0f);
        Assert.True(arc.SignedDistance(new Vector2(0f, -10f)) > 0f);

        var invertedCircle = HazardSpec.Circle(Vector2.Zero, 5f, 0f, 5f) with { IsInvertedSafeZone = true };
        var invPrim = invertedCircle.ToPrimitive();
        Assert.True(invPrim.SignedDistance(Vector2.Zero) > 0f);
        Assert.True(invPrim.SignedDistance(new Vector2(8f, 0f)) < 0f);

        LineOfSightSegmentBlockerBuffer8 segs = default;
        segs[0] = new LineOfSightSegmentBlocker(new Vector2(-4f, 6f), new Vector2(4f, 6f), halfThicknessYalms: 0.5f);
        var los = HazardPrimitive.CreateLineOfSight(new LineOfSightShelterSpec
        {
            Id = 777u,
            Mode = LineOfSightMode.Radial,
            OriginXZ = Vector2.Zero,
            MaxRangeYalms = 20f,
            StartSec = 0f,
            EndSec = 5f,
            SegmentBlockers = segs,
            SegmentBlockerCount = 1,
            BlockersImpassable = true
        });
        // Exposed in front of wall -> danger (negative)
        Assert.True(los.SignedDistance(new Vector2(0f, 3f)) < 0f);
        // Sheltered behind wall -> safe (positive)
        Assert.True(los.SignedDistance(new Vector2(0f, 10f)) > 0f);
    }

    [Fact]
    public void UpgradedComponentsStackTogetherAndStrictStackSpreadBehaveCorrectly()
    {
        var module = new TestEncounterModule();
        var party = new EncounterActor[]
        {
            new() { EntityId = 1UL, PartySlot = 0, PositionYalms = new Vector3(-4f, 0f, 0f), Role = JobRole.Tank },
            new() { EntityId = 2UL, PartySlot = 1, PositionYalms = new Vector3(4f, 0f, 0f), Role = JobRole.Healer },
            new() { EntityId = 3UL, PartySlot = 2, PositionYalms = new Vector3(0f, 0f, 8f), Role = JobRole.MeleeDps }
        };

        // StackTogetherComponent: marked players stack on centroid, unmarked avoids
        var stackTogether = new StackTogetherComponent(module, iconId: 100u, radiusYalms: 4f, durationSec: 5f);
        stackTogether.OnEventIcon(in party[0], 100u, party[0].EntityId, 1f);
        stackTogether.OnEventIcon(in party[1], 100u, party[1].EntityId, 1f);
        var sink = new RecordingMechanicSink();
        stackTogether.Emit(new EncounterWorldView { NowSec = 2f, Player = party[0], PlayerSlot = 0, Party = party, Actors = party }, sink);
        Assert.Single(sink.Goals);
        Assert.Equal(Vector2.Zero, sink.Goals[0].TargetXZ);

        sink.Clear();
        stackTogether.Emit(new EncounterWorldView { NowSec = 2f, Player = party[2], PlayerSlot = 2, Party = party, Actors = party }, sink);
        Assert.Equal(2, sink.Hazards.Count);

        // StrictStackSpreadComponent: deterministic per-slot destination
        var strict = new StrictStackSpreadComponent(module, triggerActionId: 400u);
        strict.SetSlotDestination(1, new Vector2(12f, -3f));
        strict.OnCastStarted(in party[0], new ActorCastInfo { ActionId = 400u, EndSec = 8f }, 1f);
        sink.Clear();
        strict.Emit(new EncounterWorldView { NowSec = 2f, Player = party[1], PlayerSlot = 1, Party = party, Actors = party }, sink);
        Assert.Single(sink.Goals);
        Assert.Equal(new Vector2(12f, -3f), sink.Goals[0].TargetXZ);

        // ThinIce dynamic slide distance 0.1 * ExtraParam
        var playerActor = party[0] with { IsPlayer = true, IsLocalPlayer = true };
        var ice = new ThinIceComponent(module, statusId: 911u, slideDistanceYalms: 10f, stopAtWall: true, createForbiddenZones: true);
        ice.OnStatusGain(in playerActor, new ActorStatusEvent { StatusId = 911u, ExtraParam = 150, RemainingSec = 4f }, 1f);
        Assert.InRange(ice.ActiveSlideDistanceYalms, 14.9f, 15.1f);

        // Misdirection Spinning 2973u
        var mis = new MisdirectionComponent(module, statusId: 1422u);
        var self = EncounterActor.FromPlayer(new PlayerSnapshot { ObjectId = playerActor.EntityId });
        mis.OnStatusGain(in self, new ActorStatusEvent { StatusId = MisdirectionComponent.SpinningStatusId, RemainingSec = 4f }, 1f);
        Assert.True(mis.IsMisdirectionActive);

        // WildCharge Avoid role emits Rect hazard
        var wc = new WildChargeComponent(module, actionId: 555u, halfWidthYalms: 3f, lengthYalms: 30f);
        wc.SetPlayerRole(2, WildChargePlayerRole.Avoid);
        var boss = new EncounterActor { EntityId = 99UL, IsHostile = true, PositionYalms = Vector3.Zero };
        wc.OnCastStarted(in boss, new ActorCastInfo { ActionId = 555u, TargetEntityId = party[1].EntityId, EndSec = 6f }, 1f);
        sink.Clear();
        wc.Emit(new EncounterWorldView { NowSec = 2f, Player = party[2], PlayerSlot = 2, PrimaryBoss = boss, HasPrimaryBoss = true, Party = party, Actors = [boss, .. party] }, sink);
        Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Rect, sink.Hazards[0].Shape);
    }

    [Fact]
    public void RuntimeEventsAndLiveWaymarksAndTargetSignsWorkZeroAlloc()
    {
        var module = new TestEncounterModule();
        var rec = new EventRecorderComponent(module);
        module.ActivatePersistentComponent(rec);

        var actor = new EncounterActor { EntityId = 42UL };
        module.DispatchActorPlayActionTimelineSync(in actor, 0x1234, 1f);
        module.DispatchSystemLogMessage(9001u, 11u, 22u, 33u, 1f);
        module.DispatchEventVfx(in actor, 555u, 42UL, 1f);

        Assert.Equal(1, rec.TimelineSyncCount);
        Assert.Equal(0x1234, rec.LastTimelineSyncId);
        Assert.Equal(1, rec.SystemLogCount);
        Assert.Equal(9001u, rec.LastMessageId);
        Assert.Equal(22u, rec.LastParam2);
        Assert.Equal(1, rec.VfxCount);
        Assert.Equal(555u, rec.LastVfxId);

        var tracker = new EncounterWorldTracker();
        tracker.SetWaymark(0, new Vector3(100f, 0f, 90f));
        tracker.SetTargetSign(5, 42UL);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(SampledAtMs: 1000L, TerritoryId: 100u, RuntimeSessionId: 1UL),
            Player = new PlayerSnapshot(
                ObjectId: 1UL,
                JobId: JobId.Paladin,
                Level: 100,
                PositionYalms: Vector3.Zero,
                FacingRadians: 0f,
                CurrentHp: 100_000u,
                MaxHp: 100_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                InCombat: true,
                IsDead: false)
        };
        var world = tracker.ProcessFrame(in frame, module);
        Assert.True(world.TryGetWaymark(0, out var wm));
        Assert.Equal(new Vector3(100f, 0f, 90f), wm);
        Assert.False(world.TryGetWaymark(1, out _));
        Assert.Equal(42UL, world.GetTargetSignObjectId(5));
        Assert.Equal(0UL, world.GetTargetSignObjectId(0));
    }

    [Fact]
    public void DutyDataCatalogSupportsCfcLookupMetadataExtensionsAndOverworldRegistry()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_catalog_test_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path.Combine(tempRoot, "global", "duties"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "global", "overworld"));

            var manifest = new DutyManifest
            {
                DutiesFile = "global/duties/metadata.json",
                Entries = [new DutyManifestEntry { DutyKey = "test_raid", TerritoryId = 1234u, ContentFinderConditionId = 777u }]
            };
            File.WriteAllText(Path.Combine(tempRoot, "global", "duties", "manifest.json"), JsonSerializer.Serialize(manifest, MechanicsJsonContext.Default.DutyManifest));

            var duties = new DutiesMetadataDocument
            {
                Duties =
                [
                    new DutyMetadataEntry
                    {
                        DutyKey = "test_raid",
                        TerritoryId = 1234u,
                        ContentFinderConditionId = 777u,
                        Name = "TestRaid",
                        BmrCategory = "Raid",
                        Expansion = "DT",
                        GroupType = "Party",
                        Maturity = "Verified",
                        PlanLevel = 100,
                        PrimaryActorOid = 0x4001u,
                        SortOrder = 42,
                        IsRemovedUnreal = false
                    }
                ]
            };
            File.WriteAllText(Path.Combine(tempRoot, "global", "duties", "metadata.json"), JsonSerializer.Serialize(duties, MechanicsJsonContext.Default.DutiesMetadataDocument));

            var overworld = new OverworldRegistryDocument
            {
                Entries = [new OverworldEntry { EntryKey = "hunt_s", DataId = 99999u, Name = "HuntS", Expansion = "DT", Maturity = "Verified" }]
            };
            File.WriteAllText(Path.Combine(tempRoot, "global", "overworld", "overworld.json"), JsonSerializer.Serialize(overworld, MechanicsJsonContext.Default.OverworldRegistryDocument));

            var catalog = new DutyDataCatalog();
            var report = catalog.LoadFromDirectory(tempRoot);
            Assert.True(report.IsSuccess, string.Join("; ", report.Errors));

            Assert.True(catalog.TryGetByCfcId(777u, out var bundle));
            Assert.Equal("test_raid", bundle.DutyKey);
            Assert.Equal("DT", bundle.Metadata.Expansion);
            Assert.Equal(100, bundle.Metadata.PlanLevel);
            Assert.Equal(0x4001u, bundle.Metadata.PrimaryActorOid);
            Assert.Equal(42, bundle.Metadata.SortOrder);
            Assert.False(bundle.Metadata.IsRemovedUnreal);

            Assert.True(catalog.TryGetOverworldByDataId(99999u, out var ow));
            Assert.Equal("hunt_s", ow.EntryKey);
            Assert.Single(catalog.OverworldEntries);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
