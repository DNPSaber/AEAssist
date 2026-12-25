using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests.Ecs;

/// <summary>
/// MechWorld 平面 SOA 核心、纯 C# DutyEcsBuilder 蓝图与 EcsEncounterModule 回归测试。
/// </summary>
public sealed class MechWorldAndPipelineTests
{
    private static readonly Vector2 Center = new(100f, 100f);

    [Fact]
    public void Ex73MementoMori_BoundToCastAutoGcAndOutOfOrderMapEffectSafety()
    {
        var defaultRect = ArenaBoundsSpec.Rect(Center, 18f, 15f);
        var splitArena = ArenaBoundsSpec.CustomDiff(Center, 18f, 15f, Center, 6f, 15f);

        var blueprint = DutyEcsBuilder.Create("ex73", 1296u, 1062u)
            .BaseArena(defaultRect)
            .Action(44566u, 10, HazardShape.Rect, 100f, 6f, defaultDurationSec: 5f)
            .MapEffect(0x18, 0x00020001u, 30)
            .MapEffect(0x18, 0x00080004u, 31)
            .On(MechEventKind.CastStarted, 10).SpawnHazard(LifecycleScope.BoundToCast, dangerWeight: 3f)
            .On(MechEventKind.MapEffect, 30).SetArenaModifier(10, priority: 20, ArenaModifierOp.ReplaceOuter, splitArena)
            .On(MechEventKind.MapEffect, 31).ClearArenaModifier(10)
            .Build();

        new MechEventFixture(blueprint)
            .At(0.0f, new MechEvent { Kind = MechEventKind.CastStarted, TimeSec = 0f, SourceEntityId = 100UL, Id = 44566u, PosXZ = Center, HasPos = true, EndSec = 5.0f })
            .AssertHasHazard(44566u, HazardShape.Rect)
            .At(2.0f, new MechEvent { Kind = MechEventKind.MapEffect, TimeSec = 2f, Id = 0x18, AuxParam = 0x00020001u })
            .AssertArena(a => a.Shape == ArenaShape.CustomDiff, "Split arena active")
            .At(3.0f, new MechEvent { Kind = MechEventKind.MapEffect, TimeSec = 3f, Id = 0x18, AuxParam = 0x00080004u })
            .AssertArena(a => a.Shape == ArenaShape.Rect, "Restored before CastFinished")
            .At(5.0f, new MechEvent { Kind = MechEventKind.CastFinished, TimeSec = 5f, SourceEntityId = 100UL, Id = 44566u })
            .AssertNoHazard(44566u)
            .AssertArena(a => a.Shape == ArenaShape.Rect, "CastFinished must not re-apply stale split arena")
            .AssertNoOverflow();
    }

    [Fact]
    public void Ex75DuelPairRule_ExclusiveMatchAndOneHpSuppressesEmptyLock()
    {
        var blueprint = DutyEcsBuilder.Create("ex75", 1362u, 1116u)
            .BaseArena(ArenaBoundsSpec.Circle(Center, 20f))
            .Status(5357u, 200, rangeLen: 8u, groupId: 10, pairGroupId: 11, polarity: StatusFactPolarity.DuelSource)
            .Status(5365u, 201, rangeLen: 8u, groupId: 11, polarity: StatusFactPolarity.DuelTarget)
            .StatusPairTargetRule(new StatusPairTargetRule
            {
                PlayerStatusStart = 5357u,
                EnemyStatusStart = 5365u,
                RangeLen = 8u,
                MatchedDirective = TargetDirectiveKind.Exclusive,
                UnmatchedWhenActive = TargetDirectiveKind.Forbidden,
                ExcludeWhenInactive = true,
                Priority = 100,
                ReasonTag = 200
            })
            .Build();

        var addMine = new ActorSeed { EntityId = 2001UL, DataId = 19913u, CurrentHp = 5000u, MaxHp = 5000u, IsHostile = true, IsTargetable = true, PartySlot = 255 };
        var addOther = new ActorSeed { EntityId = 2002UL, DataId = 19913u, CurrentHp = 5000u, MaxHp = 5000u, IsHostile = true, IsTargetable = true, PartySlot = 255 };

        var fixture = new MechEventFixture(blueprint, playerEntityId: 10UL)
            .AtBatch(1.0f,
                [
                    new MechEvent { Kind = MechEventKind.StatusGain, TimeSec = 1f, TargetEntityId = 10UL, Id = 5357u },
                    new MechEvent { Kind = MechEventKind.StatusGain, TimeSec = 1f, TargetEntityId = 2001UL, Id = 5365u },
                    new MechEvent { Kind = MechEventKind.StatusGain, TimeSec = 1f, TargetEntityId = 2002UL, Id = 5366u }
                ],
                [addMine, addOther])
            .AssertTargetExclusive(2001UL)
            .AssertTargetForbidden(2002UL);

        var oneHpMine = addMine with { CurrentHp = 1u };
        fixture
            .AtBatch(2.0f, [], [oneHpMine, addOther])
            .AssertNoExclusiveTarget()
            .AssertTargetForbidden(2002UL);
        Assert.True(fixture.World.EffectiveTargets.SuppressedEmptyExclusive);
    }

