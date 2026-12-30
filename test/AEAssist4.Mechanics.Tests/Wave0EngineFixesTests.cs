using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>Wave 0 机制引擎核心修复回归测试（ForcedMarch、Gaze/StatusGaze、策略别名与协作组件升级）。</summary>
public sealed class Wave0EngineFixesTests
{
    private static EncounterActor MakeActor(
        ulong id,
        int slot,
        PartyPosition pos,
        JobRole role,
        Vector2 xz,
        bool isSelf = false,
        bool isHostile = false,
        float facingRad = 0f,
        bool isCasting = false,
        uint castActionId = 0u,
        float castRemainingSec = 0f) => new()
    {
        EntityId = id,
        PartySlot = slot,
        PartyPosition = pos,
        Role = role,
        PositionYalms = new Vector3(xz.X, 0f, xz.Y),
        FacingRad = facingRad,
        IsPlayer = isSelf || slot >= 0,
        IsLocalPlayer = isSelf,
        IsHostile = isHostile,
        IsCasting = isCasting,
        CastActionId = castActionId,
        CastRemainingSec = castRemainingSec
    };

    private static EncounterActor[] BuildStandardParty(int selfSlot = 0) =>
    [
        MakeActor(1, 0, PartyPosition.MT, JobRole.Tank, new Vector2(100f, 92f), isSelf: selfSlot == 0),
        MakeActor(2, 1, PartyPosition.ST, JobRole.Tank, new Vector2(100f, 108f), isSelf: selfSlot == 1),
        MakeActor(3, 2, PartyPosition.H1, JobRole.Healer, new Vector2(92f, 100f), isSelf: selfSlot == 2),
        MakeActor(4, 3, PartyPosition.H2, JobRole.Healer, new Vector2(108f, 100f), isSelf: selfSlot == 3),
        MakeActor(5, 4, PartyPosition.D1, JobRole.MeleeDps, new Vector2(94f, 106f), isSelf: selfSlot == 4),
        MakeActor(6, 5, PartyPosition.D2, JobRole.MeleeDps, new Vector2(106f, 106f), isSelf: selfSlot == 5),
        MakeActor(7, 6, PartyPosition.D3, JobRole.RangedDps, new Vector2(94f, 94f), isSelf: selfSlot == 6),
        MakeActor(8, 7, PartyPosition.D4, JobRole.MagicDps, new Vector2(106f, 94f), isSelf: selfSlot == 7)
    ];

    private static SlotMemberState[] BuildSlotMembers(EncounterActor[] party, int selfSlot)
    {
        var members = new SlotMemberState[party.Length];
        for (var i = 0; i < party.Length; i++)
        {
            members[i] = new SlotMemberState
            {
                EntityId = party[i].EntityId,
                PartySlotIndex = i,
                PartyPosition = party[i].PartyPosition,
                Role = party[i].Role,
                PositionXZ = party[i].PosXZ,
                MoveSpeedYalmsPerSec = 6f,
                IsAlive = true,
                IsSelf = i == selfSlot
            };
        }
        return members;
    }

    // ───────────────────────── P0-1 ForcedMarch ─────────────────────────

    [Theory]
    [InlineData(1257u, 0f)]
    [InlineData(1258u, MathF.PI)]
    [InlineData(1259u, MathF.PI * 0.5f)]
    [InlineData(1260u, -MathF.PI * 0.5f)]
    public void ForcedMarch_Emit_EmitsPlayerFacingNotTravelDirection_ForAllFourDirections(uint statusId, float expectedOffsetRad)
    {
        var arena = ArenaBoundsSpec.Circle(Vector2.Zero, 15f);
        var module = new TestEncounterModule(arena);
        var march = new ForcedMarch(
            module,
            forwardStatusId: 1257u,
            backwardStatusId: 1258u,
            leftStatusId: 1259u,
            rightStatusId: 1260u,
            marchDistanceYalms: 12f);

        // Player near +X wall at (11, 0): must actually travel inward toward -X to stay inside radius-15 circle.
        var player = MakeActor(1UL, 0, PartyPosition.MT, JobRole.Tank, new Vector2(11f, 0f), isSelf: true, facingRad: MathF.PI * 0.5f);
        march.OnStatusGain(in player, new ActorStatusEvent { StatusId = statusId, RemainingSec = 4f }, nowSec: 10f);

        var world = new EncounterWorldView
        {
            NowSec = 10.5f,
            Player = player,
            PlayerSlot = 0,
            Arena = arena,
            RunState = module.RunState
        };
        var sink = new RecordingMechanicSink();
        march.Emit(in world, sink);

        var kin = Assert.Single(sink.Kinematics);
        Assert.Equal(KinematicsKind.ForcedMarch, kin.Kind);
        Assert.True(kin.SolveOptimalFacing);
        Assert.Equal(expectedOffsetRad, kin.MarchDirectionOffsetRad, precision: 4);

        // Host locks player facing to kin.DirectionRad; actual game travel is DirectionRad + offset.
        var actualTravelDir = MechanicsMath.DirectionFromFacing(kin.DirectionRad + expectedOffsetRad);
        var actualLanding = player.PosXZ + (actualTravelDir * kin.DistanceYalms);
        Assert.True(
            arena.ToArenaBounds().ContainsPlayer(actualLanding),
            $"Expected actual landing {actualLanding} (facing={kin.DirectionRad:F2}, offset={expectedOffsetRad:F2}) to stay inside arena.");
    }

