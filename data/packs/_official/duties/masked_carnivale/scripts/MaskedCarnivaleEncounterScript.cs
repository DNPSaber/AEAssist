using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.MaskedCarnivale;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 610 for duty 'masked_carnivale' (Territory 796).
/// </summary>
public sealed class MaskedCarnivaleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "masked_carnivale";
    public const uint MapTerritoryId = 796u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    // All 60 Masked Carnivale stages share concentric center (100, 100); never activate a wrong stage by position proximity.
    protected override bool AllowPositionStageFallback => false;

    public static readonly Vector2 ArenaCenter = new(100f, 100f);

    // Verified against BossModReborn Global/MaskedCarnivale/Layouts.cs and Lumina terrain-796.
    public static readonly ArenaBoundsSpec CircleSmall = ArenaBoundsSpec.Circle(ArenaCenter, 16.01379f);
    public static readonly ArenaBoundsSpec CircleBig = ArenaBoundsSpec.Circle(ArenaCenter, 24.5f);
    public static readonly ArenaBoundsSpec Layout2Corners = BuildLayout2Corners();
    public static readonly ArenaBoundsSpec LayoutBigQuad = BuildLayoutBigQuad();
    public static readonly ArenaBoundsSpec Layout4Quads = BuildLayout4Quads();

    private static ArenaBoundsSpec BuildLayout2Corners()
    {
        Span<ArenaCutout> walls = stackalloc ArenaCutout[4];
        walls[0] = ArenaCutout.Rect(new Vector2(90f, 94.75f), 5f, 0.25f);
        walls[1] = ArenaCutout.Rect(new Vector2(94.75f, 92f), 0.25f, 3.01134109f);
        walls[2] = ArenaCutout.Rect(new Vector2(110f, 94.75f), 5f, 0.25f);
        walls[3] = ArenaCutout.Rect(new Vector2(105.25f, 92f), 0.25f, 3.01134109f);
        return ArenaBoundsSpec.CustomMultiDiff(ArenaCenter, 25f, 0f, walls);
    }

    private static ArenaBoundsSpec BuildLayoutBigQuad()
    {
        Span<ArenaCutout> pillar = stackalloc ArenaCutout[1];
        pillar[0] = ArenaCutout.Rect(ArenaCenter, 4.9f, 4.9f, MathF.PI * 0.25f);
        return ArenaBoundsSpec.CustomMultiDiff(ArenaCenter, 25f, 0f, pillar);
    }

    private static ArenaBoundsSpec BuildLayout4Quads()
    {
        const float rot = MathF.PI * 0.25f;
        Span<ArenaCutout> pillars = stackalloc ArenaCutout[4];
        pillars[0] = ArenaCutout.Rect(new Vector2(110f, 110f), 1.9f, 1.9f, rot);
        pillars[1] = ArenaCutout.Rect(new Vector2(90f, 110f), 1.9f, 1.9f, rot);
        pillars[2] = ArenaCutout.Rect(new Vector2(110f, 90f), 1.9f, 1.9f, rot);
        pillars[3] = ArenaCutout.Rect(new Vector2(90f, 90f), 1.9f, 1.9f, rot);
        return ArenaBoundsSpec.CustomMultiDiff(ArenaCenter, 25f, 0f, pillars);
    }

    public MaskedCarnivaleEncounterScript()
    {
        RegisterBoss(new Stage27Module(), [0x2CF8u]);
        RegisterBoss(new Stage01Module(), [0x25BEu]);
        RegisterBoss(new Stage03Module(), [0x25D4u]);
        RegisterBoss(new Stage05Module(), [0x25CCu]);
        RegisterBoss(new Stage09Module(), [0x242Du]);
        RegisterBoss(new Stage10Module(), [0x2717u]);
        RegisterBoss(new Stage15Module(), [0x26F9u]);
        RegisterBoss(new Stage23Module(), [0x2732u]);
        RegisterBoss(new Stage28Module(), [0x2CD2u]);
        RegisterBoss(new Stage11Act1Module(), [0x2718u]);
        RegisterBoss(new Stage20Act1Module(), [0x272Au]);
        RegisterBoss(new Stage02Act1Module(), [0x25C0u]);
        RegisterBoss(new Stage04Act1Module(), [0x25C8u]);
        RegisterBoss(new Stage06Act1Module(), [0x25CDu]);
        RegisterBoss(new Stage07Act1Module(), [0x2703u]);
        RegisterBoss(new Stage12Act1Module(), [0x271Au]);
        RegisterBoss(new Stage13Act1Module(), [0x26F5u]);
        RegisterBoss(new Stage14Act1Module(), [0x271Du]);
        RegisterBoss(new Stage16Act1Module(), [0x26F2u]);
        RegisterBoss(new Stage17Act1Module(), [0x2720u]);
        RegisterBoss(new Stage18Act1Module(), [0x2724u]);
        RegisterBoss(new Stage19Act1Module(), [0x2727u]);
        RegisterBoss(new Stage21Act1Module(), [0x272Fu]);
        RegisterBoss(new Stage22Act1Module(), [0x26FCu]);
        RegisterBoss(new Stage24Act1Module(), [0x2735u]);
        RegisterBoss(new Stage25Act1Module(), [0x2678u]);
        RegisterBoss(new Stage08Act1Module(), [0x2708u]);
        RegisterBoss(new Stage26Act1Module(), [0x2C84u]);
        RegisterBoss(new Stage29Act1Module(), [0x2C5Bu]);
        RegisterBoss(new Stage30Act1Module(), [0x2C67u]);
        RegisterBoss(new Stage31Act1Module(), [0x30F5u]);
        RegisterBoss(new Stage32Act1Module(), [0x3FA5u]);
        RegisterBoss(new Stage11Act2Module(), [0x2719u]);
        RegisterBoss(new Stage20Act2Module(), [0x272Bu]);
        RegisterBoss(new Stage02Act2Module(), [0x25C1u]);
        RegisterBoss(new Stage04Act2Module(), [0x25D5u]);
        RegisterBoss(new Stage17Act2Module(), [0x2721u]);
        RegisterBoss(new Stage06Act2Module(), [0x26FFu]);
        RegisterBoss(new Stage07Act2Module(), [0x2705u]);
        RegisterBoss(new Stage08Act2Module(), [0x270Bu]);
        RegisterBoss(new Stage12Act2Module(), [0x271Bu]);
        RegisterBoss(new Stage13Act2Module(), [0x26F8u]);
        RegisterBoss(new Stage14Act2Module(), [0x271Eu]);
        RegisterBoss(new Stage16Act2Module(), [0x26F4u]);
        RegisterBoss(new Stage18Act2Module(), [0x2725u]);
        RegisterBoss(new Stage19Act2Module(), [0x2728u]);
        RegisterBoss(new Stage21Act2Module(), [0x2730u]);
        RegisterBoss(new Stage22Act2Module(), [0x26FEu]);
        RegisterBoss(new Stage24Act2Module(), [0x2736u]);
        RegisterBoss(new Stage25Act2Module(), [0x267Fu]);
        RegisterBoss(new Stage26Act2Module(), [0x2C58u]);
        RegisterBoss(new Stage29Act2Module(), [0x2C5Du]);
        RegisterBoss(new Stage30Act2Module(), [0x2C6Au]);
        RegisterBoss(new Stage31Act2Module(), [0x30F7u]);
        RegisterBoss(new Stage32Act2Module(), [0x3FA7u]);
        RegisterBoss(new Stage20Act3Module(), [0x272Cu]);
        RegisterBoss(new Stage07Act3Module(), [0x2706u]);
        RegisterBoss(new Stage24Act3Module(), [0x2739u]);
        RegisterBoss(new Stage25Act3Module(), [0x2680u]);
        RegisterBoss(new Stage30Act3Module(), [0x2C6Cu]);
    }

    private sealed class Stage27Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage27Module()
            : base(CircleBig)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage27LockUpYourSnorters/Stage27.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2CF8u, 10, isBoss: true);
            b.SimpleAoe(19258u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 19266u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class Stage01Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage01Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage01AllsWellThatStartsWell/Stage01.cs
            b.BaseArena(CircleBig);
            b.Oid(0x25BEu, 10, isBoss: true);
            b.SimpleAoe(14199u, HazardShape.Cone, 9.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage03Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage03Module()
            : base(CircleBig)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage03WaitingForGolem/Stage03.cs
            b.BaseArena(CircleBig);
            b.Oid(0x25D4u, 10, isBoss: true);
            b.SimpleAoe(14363u, HazardShape.Cone, 14f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14365u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002922u, dropActionId: 14364u));
        }
    }

    private sealed class Stage05Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage05Module()
            : base(CircleSmall)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage05TheThreepennyTurtles/Stage05.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x25CCu, 10, isBoss: true);
        }
    }

    private sealed class Stage09Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage09Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage09ToKillAMockingslime/Stage09.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x242Du, 10, isBoss: true);
            b.SimpleAoe(15057u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14265u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2006173u, dropActionId: 15057u));
        }
    }

    private sealed class Stage10Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage10Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage10ALittleKnightMusic/Stage10.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2717u, 10, isBoss: true);
            b.SimpleAoe(14722u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14728u, HazardShape.Cone, 10.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14727u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14726u, HazardShape.Cone, 9.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14725u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14721u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14720u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14719u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14724u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage15Module : EcsEncounterModule
    {
        private const uint AidBallastVisual1 = 14893u;
        // Registered as an owned visual cast in Stage15BallastComponent; waves are driven by 14893/14894/14895/14896.
        private const uint AidBallastVisual2 = 14955u;
        private const uint AidBallastWave1 = 14894u;
        private const uint AidBallastWave2 = 14895u;
        private const uint AidBallastWave3 = 14896u;
        private const uint AidSummon = 14897u;
        private const uint AidSuperstormVisual = 14971u;

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage15Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage15TheMeNobodyNodes/Stage15.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x26F9u, 10, isBoss: true);
            b.SimpleAoe(14899u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14968u, HazardShape.Cone, 7.1f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14970u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14892u, HazardShape.Circle, 12.3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14891u, HazardShape.Rect, 32.3f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14890u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidSummon, statusId: 0u, severity: 2, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Stage15BallastComponent(this));
        }

        /// <summary>
        /// Tracks Stage 15 Ballast concentric 270-degree knockback waves (14893 visual -> 14894/14895/14896):
        /// emits early concentric Cone (0..5.5y) + DonutSector (5.5..10.5y, 10.5..15.5y) telegraphs on
        /// BallastVisual1 (14893) so the solver rotates cleanly into the 90-degree rear safe wedge inside
        /// CircleSmall (r=16.014y) instead of backing into the outer electric ring.
        /// </summary>
        private sealed class Stage15BallastComponent : EncounterComponent
        {
            private const float HalfAngleRad = 135f * (MathF.PI / 180f);
            private const float SnapshotWindowSec = 0.35f;
            private const float FirstWaveDelayAfterVisualSec = 3.6f;
            private const float WaveIntervalSec = 0.6f;

            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _facingRad;
            private int _nextWave;
            private readonly float[] _waveEndSec = new float[3];
            private readonly bool[] _waveResynced = new bool[3];

            public Stage15BallastComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
                _originXZ = Vector2.Zero;
                _facingRad = 0f;
                _nextWave = 0;
                Array.Clear(_waveEndSec);
                Array.Clear(_waveResynced);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBallastVisual1);
                sink.RegisterOwnedActionId(AidBallastVisual2);
                sink.RegisterOwnedActionId(AidBallastWave1);
                sink.RegisterOwnedActionId(AidBallastWave2);
                sink.RegisterOwnedActionId(AidBallastWave3);
                sink.RegisterOwnedActionId(AidSuperstormVisual);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBallastVisual1)
                {
                    _active = true;
                    _casterId = caster.EntityId;
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _facingRad = cast.RotationRad;
                    _nextWave = 0;
                    Array.Clear(_waveResynced);
                    var visualEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f;
                    var firstEnd = visualEnd + FirstWaveDelayAfterVisualSec;
                    _waveEndSec[0] = firstEnd;
                    _waveEndSec[1] = firstEnd + WaveIntervalSec;
                    _waveEndSec[2] = firstEnd + WaveIntervalSec * 2f;
                    return;
                }

                var waveIdx = WaveIndex(cast.ActionId);
                if (waveIdx < 0)
                    return;

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.0f;
                if (!_active)
                {
                    _active = true;
                    _casterId = caster.EntityId;
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _facingRad = cast.RotationRad;
                    _nextWave = waveIdx;
                    Array.Clear(_waveResynced);
                    for (var i = waveIdx; i < 3; i++)
                        _waveEndSec[i] = endSec + (i - waveIdx) * WaveIntervalSec;
                    _waveResynced[waveIdx] = true;
                }
                else
                {
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _facingRad = cast.RotationRad;
                    _waveEndSec[waveIdx] = endSec;
                    _waveResynced[waveIdx] = true;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
                AdvanceWave(cast.ActionId, nowSec);

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
                AdvanceWave(cast.ActionId, nowSec);

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBallastVisual1 || WaveIndex(cast.ActionId) >= 0)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;
                if (_nextWave >= 3 || world.NowSec > _waveEndSec[2] + 0.5f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _nextWave >= 3)
                    return;

                var now = world.NowSec;
                if (_nextWave <= 0)
                {
                    var end0 = MathF.Max(now + 0.1f, _waveEndSec[0]);
                    var start0 = MathF.Max(now, end0 - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Cone(
                        originXZ: _originXZ,
                        facingRad: _facingRad,
                        radiusYalms: 5.5f,
                        halfAngleRad: HalfAngleRad,
                        startSec: start0,
                        endSec: end0,
                        ownerEntityId: _casterId,
                        id: AidBallastWave1,
                        dangerWeight: 2.5f,
                        actionId: AidBallastWave1));
                }

                if (_nextWave <= 1)
                {
                    var end1 = MathF.Max(now + 0.1f, _waveEndSec[1]);
                    var start1 = MathF.Max(now, end1 - SnapshotWindowSec);
                    sink.SubmitHazard(new HazardSpec
                    {
                        Id = AidBallastWave2,
                        ActionId = AidBallastWave2,
                        Shape = HazardShape.DonutSector,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = _originXZ,
                        FacingRad = _facingRad,
                        Param1 = 10.5f,
                        Param2 = 5.5f,
                        Param3 = HalfAngleRad,
                        OwnerEntityId = _casterId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = start1,
                        EndSec = end1,
                        DangerWeight = 2.5f
                    });
                }

                if (_nextWave <= 2)
                {
                    var end2 = MathF.Max(now + 0.1f, _waveEndSec[2]);
                    var start2 = MathF.Max(now, end2 - SnapshotWindowSec);
                    sink.SubmitHazard(new HazardSpec
                    {
                        Id = AidBallastWave3,
                        ActionId = AidBallastWave3,
                        Shape = HazardShape.DonutSector,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = _originXZ,
                        FacingRad = _facingRad,
                        Param1 = 15.5f,
                        Param2 = 10.5f,
                        Param3 = HalfAngleRad,
                        OwnerEntityId = _casterId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = start2,
                        EndSec = end2,
                        DangerWeight = 2.5f
                    });
                }
            }

            private void AdvanceWave(uint actionId, float nowSec)
            {
                if (!_active)
                    return;
                var idx = WaveIndex(actionId);
                if (idx < 0)
                    return;
                if (idx >= _nextWave)
                {
                    _nextWave = idx + 1;
                    if (_nextWave < 3 && !_waveResynced[_nextWave])
                        _waveEndSec[_nextWave] = MathF.Min(_waveEndSec[_nextWave], nowSec + WaveIntervalSec);
                }
                if (_nextWave >= 3)
                    Reset();
            }

            private static int WaveIndex(uint actionId) => actionId switch
            {
                AidBallastWave1 => 0,
                AidBallastWave2 => 1,
                AidBallastWave3 => 2,
                _ => -1
            };
        }
    }

    private sealed class Stage23Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage23Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage23BehemothsAndBroomsticks/Stage23.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2732u, 10, isBoss: true);
            b.SimpleAoe(15261u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15256u, HazardShape.Cone, 55.8f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15258u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 15257u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 10035u, dropActionId: 0u));
        }
    }

    private sealed class Stage28Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage28Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage28DangerousWhenDead/Stage28.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2CD2u, 10, isBoss: true);
            b.SimpleAoe(19059u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(19064u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(19067u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(19082u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 19051u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 19057u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 19084u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 19056u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 19053u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2009594u, dropActionId: 0u, inverted: true));
            ActivatePersistentComponent(new ForcedMarchComponent(this, 1958u, backwardStatusId: 1959u, leftStatusId: 1960u, rightStatusId: 1961u, marchDistanceYalms: 12f));
        }
    }

    private sealed class Stage11Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage11Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage11SomeLikeItExcruciatinglyHot/Stage11Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2718u, 10, isBoss: true);
        }
    }

    private sealed class Stage20Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage20Act1Module()
            : base(CircleBig)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage20MissTyphon/Stage20Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x272Au, 10, isBoss: true);
            b.SimpleAoe(14706u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 14704u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 14704u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class Stage02Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage02Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage02MuchAdoAboutPudding/Stage02Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x25C0u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14265u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage04Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage04Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage04GentlemanPreferSwords/Stage04Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x25C8u, 10, isBoss: true);
        }
    }

    private sealed class Stage06Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage06Act1Module()
            : base(LayoutBigQuad)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage06EyeSociety/Stage06Act1.cs
            b.BaseArena(LayoutBigQuad);
            b.Oid(0x25CDu, 10, isBoss: true);
            b.SimpleAoe(14692u, HazardShape.Cone, 42.53f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage07Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage07Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage07AChorusSlime/Stage07Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2703u, 10, isBoss: true);
        }
    }

    private sealed class Stage12Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage12Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage12ThePlantomOfTheOpera/Stage12Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x271Au, 10, isBoss: true);
        }
    }

    private sealed class Stage13Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage13Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage13BeautyAndABeast/Stage13Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x26F5u, 10, isBoss: true);
            b.SimpleAoe(14879u, HazardShape.Cone, 7.4f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage14Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage14Act1Module()
            : base(Layout2Corners)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage14BlobsInTheWoods/Stage14Act1.cs
            b.BaseArena(Layout2Corners);
            b.Oid(0x271Du, 10, isBoss: true);
        }
    }

    private sealed class Stage16Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage16Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage16SunsetBullevard/Stage16Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x26F2u, 10, isBoss: true);
        }
    }

    private sealed class Stage17Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage17Act1Module()
            : base(CircleSmall)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage17TheSwordOfMusic/Stage17Act1.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2720u, 10, isBoss: true);
            b.SimpleAoe(14760u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14759u, HazardShape.Rect, 6f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage18Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage18Act1Module()
            : base(CircleBig)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage18MidsummerNightsExplosion/Stage18Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2724u, 10, isBoss: true);
            b.SimpleAoe(15052u, HazardShape.Cone, 15f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15050u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15051u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15054u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 4f, actionId: 15055u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class Stage19Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage19Act1Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage19OnAClearDayYouCanSmellForever/Stage19Act1.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2727u, 10, isBoss: true);
            b.SimpleAoe(15075u, HazardShape.Rect, 11.775f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15074u, HazardShape.Cone, 17.775f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15076u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2009593u, dropActionId: 15076u));
        }
    }

    private sealed class Stage21Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage21Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage21ChimeraOnAHotTinRoof/Stage21Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x272Fu, 10, isBoss: true);
            b.SimpleAoe(15064u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15063u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage22Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage22Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage22HereComesTheBoom/Stage22Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x26FCu, 10, isBoss: true);
        }
    }

    private sealed class Stage24Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage24Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage24AmazingTechnicolorPitFiends/Stage24Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2735u, 10, isBoss: true);
            b.SimpleAoe(15316u, HazardShape.Cone, 5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15317u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15318u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage25Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage25Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage25DirtyRottenAzulmagia/Stage25Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2678u, 10, isBoss: true);
            b.SimpleAoe(14775u, HazardShape.Donut, 30f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14774u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14765u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14764u, HazardShape.Donut, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14763u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14767u, HazardShape.Cone, 36.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14766u, HazardShape.Rect, 51.2f, 45f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage08Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage08Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage08BombedyOfErrors/Stage08Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2708u, 10, isBoss: true);
        }
    }

    private sealed class Stage26Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage26Act1Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage26PapaMia/Stage26Act1.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2C84u, 10, isBoss: true);
            b.SimpleAoe(18687u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18686u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 18688u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage29Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage29Act1Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage29RedFraughtAndBlue/Stage29Act1.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2C5Bu, 10, isBoss: true);
            b.StayMoveStatus(960u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(18699u, HazardShape.Rect, 74f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18698u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18696u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18895u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18692u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18694u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18691u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18690u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 18689u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 18689u, 50f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage30Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage30Act1Module()
            : base(CircleSmall)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage30TheCatchOfTheSiegfried/Stage30Act1.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2C67u, 10, isBoss: true);
            b.SimpleAoe(18836u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18837u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18890u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18846u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }
    }

    private sealed class Stage31Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage31Act1Module()
            : base(CircleSmall)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage31AnythingGogos/Stage31Act1.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x30F5u, 10, isBoss: true);
            b.SimpleAoe(23110u, HazardShape.Rect, 70.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23112u, HazardShape.Cone, 50f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23101u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23105u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23098u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23100u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23102u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23103u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23115u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 23114u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23113u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23097u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }
    }

    private sealed class Stage32Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage32Act1Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage32AGoldenOpportunity/Stage32Act1.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x3FA5u, 10, isBoss: true);
            b.SimpleAoe(34455u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34446u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34450u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34448u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34449u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 34589u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34453u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34451u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34460u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 34463u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 34462u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 34460u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage11Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage11Act2Module()
            : base(Layout4Quads)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage11SomeLikeItExcruciatinglyHot/Stage11Act2.cs
            b.BaseArena(Layout4Quads);
            b.Oid(0x2719u, 10, isBoss: true);
        }
    }

    private sealed class Stage20Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage20Act2Module()
            : base(CircleSmall)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage20MissTyphon/Stage20Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x272Bu, 10, isBoss: true);
            b.SimpleAoe(14717u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14713u, HazardShape.Cone, 13.1f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14714u, HazardShape.Circle, 11.1f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14718u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14712u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage02Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage02Act2Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage02MuchAdoAboutPudding/Stage02Act2.cs
            b.BaseArena(CircleBig);
            b.Oid(0x25C1u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14265u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage04Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage04Act2Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage04GentlemanPreferSwords/Stage04Act2.cs
            b.BaseArena(CircleBig);
            b.Oid(0x25D5u, 10, isBoss: true);
            b.SimpleAoe(14366u, HazardShape.Rect, 77.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14368u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14369u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage17Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage17Act2Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage17TheSwordOfMusic/Stage17Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2721u, 10, isBoss: true);
            b.SimpleAoe(14759u, HazardShape.Rect, 6f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15047u, HazardShape.Rect, 77.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14760u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15049u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002331u, dropActionId: 15048u));
        }
    }

    private sealed class Stage06Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage06Act2Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage06EyeSociety/Stage06Act2.cs
            b.BaseArena(CircleBig);
            b.Oid(0x26FFu, 10, isBoss: true);
            b.SimpleAoe(14694u, HazardShape.Cone, 7.35f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14692u, HazardShape.Cone, 42.53f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage07Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage07Act2Module()
            : base(Layout4Quads)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage07AChorusSlime/Stage07Act2.cs
            b.BaseArena(Layout4Quads);
            b.Oid(0x2705u, 10, isBoss: true);
        }
    }

    private sealed class Stage08Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage08Act2Module()
            : base(Layout2Corners)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage08BombedyOfErrors/Stage08Act2.cs
            b.BaseArena(Layout2Corners);
            b.Oid(0x270Bu, 10, isBoss: true);
            b.SimpleAoe(14708u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14680u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage12Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage12Act2Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage12ThePlantomOfTheOpera/Stage12Act2.cs
            b.BaseArena(CircleBig);
            b.Oid(0x271Bu, 10, isBoss: true);
            b.SimpleAoe(14754u, HazardShape.Cone, 46.96f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14751u, HazardShape.Cone, 16.96f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14753u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 14752u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }
    }

    private sealed class Stage13Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage13Act2Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage13BeautyAndABeast/Stage13Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x26F8u, 10, isBoss: true);
            b.SimpleAoe(14887u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14881u, HazardShape.Rect, 42f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14889u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14888u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14884u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14880u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14882u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15045u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 14951u, invertLookAt: false));
        }
    }

    private sealed class Stage14Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage14Act2Module()
            : base(LayoutBigQuad)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage14BlobsInTheWoods/Stage14Act2.cs
            b.BaseArena(LayoutBigQuad);
            b.Oid(0x271Eu, 10, isBoss: true);
        }
    }

    private sealed class Stage16Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage16Act2Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage16SunsetBullevard/Stage16Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x26F4u, 10, isBoss: true);
            b.SimpleAoe(15268u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14871u, HazardShape.Cone, 44f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14876u, HazardShape.Cone, 44f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14872u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14686u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 4f, actionId: 14873u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new Gaze(this, 14875u, invertLookAt: false));
        }
    }

    private sealed class Stage18Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage18Act2Module()
            : base(CircleBig)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage18MidsummerNightsExplosion/Stage18Act2.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2725u, 10, isBoss: true);
            b.SimpleAoe(15052u, HazardShape.Cone, 15f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15050u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15051u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15054u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 4f, actionId: 15055u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class Stage19Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage19Act2Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage19OnAClearDayYouCanSmellForever/Stage19Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2728u, 10, isBoss: true);
            b.SimpleAoe(15075u, HazardShape.Rect, 11.775f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15074u, HazardShape.Cone, 17.775f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15076u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2009593u, dropActionId: 15076u));
            ActivatePersistentComponent(new Gaze(this, 15078u, invertLookAt: false));
        }
    }

    private sealed class Stage21Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage21Act2Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage21ChimeraOnAHotTinRoof/Stage21Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2730u, 10, isBoss: true);
            b.SimpleAoe(15079u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15080u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15064u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15081u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15063u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 2004778u, dropActionId: 15081u));
        }
    }

    private sealed class Stage22Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage22Act2Module()
            : base(CircleSmall)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage22HereComesTheBoom/Stage22Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x26FEu, 10, isBoss: true);
            b.SimpleAoe(14902u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14903u, HazardShape.Cone, 11.75f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14906u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14907u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 15040u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class Stage24Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage24Act2Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage24AmazingTechnicolorPitFiends/Stage24Act2.cs
            b.BaseArena(CircleBig);
            b.Oid(0x2736u, 10, isBoss: true);
            b.SimpleAoe(15322u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15316u, HazardShape.Cone, 5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15317u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 15319u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 15320u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15321u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage25Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage25Act2Module()
            : base(CircleBig)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage25DirtyRottenAzulmagia/Stage25Act2.cs
            b.BaseArena(CircleBig);
            b.Oid(0x267Fu, 10, isBoss: true);
            b.SimpleAoe(14764u, HazardShape.Donut, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14763u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14767u, HazardShape.Cone, 36.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14766u, HazardShape.Rect, 51.2f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage26Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage26Act2Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage26PapaMia/Stage26Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2C58u, 10, isBoss: true);
            b.SimpleAoe(18602u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 18601u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18603u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18604u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 11353u, dropActionId: 0u));
        }
    }

    private sealed class Stage29Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage29Act2Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage29RedFraughtAndBlue/Stage29Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2C5Du, 10, isBoss: true);
            b.SimpleAoe(18985u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18969u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18971u, HazardShape.Cone, 39f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18984u, HazardShape.Cone, 39f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18964u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 19028u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 19022u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18965u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 18961u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 18965u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 18961u, 50f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage30Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage30Act2Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage30TheCatchOfTheSiegfried/Stage30Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2C6Au, 10, isBoss: true);
            b.SimpleAoe(19027u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18841u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18897u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18844u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18843u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18838u, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18839u, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002331u, dropActionId: 18840u));
            ActivatePersistentComponent(new KnockbackComponent(this, 18842u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage31Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage31Act2Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage31AnythingGogos/Stage31Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x30F7u, 10, isBoss: true);
            b.StayMoveStatus(960u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(23123u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23129u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23131u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23122u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20055u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23121u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23117u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23126u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23124u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23128u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23130u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004612u, dropActionId: 23119u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 12537u, dropActionId: 0u));
        }
    }

    private sealed class Stage32Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage32Act2Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage32AGoldenOpportunity/Stage32Act2.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x3FA7u, 10, isBoss: true);
            b.SimpleAoe(34455u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34467u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34450u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34449u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34465u, HazardShape.Cross, 100f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 34589u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34453u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34451u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34460u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34468u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 34468u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 34460u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 34466u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
        }
    }

    private sealed class Stage20Act3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage20Act3Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage20MissTyphon/Stage20Act3.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x272Cu, 10, isBoss: true);
            b.SimpleAoe(14748u, HazardShape.Rect, 57.2f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14745u, HazardShape.Cone, 13.1f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14746u, HazardShape.Circle, 11.1f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14747u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14706u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 14704u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14744u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 14704u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage07Act3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage07Act3Module()
            : base(Layout2Corners)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage07AChorusSlime/Stage07Act3.cs
            b.BaseArena(Layout2Corners);
            b.Oid(0x2706u, 10, isBoss: true);
        }
    }

    private sealed class Stage24Act3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage24Act3Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage24AmazingTechnicolorPitFiends/Stage24Act3.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2739u, 10, isBoss: true);
            b.SimpleAoe(15327u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15324u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 15326u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 15325u, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 4f, actionId: 15325u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 10043u, dropActionId: 0u));
        }
    }

    private sealed class Stage25Act3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage25Act3Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage25DirtyRottenAzulmagia/Stage25Act3.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2680u, 10, isBoss: true);
            b.SimpleAoe(14771u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14773u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14775u, HazardShape.Donut, 30f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14774u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14765u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14764u, HazardShape.Donut, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14763u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14767u, HazardShape.Cone, 36.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14766u, HazardShape.Rect, 51.2f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 9857u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2009275u, dropActionId: 14771u));
        }
    }

    private sealed class Stage30Act3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage30Act3Module()
            : base(CircleSmall)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage30TheCatchOfTheSiegfried/Stage30Act3.cs
            b.BaseArena(CircleSmall);
            b.Oid(0x2C6Cu, 10, isBoss: true);
            b.SimpleAoe(19027u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18841u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18897u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18844u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18843u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18838u, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18839u, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18836u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18837u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18890u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18846u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002331u, dropActionId: 18840u));
            ActivatePersistentComponent(new KnockbackComponent(this, 18842u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }
}