    [Fact]
    public void DirectorUpdateAndActorDeath_SetAndClearArenaModifiers()
    {
        var rect = ArenaBoundsSpec.Rect(Center, 18f, 15f);
        var expanded = ArenaBoundsSpec.Circle(Center, 40f);
        var circle9 = ArenaBoundsSpec.Circle(Center, 9f);

        var blueprint = DutyEcsBuilder.Create("mod_events", 1296u)
            .BaseArena(rect)
            .DirectorUpdate(0x8000000Du, 0x2u, 1)
            .DirectorUpdate(0x8000000Du, 0x1u, 2)
            .Oid(0x4DCBu, 3)
            .OnOid(MechEventKind.ActorCreated, 0x4DCBu).SetArenaModifier(20, priority: 10, ArenaModifierOp.ReplaceOuter, expanded)
            .OnOid(MechEventKind.ActorDeath, 0x4DCBu).ClearArenaModifier(20)
            .On(MechEventKind.DirectorUpdate, 1).SetArenaModifier(21, priority: 30, ArenaModifierOp.ReplaceOuter, circle9)
            .On(MechEventKind.DirectorUpdate, 2).ClearArenaModifier(21)
            .Build();

        new MechEventFixture(blueprint)
            .At(1.0f, new MechEvent { Kind = MechEventKind.ActorCreated, TimeSec = 1f, SourceEntityId = 500UL, Id = 0x4DCBu })
            .AssertArena(a => a.Shape == ArenaShape.Circle && MathF.Abs(a.HalfWidthOrRadius - 40f) < 0.01f, "Expanded on beacon spawn")
            .At(2.0f, new MechEvent { Kind = MechEventKind.DirectorUpdate, TimeSec = 2f, Id = 0x8000000Du, AuxParam = 0x2u })
            .AssertArena(a => a.Shape == ArenaShape.Circle && MathF.Abs(a.HalfWidthOrRadius - 9f) < 0.01f, "DirectorUpdate priority 30 overrides")
            .At(3.0f, new MechEvent { Kind = MechEventKind.DirectorUpdate, TimeSec = 3f, Id = 0x8000000Du, AuxParam = 0x1u })
            .AssertArena(a => a.Shape == ArenaShape.Circle && MathF.Abs(a.HalfWidthOrRadius - 40f) < 0.01f, "Cleared 21 falls back to 20")
            .At(4.0f, new MechEvent { Kind = MechEventKind.ActorDeath, TimeSec = 4f, SourceEntityId = 500UL, Id = 0x4DCBu })
            .AssertArena(a => a.Shape == ArenaShape.Rect, "Beacon death restores base rect");
    }