    [Fact]
    public void ForcedMarch_Update_SyncsRemainingTimeFromWorldStatuses()
    {
        var arena = ArenaBoundsSpec.Circle(Vector2.Zero, 15f);
        var module = new TestEncounterModule(arena);
        var march = new ForcedMarch(module, forwardStatusId: 1257u, marchDistanceYalms: 12f);
        var player = MakeActor(1UL, 0, PartyPosition.MT, JobRole.Tank, Vector2.Zero, isSelf: true);

        march.OnStatusGain(in player, new ActorStatusEvent { StatusId = 1257u, RemainingSec = 4.0f }, nowSec: 10.0f);

        // Live status reports 6.5s remaining at t=11.0s (e.g. refreshed/extended server timer -> EndSec = 17.5s).
        var world = new EncounterWorldView
        {
            NowSec = 11.0f,
            Player = player,
            PlayerSlot = 0,
            Statuses = [new EncounterStatus { TargetEntityId = 1UL, StatusId = 1257u, RemainingSec = 6.5f }],
            Arena = arena,
            RunState = module.RunState
        };
        march.Update(in world);

        var sink = new RecordingMechanicSink();
        march.Emit(in world, sink);
        var kin = Assert.Single(sink.Kinematics);
        Assert.Equal(17.5f, kin.EndSec, precision: 3);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(MathF.PI)]
    [InlineData(MathF.PI * 0.5f)]
    [InlineData(-MathF.PI * 0.5f)]
    public void ForcedMarch_SolveOptimalFacingRad_AvoidsActiveAoEHazard(float directionOffsetRad)
    {
        var arena = ArenaBoundsSpec.Circle(Vector2.Zero, 20f).ToArenaBounds();
        var playerPos = Vector2.Zero;
        // Current facing would travel toward +Z (0, +10), which is covered by a giant lethal circle hazard centered at (0, 10) r=8.
        var initialFacing = MechanicsMath.NormalizeSignedAngle(0f - directionOffsetRad);
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardSpec.Circle(new Vector2(0f, 10f), radiusYalms: 8f, startSec: 10f, endSec: 15f, dangerWeight: 5f).ToPrimitive()
        ];

        var solvedFacing = ForcedMarch.SolveOptimalFacingRad(
            playerPos,
            initialFacing,
            in arena,
            directionOffsetRad,
            marchDistanceYalms: 10f,
            hazards,
            evalSec: 12f,
            safetyMarginYalms: 0.5f,
            stopAtWall: false);

        var landing = playerPos + (MechanicsMath.DirectionFromFacing(solvedFacing + directionOffsetRad) * 10f);
        Assert.True(arena.ContainsPlayer(landing), $"Landing {landing} left arena.");
        Assert.True(
            hazards[0].SignedDistanceAt(landing, 12f) >= 0.5f,
            $"Expected forced march landing {landing} outside hazard at (0,10) r=8.");
    }

    // ───────────────────────── P0-2 Gaze & StatusGaze ─────────────────────────

    [Fact]
    public void Gaze_Update_RefreshesMovingEyeOrigin_ExtendsLateCastTail_AndSupportsEightConcurrentCasts()
    {
        var module = new TestEncounterModule();
        var gaze = new Gaze(module, actionId: 33001u, forwardOffsetRad: 0.25f);
        var player = MakeActor(1UL, 0, PartyPosition.MT, JobRole.Tank, Vector2.Zero, isSelf: true);

        Assert.Equal(8, Gaze.MaxCasts);

        // Start 8 concurrent casts; eye #1 starts at (0, 10) with EndSec=14.0.
        for (var i = 0; i < 8; i++)
        {
            var eye = MakeActor((ulong)(100 + i), -1, PartyPosition.None, JobRole.None, new Vector2(i * 2f, 10f), isHostile: true);
            gaze.OnCastStarted(in eye, new ActorCastInfo { ActionId = 33001u, EndSec = 14.0f }, nowSec: 10.0f);
        }
        Assert.Equal(8, gaze.ActiveCount);

        // Eye #1 teleports to (-12, -5) and server cast bar still has 1.2s remaining at t=13.5s -> EndSec extends to 14.7s.
        var movedEye = MakeActor(
            100UL, -1, PartyPosition.None, JobRole.None, new Vector2(-12f, -5f),
            isHostile: true, isCasting: true, castActionId: 33001u, castRemainingSec: 1.2f);
        var world = new EncounterWorldView
        {
            NowSec = 13.5f,
            Player = player,
            PlayerSlot = 0,
            Actors = [movedEye],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        gaze.Update(in world);

        var sink = new RecordingMechanicSink();
        gaze.Emit(in world, sink);
        Assert.Equal(8, sink.Kinematics.Count);

        var first = sink.Kinematics[0];
        Assert.Equal(new Vector2(-12f, -5f), first.OriginXZ);
        Assert.Equal(14.7f, first.EndSec, precision: 3);
        Assert.Equal(0.25f, first.DirectionRad, precision: 4);
    }

    [Fact]
    public void StatusGazeComponent_TracksPartyCarrierAndLocalDebuffWithExactExpiryTiming()
    {
        var module = new TestEncounterModule();
        var party = BuildStandardParty(selfSlot: 4); // D1 at (94, 106)
        var boss = MakeActor(999UL, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 90f), isHostile: true);

        // 1. PartyCarrier mode: H1 (slot 2) has status expiring in 5.0s; self (D1) also has status (skipped by default).
        var allyGaze = new StatusGazeComponent(module, statusId: 4001u, sourceMode: StatusGazeSourceMode.PartyCarrier);
        allyGaze.OnStatusGain(in party[2], new ActorStatusEvent { StatusId = 4001u, RemainingSec = 5.0f }, nowSec: 10.0f);
        allyGaze.OnStatusGain(in party[4], new ActorStatusEvent { StatusId = 4001u, RemainingSec = 5.0f }, nowSec: 10.0f);

        // H1 moves to (104, 100) and status has 3.0s left at t=12.0s -> EndSec=15.0s.
        party[2] = party[2] with { PositionYalms = new Vector3(104f, 0f, 100f) };
        var world = new EncounterWorldView
        {
            NowSec = 12.0f,
            Player = party[4],
            PlayerSlot = 4,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = party,
            Statuses =
            [
                new EncounterStatus { TargetEntityId = party[2].EntityId, StatusId = 4001u, RemainingSec = 3.0f },
                new EncounterStatus { TargetEntityId = party[4].EntityId, StatusId = 4001u, RemainingSec = 3.0f }
            ],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        allyGaze.Update(in world);

        var sink = new RecordingMechanicSink();
        allyGaze.Emit(in world, sink);
        var kin = Assert.Single(sink.Kinematics);
        Assert.Equal(KinematicsKind.Gaze, kin.Kind);
        Assert.Equal(party[2].EntityId, kin.SourceEntityId);
        Assert.Equal(new Vector2(104f, 100f), kin.OriginXZ);
        Assert.Equal(15.0f, kin.EndSec, precision: 3);

        // 2. LocalPlayerDebuff mode: debuff on self looking away from boss with ForwardOffsetRad.
        var selfDebuff = new StatusGazeComponent(
            module, statusId: 4002u, sourceMode: StatusGazeSourceMode.LocalPlayerDebuff,
            invertLookAt: true, forwardOffsetRad: MathF.PI * 0.5f);
        var worldDebuff = world with
        {
            Statuses = [new EncounterStatus { TargetEntityId = party[4].EntityId, SourceEntityId = boss.EntityId, StatusId = 4002u, RemainingSec = 4.0f }]
        };
        selfDebuff.Update(in worldDebuff);
        sink.Clear();
        selfDebuff.Emit(in worldDebuff, sink);

        var selfKin = Assert.Single(sink.Kinematics);
        Assert.Equal(boss.EntityId, selfKin.SourceEntityId);
        Assert.Equal(boss.PosXZ, selfKin.OriginXZ);
        Assert.Equal(16.0f, selfKin.EndSec, precision: 3);
        Assert.Equal(1, selfKin.ExtraParam);
        Assert.Equal(MathF.PI * 0.5f, selfKin.DirectionRad, precision: 4);
        Assert.Equal(PartyBitMask.FromSlot(4), selfKin.TargetPartyMask);
    }

    [Fact]
    public void SyncRealtimeGuard_ThreeEyes120DegreesApart_ProgressiveRetryFindsTrueSafeGap()
    {
        // Three eyes spaced 120° apart with wide 0.40π (±72° = 144° each, 432° > 360°) would falsely overlap full circle.
        // Progressive retry (0.40π -> 0.30π = ±54°) opens 12° safe gaps at ±60° and 180°.
        ReadOnlySpan<ForbiddenFacingArc> threeEyes =
        [
            new ForbiddenFacingArc { CenterAngleRad = 0f, HalfAngleRad = MathF.PI * 0.40f, ActivateAtSec = 10.0f, ExpireAtSec = 10.25f },
            new ForbiddenFacingArc { CenterAngleRad = MechanicsMath.TwoPi / 3f, HalfAngleRad = MathF.PI * 0.40f, ActivateAtSec = 10.0f, ExpireAtSec = 10.25f },
            new ForbiddenFacingArc { CenterAngleRad = -MechanicsMath.TwoPi / 3f, HalfAngleRad = MathF.PI * 0.40f, ActivateAtSec = 10.0f, ExpireAtSec = 10.25f }
        ];

        var locked = SyncRealtimeGuard.TrySolveMinimumSafeFacing(
            currentFacingRad: 0.1f,
            nowSec: 10.0f,
            LatencyBudgetModel.Default,
            threeEyes,
            ReadOnlySpan<ForbiddenFacingArc>.Empty,
            out var safeFacingRad);

        Assert.True(locked);
        // Must clear FFXIV's actual ±45° (0.25π) eye cone for ALL three eyes!
        for (var i = 0; i < threeEyes.Length; i++)
        {
            var dist = MathF.Abs(MechanicsMath.WrapAngleRad(safeFacingRad - threeEyes[i].CenterAngleRad));
            Assert.True(dist >= MathF.PI * 0.25f, $"Safe facing {safeFacingRad:F3} fell inside eye #{i} at {threeEyes[i].CenterAngleRad:F3} (dist={dist:F3}).");
        }
    }

    // ───────────────────────── P1-2 Strategy Profile Alias ─────────────────────────

    [Fact]
    public void DutyStrategyCatalog_AliasesMoogleAndCnMoogleBidirectionally()
    {
        var catalogCn = new DutyStrategyCatalog(
        [
            new DutyStrategyProfile { StrategyId = "default", DisplayName = "Default" },
            new DutyStrategyProfile { StrategyId = "cn_moogle", DisplayName = "CN Moogle" }
        ]);

        Assert.True(catalogCn.TryGetProfile("Moogle", out var cnProfile));
        Assert.Equal("cn_moogle", cnProfile.StrategyId);
        Assert.True(catalogCn.TryGetProfile("moogle", out var cnLower));
        Assert.Equal("cn_moogle", cnLower.StrategyId);

        var runtime = catalogCn.CreateRuntime(new DutyStrategySelection { StrategyId = "Moogle" });
        Assert.Equal("cn_moogle", runtime.StrategyId);

        var catalogGlobal = new DutyStrategyCatalog(
        [
            new DutyStrategyProfile { StrategyId = "Moogle", DisplayName = "Moogle" }
        ]);
        Assert.True(catalogGlobal.TryGetProfile("cn_moogle", out var globalProfile));
        Assert.Equal("Moogle", globalProfile.StrategyId);
    }

    // ───────────────────────── P2 Cooperative Engine Upgrades ─────────────────────────

    [Fact]
    public void Towers_SupportsAllowedPositions_ForbiddenStatus_LiveCurrentSoakers_And16SlotCap()
    {
        const uint vulnStatus = 8888u;
        var module = new TestEncounterModule();

        // 1. allowedPositions + forbiddenStatusId
        var roleTowers = new TowerComponent(
            module,
            actionId: 51001u,
            defaultRadiusYalms: 3f,
            allowedPositions: PartyGroupHelper.SupportsMask,
            forbiddenStatusId: vulnStatus);
        var party = BuildStandardParty(selfSlot: 4); // D1 (DPS) -> disallowed by SupportsMask
        var boss = MakeActor(999UL, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 100f), isHostile: true);
        roleTowers.OnCastStarted(in boss, new ActorCastInfo { ActionId = 51001u, HasLocation = true, LocationXZ = new Vector2(96f, 100f), EndSec = 18f }, nowSec: 10f);

        var dpsWorld = new EncounterWorldView
        {
            NowSec = 11f,
            Player = party[4],
            PlayerSlot = 4,
            Party = party,
            Actors = party,
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        var sink = new RecordingMechanicSink();
        roleTowers.Emit(in dpsWorld, sink);
        Assert.Empty(sink.Goals);
        Assert.Single(sink.Hazards); // Disallowed DPS treats tower as hazard!

        // Support (MT, slot 0) with vulnStatus is ALSO forbidden via forbiddenStatusId.
        var mtParty = BuildStandardParty(selfSlot: 0);
        var mtVulnWorld = new EncounterWorldView
        {
            NowSec = 11f,
            Player = mtParty[0],
            PlayerSlot = 0,
            Party = mtParty,
            Actors = mtParty,
            Statuses = [new EncounterStatus { TargetEntityId = mtParty[0].EntityId, StatusId = vulnStatus, RemainingSec = 10f }],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        sink.Clear();
        roleTowers.Emit(in mtVulnWorld, sink);
        Assert.Empty(sink.Goals);
        Assert.Single(sink.Hazards);

        // 2. Live CurrentSoakers calculation in Update() when prioritizeInsufficient is active
        var prioTowers = new TowerComponent(module, actionId: 51002u, defaultRadiusYalms: 3f, defaultMinSoakers: 2, defaultMaxSoakers: 2, prioritizeInsufficient: true);
        prioTowers.AddTower(new TowerSpec { SourceEntityId = 101UL, PosXZ = new Vector2(90f, 100f), RadiusYalms = 3f, MinSoakers = 2, MaxSoakers = 2, ResolveAtSec = 18f });
        prioTowers.AddTower(new TowerSpec { SourceEntityId = 102UL, PosXZ = new Vector2(110f, 100f), RadiusYalms = 3f, MinSoakers = 2, MaxSoakers = 2, ResolveAtSec = 18f });

        // Place 2 allies inside Tower 0 (90,100) and 0 allies inside Tower 1 (110,100); self at (100,100).
        var liveParty = BuildStandardParty(selfSlot: 0);
        liveParty[0] = liveParty[0] with { PositionYalms = new Vector3(100f, 0f, 100f) };
        liveParty[1] = liveParty[1] with { PositionYalms = new Vector3(90f, 0f, 100f) };
        liveParty[2] = liveParty[2] with { PositionYalms = new Vector3(91f, 0f, 100f) };
        var liveWorld = new EncounterWorldView
        {
            NowSec = 11f,
            Player = liveParty[0],
            PlayerSlot = 0,
            Party = liveParty,
            Actors = liveParty,
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        prioTowers.Update(in liveWorld);
        sink.Clear();
        prioTowers.Emit(in liveWorld, sink);
        var prioSpec = Assert.Single(sink.SlotAssignments);
        // Under-soaked Tower 1 (110, 100) is promoted to Slot 0 and marked vital; full Tower 0 is non-vital.
        Assert.Equal(new Vector2(110f, 100f), prioSpec.Slots[0].AnchorXZ);
        Assert.True(prioSpec.Slots[0].IsVitalSlot);
        Assert.False(prioSpec.Slots[1].IsVitalSlot);

        // 3. 12 simultaneous towers (>8 cap) emitted and solved cleanly up to 16 slots.
        var manyTowers = new TowerComponent(module, actionId: 51003u, defaultRadiusYalms: 2.5f);
        for (var i = 0; i < 12; i++)
        {
            manyTowers.AddTower(new TowerSpec
            {
                SourceEntityId = (ulong)(200 + i),
                PosXZ = new Vector2(85f + (i * 3f), 100f),
                RadiusYalms = 2.5f,
                MinSoakers = 1,
                MaxSoakers = 1,
                ResolveAtSec = 18f
            });
        }
        sink.Clear();
        manyTowers.Emit(in liveWorld, sink);
        var manySpec = Assert.Single(sink.SlotAssignments);
        Assert.Equal(12, manySpec.SlotCount);
        Assert.Equal(new Vector2(85f + (11 * 3f), 100f), manySpec.Slots[11].AnchorXZ);

        var solver = new CombinatorialSlotSolver();
        var solved = solver.Solve(in manySpec, DutyStrategyRuntime.Default, BuildSlotMembers(liveParty, 0), nowSec: 11f);
        Assert.Equal(8, solved.AssignmentCount);
        Assert.InRange(solved.SelfSlotIndex, 0, 11);
    }

    [Fact]
    public void WildChargeComponent_SupportsRoleSplitGroupingAndForbiddenStatus()
    {
        const uint vulnStatus = 9001u;
        var module = new TestEncounterModule();
        var boss = MakeActor(999UL, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 100f), isHostile: true);

        // RoleSplit mode: carrier 0 = MT (Support), carrier 1 = D2 (DPS). Self = D1 (slot 4, G1 DPS) must match D2 (DPS) and avoid MT!
        var roleCharge = new WildChargeComponent(
            module, actionId: 52001u, halfWidthYalms: 3f, lengthYalms: 30f,
            groupingMode: PartyGroupingMode.RoleSplit, forbiddenStatusId: vulnStatus);
        var party = BuildStandardParty(selfSlot: 4); // D1
        roleCharge.OnCastStarted(in boss, new ActorCastInfo { ActionId = 52001u, TargetEntityId = party[0].EntityId, EndSec = 15f }, nowSec: 10f);
        roleCharge.OnCastStarted(in boss, new ActorCastInfo { ActionId = 52001u, TargetEntityId = party[5].EntityId, EndSec = 15f }, nowSec: 10f);

        var world = new EncounterWorldView
        {
            NowSec = 11f,
            Player = party[4],
            PlayerSlot = 4,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = party,
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        var sink = new RecordingMechanicSink();
        roleCharge.Emit(in world, sink);

        Assert.Single(sink.Goals);
        var avoidHz = Assert.Single(sink.Hazards);
        Assert.Equal(party[0].EntityId, avoidHz.OwnerEntityId); // Avoids MT (Support) charge, shares D2 (DPS) charge!

        // With forbiddenStatusId active on self, avoids ALL charges and emits no gather goal.
        var vulnWorld = world with
        {
            Statuses = [new EncounterStatus { TargetEntityId = party[4].EntityId, StatusId = vulnStatus, RemainingSec = 8f }]
        };
        sink.Clear();
        roleCharge.Emit(in vulnWorld, sink);
        Assert.Empty(sink.Goals);
        Assert.Equal(2, sink.Hazards.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StackComponents_TwoCarriersInSameLightParty_StillEmitOppositeStackHazardAndAlignSolver(bool useIcon)
    {
        var module = new TestEncounterModule();
        var boss = MakeActor(999UL, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 100f), isHostile: true);
        // Self = ST (slot 1, G2) standing at (107, 100).
        // Both random stack carriers land in G1 & Supports: MT (slot 0) at (92, 100) and H1 (slot 2) at (106, 100)!
        var party = BuildStandardParty(selfSlot: 1);
        party[0] = party[0] with { PositionYalms = new Vector3(92f, 0f, 100f) };
        party[1] = party[1] with { PositionYalms = new Vector3(107f, 0f, 100f) };
        party[2] = party[2] with { PositionYalms = new Vector3(106f, 0f, 100f) };

        EncounterComponent comp = useIcon
            ? new StackWithIconComponent(module, iconId: 300u, resolveActionId: 53001u, radiusYalms: 6f, groupingMode: PartyGroupingMode.LightParty)
            : new StackWithCastComponent(module, actionId: 53001u, radiusYalms: 6f, groupingMode: PartyGroupingMode.LightParty);

        if (useIcon)
        {
            comp.OnEventIcon(in boss, 300u, party[0].EntityId, nowSec: 10f);
            comp.OnEventIcon(in boss, 300u, party[2].EntityId, nowSec: 10f);
        }
        else
        {
            comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 53001u, TargetEntityId = party[0].EntityId, EndSec = 15f }, nowSec: 10f);
            comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 53001u, TargetEntityId = party[2].EntityId, EndSec = 15f }, nowSec: 10f);
        }

        var world = new EncounterWorldView
        {
            NowSec = 11f,
            Player = party[1],
            PlayerSlot = 1,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = party,
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        var sink = new RecordingMechanicSink();
        comp.Emit(in world, sink);

        // Must emit an opposite-stack exclusion hazard on the farther carrier (MT, slot 0) instead of dropping exclusion!
        var oppHazard = Assert.Single(sink.Hazards);
        Assert.Equal(party[0].EntityId, oppHazard.OwnerEntityId);
        Assert.Equal(6f, oppHazard.Param1);

        // SlotAssignment must align with the hazard so CombinatorialSlotSolver assigns self to H1 (slot index 1), never MT.
        var slotSpec = Assert.Single(sink.SlotAssignments);
        Assert.True(slotSpec.Slots[0].ForbiddenPartyMask.Has(1));
        Assert.False(slotSpec.Slots[1].ForbiddenPartyMask.Has(1));

        var solver = new CombinatorialSlotSolver();
        var solved = solver.Solve(in slotSpec, DutyStrategyRuntime.Default, BuildSlotMembers(party, 1), nowSec: 11f);
        Assert.Equal(1, solved.SelfSlotIndex);
    }

    // ───────────────────────── P0-4 LineStackComponent Instant Cue Activation ─────────────────────────

    [Fact]
    public void LineStackComponent_InstantCueOnEventCast_ActivatesAndTracksMultiHitMaxCasts()
    {
        const uint instantCueActionId = 26708u;
        const uint resolveActionId = 37689u;
        var module = new TestEncounterModule();
        var comp = new LineStackComponent(
            module,
            iconId: 0u,
            resolveActionId: resolveActionId,
            lengthYalms: 40f,
            halfWidthYalms: 3f,
            durationSec: 5.5f,
            castActionId: instantCueActionId,
            maxCasts: 3);

        var party = BuildStandardParty(selfSlot: 4); // D1
        var boss = MakeActor(999UL, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 92f), isHostile: true);

        // Instant cue fires ONLY OnEventCast (never OnCastStarted).
        comp.OnEventCast(in boss, new ActorCastInfo { ActionId = instantCueActionId, TargetEntityId = party[2].EntityId }, nowSec: 10.0f);
        Assert.Equal(1, comp.ActiveCount);
        Assert.Equal(3, comp.CastsRemaining);

        // Duplicate OnEventCast for same target while already active must NOT reset CastsRemaining after a resolve hit.
        comp.OnEventCast(in boss, new ActorCastInfo { ActionId = resolveActionId, TargetEntityId = party[2].EntityId }, nowSec: 15.5f);
        Assert.Equal(1, comp.ActiveCount);
        Assert.Equal(2, comp.CastsRemaining);

        comp.OnEventCast(in boss, new ActorCastInfo { ActionId = instantCueActionId, TargetEntityId = party[2].EntityId }, nowSec: 15.6f);
        Assert.Equal(2, comp.CastsRemaining);

        var world = new EncounterWorldView
        {
            NowSec = 16.0f,
            Player = party[4],
            PlayerSlot = 4,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = party,
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        var sink = new RecordingMechanicSink();
        comp.Emit(in world, sink);
        var goal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.LineStack, goal.Kind);
        Assert.Equal(party[2].EntityId, goal.TargetEntityId);

        // Remaining 2 hits decrement to 0 and clear cleanly.
        comp.OnEventCast(in boss, new ActorCastInfo { ActionId = resolveActionId, TargetEntityId = party[2].EntityId }, nowSec: 17.5f);
        Assert.Equal(1, comp.CastsRemaining);
        comp.OnEventCast(in boss, new ActorCastInfo { ActionId = resolveActionId, TargetEntityId = party[2].EntityId }, nowSec: 19.5f);
        Assert.Equal(0, comp.ActiveCount);
    }
}