    [Fact]
    public void StayMovePolarity_TracksPyreticNoMovementAndFreezingOnPlayer()
    {
        var blueprint = DutyEcsBuilder.Create("stay_move", 1362u)
            .BaseArena(ArenaBoundsSpec.Circle(Center, 20f))
            .StayMoveStatus(3523u, StatusFactPolarity.Freezing)
            .StayMoveStatus(4562u, StatusFactPolarity.NoMovement)
            .StayMoveStatus(9001u, StatusFactPolarity.Pyretic)
            .Build();

        var fixture = new MechEventFixture(blueprint, playerEntityId: 42UL);
        fixture.At(1.0f, new MechEvent { Kind = MechEventKind.StatusGain, TimeSec = 1f, TargetEntityId = 42UL, Id = 3523u });
        Assert.Equal(WorldSpecialMode.Freezing, fixture.World.ActiveSpecialMode);
        Assert.False(fixture.World.ActiveStillnessWindow.IsActive);

        fixture.At(2.0f, new MechEvent { Kind = MechEventKind.StatusGain, TimeSec = 2f, TargetEntityId = 42UL, Id = 4562u });
        Assert.Equal(WorldSpecialMode.NoMovement, fixture.World.ActiveSpecialMode);
        Assert.True(fixture.World.ActiveStillnessWindow.IsActive);

        fixture.At(3.0f, new MechEvent { Kind = MechEventKind.StatusGain, TimeSec = 3f, TargetEntityId = 42UL, Id = 9001u });
        Assert.Equal(WorldSpecialMode.Pyretic, fixture.World.ActiveSpecialMode);
        Assert.True(fixture.World.ActiveStillnessWindow.IsActive);

        fixture.At(4.0f, new MechEvent { Kind = MechEventKind.StatusLose, TimeSec = 4f, TargetEntityId = 42UL, Id = 9001u });
        Assert.Equal(WorldSpecialMode.NoMovement, fixture.World.ActiveSpecialMode);
    }

    [Fact]
    public void EcsEncounterModule_DirectDispatch_ImmediatelyFoldsCurrentBounds()
    {
        var module = new SampleEcsModule();
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);

        module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x2u, ObservedAtSec = 1f });
        Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);
        Assert.Equal(9f, module.CurrentBounds.HalfWidthOrRadius);

        module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x1u, ObservedAtSec = 2f });
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);

        module.DispatchMapEffect(new MapEffectEvent { Index = 0x18, State = 0x00020001u, ObservedAtSec = 3f });
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);

        module.DispatchMapEffect(new MapEffectEvent { Index = 0x18, State = 0x00080004u, ObservedAtSec = 4f });
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
    }

    [Fact]
    public void EncounterModule_SetArenaModifierAndClearArenaModifier_FoldsByPriority()
    {
        var module = new SampleEcsModule();
        var outer40 = ArenaBoundsSpec.Circle(Center, 40f);
        var inner9 = ArenaBoundsSpec.Circle(Center, 9f);

        module.SetArenaModifier(1, priority: 10, ArenaModifierOp.ReplaceOuter, in outer40);
        Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);

        module.SetArenaModifier(2, priority: 25, ArenaModifierOp.ReplaceOuter, in inner9);
        Assert.Equal(9f, module.CurrentBounds.HalfWidthOrRadius);

        module.ClearArenaModifier(2);
        Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);

        module.ClearArenaModifier(1);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
    }

    [Fact]
    public void BackToBackIdenticalCastActionId_OnlyClearsMatchingCastInstanceSeq()
    {
        var blueprint = DutyEcsBuilder.Create("seq_test", 1u)
            .BaseArena(ArenaBoundsSpec.Circle(Center, 20f))
            .SimpleAoe(777u, HazardShape.Circle, 5f, defaultDurationSec: 4f)
            .Build();

        var world = new MechWorld();
        var pipe = new MechPipeline(blueprint);
        world.NowSec = 0f;
        pipe.Step(world, [], [new MechEvent { Kind = MechEventKind.CastStarted, TimeSec = 0f, SourceEntityId = 50UL, Id = 777u, EndSec = 4f }]);
        Assert.Equal(1, world.Hazards.Count);

        world.NowSec = 1f;
        pipe.Step(world, [], [new MechEvent { Kind = MechEventKind.CastStarted, TimeSec = 1f, SourceEntityId = 50UL, Id = 777u, EndSec = 5f }]);
        Assert.Equal(2, world.Hazards.Count);

        world.NowSec = 1.5f;
        pipe.Step(world, [], [new MechEvent { Kind = MechEventKind.CastFinished, TimeSec = 1.5f, SourceEntityId = 50UL, Id = 777u }]);
        Assert.Equal(1, world.Hazards.Count);
    }

    [Fact]
    public void TileGridThreeState_WarnNeverCutsArena_Over16BrokenDegradesToVoidzone()
    {
        var cells = new TileGridCell[20];
        for (var i = 0; i < 20; i++)
        {
            cells[i] = new TileGridCell(
                MapEffectIndex: (byte)(i + 1),
                CenterX: 90f + (i % 5) * 4f,
                CenterZ: 90f + (i / 5) * 4f,
                HalfWidth: 1.5f,
                HalfHeight: 1.5f);
        }

        var blueprint = DutyEcsBuilder.Create("tile_test", 2u)
            .BaseArena(ArenaBoundsSpec.Rect(Center, 20f, 20f))
            .TileGrid(new TileGridDef
            {
                GridId = 0,
                WarnStates = [1u],
                BrokenStates = [2u],
                RestoreStates = [3u],
                WarnLeadTimeSec = 3.0f,
                Cells = cells
            })
            .Build();

        var world = new MechWorld();
        var pipe = new MechPipeline(blueprint);

        world.NowSec = 0f;
        pipe.Step(world, [], [new MechEvent { Kind = MechEventKind.MapEffect, TimeSec = 0f, Id = 1u, AuxParam = 1u }]);
        Assert.Equal(ArenaShape.Rect, world.EffectiveArenaBounds.Shape);
        Assert.True(world.Hazards.Count >= 1);

        var breakEvents = new MechEvent[17];
        for (var i = 0; i < 17; i++)
            breakEvents[i] = new MechEvent { Kind = MechEventKind.MapEffect, TimeSec = 1f, Id = (uint)(i + 1), AuxParam = 2u };
        world.NowSec = 1f;
        pipe.Step(world, [], breakEvents);
        Assert.Equal(ArenaShape.Rect, world.EffectiveArenaBounds.Shape);
        Assert.NotEqual(0u, world.DegradedVoidzoneMask);

        world.NowSec = 2f;
        pipe.Step(world, [], [
            new MechEvent { Kind = MechEventKind.MapEffect, TimeSec = 2f, Id = 1u, AuxParam = 3u },
            new MechEvent { Kind = MechEventKind.MapEffect, TimeSec = 2f, Id = 2u, AuxParam = 3u }
        ]);
        Assert.Equal(ArenaShape.CustomDiff, world.EffectiveArenaBounds.Shape);
        Assert.Equal((byte)15, world.EffectiveArenaBounds.CutoutCount);
        Assert.Equal(0u, world.DegradedVoidzoneMask);
    }

    [Fact]
    public void DelayedSpawn_CatchUpMultiWave_NeverDropsWavesOnFrameHitch()
    {
        var blueprint = DutyEcsBuilder.Create("wave_test", 3u)
            .BaseArena(ArenaBoundsSpec.Circle(Center, 20f))
            .Action(900u, 5, HazardShape.Circle, 4f, defaultDurationSec: 0.5f)
            .On(MechEventKind.CastStarted, 5).SpawnDelayedWave(waveCount: 3, waveIntervalSec: 1.0f, durationSec: 1.0f, snapshotMode: MechSnapshotMode.CaptureAtSpawn)
            .Build();

        var world = new MechWorld();
        var pipe = new MechPipeline(blueprint);
        world.NowSec = 0f;
        pipe.Step(world, [], [new MechEvent { Kind = MechEventKind.CastStarted, TimeSec = 0f, SourceEntityId = 1UL, Id = 900u, PosXZ = Center, HasPos = true }]);
        Assert.Equal(1, world.DelayedSpawns.Count);

        world.NowSec = 4.0f;
        pipe.Step(world, [], []);
        Assert.Equal(0, world.DelayedSpawns.Count);
        Assert.Equal(3, world.Hazards.Count);
    }

    [Fact]
    public void HazardOverflow_DegradesDeterministicallyWithoutThrowing()
    {
        var world = new MechWorld();
        for (var i = 0; i < MechWorld.MaxHazards + 20; i++)
        {
            var h = world.Spawn(LifecycleScope.Timed, expireAtSec: 100f + i);
            if (h.IsNull)
                continue;
            var idx = world.Hazards.TryAddOrReplace(h.Index, candidateWeight: 1f, world, out var evicted);
            if (evicted != ushort.MaxValue)
                world.EvictSlotMetadata(evicted);
            if (idx >= 0)
            {
                world.SetMaskBit(h.Index, MechCompMask.Hazard);
                world.Hazards.EndSec[idx] = 10f + i;
                world.Hazards.DangerWeight[idx] = 1f;
            }
        }

        Assert.Equal(MechWorld.MaxHazards, world.Hazards.Count);
        Assert.True(world.OverflowCounts[(int)MechStoreKind.Hazard] >= 20);
    }

    [Fact]
    public void BoundToCastSimpleAoe_UsesCastEndMinusSettlementWindowForStartSec()
    {
        var blueprint = DutyEcsBuilder.Create("mistwake_start_sec", 1331u)
            .BaseArena(ArenaBoundsSpec.Rect(Center, 20f, 20f))
            .SimpleAoe(45297u, HazardShape.Rect, 92f, 3f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 5.5f)
            .Build();

        var world = new MechWorld();
        var pipe = new MechPipeline(blueprint);
        world.NowSec = 20.0f;
        pipe.Step(world, [], [new MechEvent
        {
            Kind = MechEventKind.CastStarted,
            TimeSec = 20.0f,
            SourceEntityId = 10UL,
            Id = 45297u,
            PosXZ = Center,
            HasPos = true,
            EndSec = 25.5f
        }]);

        Assert.Equal(1, world.Hazards.Count);
        Assert.Equal(25.15f, world.Hazards.StartSec[0], precision: 3);
        Assert.Equal(25.5f, world.Hazards.EndSec[0], precision: 3);
    }

    [Fact]
    public void SimpleAoeCharge_ComputesDynamicLengthFacingAndUniqueHazardIdPerCast()
    {
        var blueprint = DutyEcsBuilder.Create("charge_test", 1331u)
            .BaseArena(ArenaBoundsSpec.Rect(Center, 20f, 20f))
            .SimpleAoe(45302u, HazardShape.Rect, 40f, 5f, origin: AoeOriginSource.SourceActor, isCharge: true, defaultDurationSec: 6f)
            .Build();

        var casterPos = new Vector2(90f, 100f);
        var targetPos = new Vector2(102f, 100f);
        var actor = new ActorSeed { EntityId = 77UL, DataId = 1000u, PosXZ = casterPos, CurrentHp = 100u, MaxHp = 100u, IsHostile = true, PartySlot = 255 };

        var world = new MechWorld();
        var pipe = new MechPipeline(blueprint);
        world.NowSec = 1.0f;
        pipe.Step(world, [actor], [new MechEvent
        {
            Kind = MechEventKind.CastStarted,
            TimeSec = 1.0f,
            SourceEntityId = 77UL,
            Id = 45302u,
            PosXZ = targetPos,
            HasPos = true,
            EndSec = 7.0f
        }]);

        world.NowSec = 2.0f;
        pipe.Step(world, [actor], [new MechEvent
        {
            Kind = MechEventKind.CastStarted,
            TimeSec = 2.0f,
            SourceEntityId = 77UL,
            Id = 45302u,
            PosXZ = targetPos,
            HasPos = true,
            EndSec = 8.0f
        }]);

        Assert.Equal(2, world.Hazards.Count);
        Assert.Equal(casterPos, world.Hazards.OriginXZ[0]);
        Assert.Equal(targetPos, world.Hazards.SecondaryXZ[0]);
        Assert.Equal(12f, world.Hazards.Param1[0], precision: 3);
        Assert.Equal(MechanicsMath.FacingFromDirection(targetPos - casterPos), world.Hazards.FacingRad[0], precision: 3);
        Assert.NotEqual(world.Hazards.HazardId[0], world.Hazards.HazardId[1]);
    }

    [Fact]
    public void EcsEncounterModule_SetArenaModifier_PersistsAcrossUpdateUntilCleared()
    {
        var module = new SampleEcsModule();
        var expanded = ArenaBoundsSpec.Circle(Center, 40f);
        var view = new EncounterWorldView
        {
            NowSec = 1.0f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(Center.X, 0f, Center.Y) },
            RunState = module.RunState
        };

        module.SetArenaModifier(55, priority: 40, ArenaModifierOp.ReplaceOuter, in expanded);
        Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);
        Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);

        module.Update(in view);
        Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);
        Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);

        module.ClearArenaModifier(55);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);

        module.Update(in view);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
    }

    [Fact]
    public void EcsEncounterModule_WithArenaObstacleTracker_RetainsUpdatesAndResetsRockCutouts()
    {
        var module = new SampleObstacleEcsModule();
        var view = new EncounterWorldView
        {
            NowSec = 1.0f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(Center.X, 0f, Center.Y) },
            RunState = module.RunState
        };

        // 初始激活后保持 2 个岩石挖空洞且跨 Update 不被覆写。
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
        Assert.Equal((byte)2, module.CurrentBounds.CutoutCount);
        module.Update(in view);
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
        Assert.Equal((byte)2, module.CurrentBounds.CutoutCount);

        // 击碎 1 块岩石 -> 仅剩 1 洞。
        module.DispatchMapEffect(new MapEffectEvent { Index = 0x10, State = 0x00020001u, ObservedAtSec = 2f });
        module.Update(in view);
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
        Assert.Equal((byte)1, module.CurrentBounds.CutoutCount);

        // 击碎最后 1 块岩石 -> 清除 modifier 回退 BaseArena 圆形。
        module.DispatchMapEffect(new MapEffectEvent { Index = 0x11, State = 0x00020001u, ObservedAtSec = 3f });
        module.Update(in view);
        Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);

        // ResetRun 恢复 2 洞初始状态。
        module.ResetRun();
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
        Assert.Equal((byte)2, module.CurrentBounds.CutoutCount);
    }

    private sealed class SampleObstacleEcsModule : EcsEncounterModule
    {
        private static readonly ArenaBoundsSpec BaseCircle = ArenaBoundsSpec.Circle(Center, 20f);
        private static readonly ArenaObstacleCutoutDef[] Rocks =
        [
            ArenaObstacleCutoutDef.Rock(0x10, Center + new Vector2(-5f, 0f), 2.5f, 0x00020001u),
            ArenaObstacleCutoutDef.Rock(0x11, Center + new Vector2(5f, 0f), 2.5f, 0x00020001u)
        ];

        public SampleObstacleEcsModule() : base(BaseCircle)
        {
            RegisterComponents();
        }

        public override string DutyKey => "sample_obstacle_ecs";
        public override uint TerritoryId => 9998u;

        protected override void BuildBlueprint(DutyEcsBuilder builder) { }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ArenaObstacleTracker(this, BaseCircle, [1234u], Rocks));
        }
    }

    private sealed class SampleEcsModule : EcsEncounterModule
    {
        private static readonly ArenaBoundsSpec BaseRect = ArenaBoundsSpec.Rect(Center, 18f, 15f);
        private static readonly ArenaBoundsSpec Circle9 = ArenaBoundsSpec.Circle(Center, 9f);
        private static readonly ArenaBoundsSpec SplitArena = ArenaBoundsSpec.CustomDiff(Center, 18f, 15f, Center, 6f, 15f);

        public SampleEcsModule() : base(BaseRect) { }

        public override string DutyKey => "sample_ecs";
        public override uint TerritoryId => 9999u;

        protected override void BuildBlueprint(DutyEcsBuilder builder)
        {
            builder
                .DirectorUpdate(0x8000000Du, 0x2u, 1)
                .DirectorUpdate(0x8000000Du, 0x1u, 2)
                .MapEffect(0x18, 0x00020001u, 3)
                .MapEffect(0x18, 0x00080004u, 4)
                .On(MechEventKind.DirectorUpdate, 1).SetArenaModifier(11, priority: 25, ArenaModifierOp.ReplaceOuter, Circle9)
                .On(MechEventKind.DirectorUpdate, 2).ClearArenaModifier(11)
                .On(MechEventKind.MapEffect, 3).SetArenaModifier(10, priority: 20, ArenaModifierOp.ReplaceOuter, SplitArena)
                .On(MechEventKind.MapEffect, 4).ClearArenaModifier(10);
        }
    }
}
