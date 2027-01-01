using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A20detector;

/// <summary>
/// ECS encounter script for San d'Oria: The Second Walk (duty 'a20detector', CFC 1058, Territory 1304).
/// </summary>
public sealed class A20detectorEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a20detector";
    public const uint MapTerritoryId = 1304u;

    private const float SnapshotWindowSec = 0.35f;
    private const float DegToRad = MathF.PI / 180f;
    private const float RadToDeg = 180f / MathF.PI;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A20detectorEncounterScript()
    {
        RegisterBoss(new A20JaggedyEaredJackModule(), [0x4875u]);
        RegisterBoss(new A21FaithboundKirinModule(), [0x493Cu]);
        RegisterBoss(new A20DetectorModule(), [0x4880u]);
        RegisterBoss(
            new A22UltimaOmegaModule(),
            [0x4919u, 0x4918u],
            triggerBounds: ArenaBoundsSpec.Rect(new Vector2(767.5f, 800f), 55f, 26f, 0f));
        RegisterBoss(new A20KrakenModule(), [0x4885u, 0x488Bu]);
        RegisterBoss(new A23KamlanautModule(), [0x48F8u]);
        RegisterBoss(new A24EaldnarcheModule(), [0x460Fu]);
    }

    private static float RoundRadToDeg(float rad, float degStep)
    {
        var deg = rad * RadToDeg;
        return MathF.Round(deg / degStep) * degStep * DegToRad;
    }

    private static Vector2 CastOriginOrCaster(in EncounterActor caster, in ActorCastInfo cast) =>
        cast.HasLocation ? cast.LocationXZ : caster.PosXZ;

    private static float ResolveEndSec(in ActorCastInfo cast, float nowSec, float fallbackSec) =>
        cast.EndSec > nowSec ? cast.EndSec : nowSec + fallbackSec;

    // -------------------------------------------------------------------------
    // Trash 1: Jaggedy-Eared Jack
    // -------------------------------------------------------------------------

    private sealed class A20JaggedyEaredJackModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20JaggedyEaredJackModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(611.44f, 804.31f), 33.19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A20Trash/A20JaggedyEaredJack.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(611.44f, 804.31f), 33.19f));
            b.Oid(0x4875u, 10, isBoss: true);
            b.SimpleAoe(43554u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    // -------------------------------------------------------------------------
    // Boss 1: Faithbound Kirin
    // -------------------------------------------------------------------------

    private sealed class A21FaithboundKirinModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A21FaithboundKirinModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-850f, 780f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A21FaithboundKirin/A21FaithboundKirin.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-850f, 780f), 29.5f));
            b.Oid(0x493Cu, 10, isBoss: true);
            b.SimpleAoe(44421u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44422u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44794u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44795u, HazardShape.Rect, 60f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44432u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44431u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44495u, HazardShape.Rect, 5f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45180u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43288u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45044u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45045u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44490u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44420u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44480u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44477u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44478u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 44491u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 44479u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new EastwindWheelComponent(this));
            ActivatePersistentComponent(new KirinArenaChangesComponent(this));
            ActivatePersistentComponent(new DeadlyHoldTowersComponent(this));
            ActivatePersistentComponent(new GenbuConcentricComponent(this));
            ActivatePersistentComponent(new WringerComponent(this));
            ActivatePersistentComponent(new StrikingSmitingComponent(this));
            ActivatePersistentComponent(new SynchronizedStrikeSmiteComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45178u, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 43287u, 6f, suppressHeadmarkerId: 101u));
        }

        private sealed class EastwindWheelComponent : EncounterComponent
        {
            private const uint AidCwVisual = 44416u;
            private const uint AidCcwVisual = 44417u;
            private const uint AidRect = 44418u;
            private const uint AidCone = 44419u;
            private const uint IconTurnRight = 501u;
            private const uint IconTurnLeft = 502u;

            private bool _rectActive;
            private bool _coneActive;
            private Vector2 _originXZ;
            private float _rectFacingRad;
            private float _coneFacingRad;
            private float _rectFirstHitSec;
            private float _rectEndSec;
            private float _coneEndSec;
            private int _rectTickCount;

            public EastwindWheelComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _rectActive = false;
                _coneActive = false;
                _originXZ = Vector2.Zero;
                _rectFacingRad = 0f;
                _coneFacingRad = 0f;
                _rectFirstHitSec = 0f;
                _rectEndSec = 0f;
                _coneEndSec = 0f;
                _rectTickCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCwVisual);
                sink.RegisterOwnedActionId(AidCcwVisual);
                sink.RegisterOwnedActionId(AidRect);
                sink.RegisterOwnedActionId(AidCone);
                sink.RegisterOwnedHeadmarkerId(IconTurnRight);
                sink.RegisterOwnedHeadmarkerId(IconTurnLeft);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                float offsetRad;
                if (cast.ActionId == AidCcwVisual)
                    offsetRad = MathF.PI * 0.25f;
                else if (cast.ActionId == AidCwVisual)
                    offsetRad = -MathF.PI * 0.25f;
                else
                    return;

                var castEnd = ResolveEndSec(in cast, nowSec, 8.0f);
                var rot = RoundRadToDeg(cast.RotationRad, 45f);
                _originXZ = CastOriginOrCaster(in caster, in cast);
                _rectFacingRad = rot;
                _coneFacingRad = MechanicsMath.NormalizeSignedAngle(rot + offsetRad);
                _rectFirstHitSec = castEnd + 0.8f;
                _rectEndSec = castEnd + 2.8f;
                _coneEndSec = castEnd + 2.8f;
                _rectTickCount = 0;
                _rectActive = true;
                _coneActive = true;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidRect)
                {
                    _rectTickCount++;
                    if (_rectTickCount >= 4)
                    {
                        _rectActive = false;
                        _rectTickCount = 0;
                    }
                }
                else if (cast.ActionId == AidCone)
                {
                    _coneActive = false;
                    if (!_rectActive)
                        _rectTickCount = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_rectActive && world.NowSec > _rectEndSec + 0.4f)
                {
                    _rectActive = false;
                    _rectTickCount = 0;
                }
                if (_coneActive && world.NowSec > _coneEndSec + 0.4f)
                {
                    _coneActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_rectActive && _rectEndSec > world.NowSec)
                {
                    var rectStart = MathF.Max(world.NowSec, _rectFirstHitSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Rect(
                        _originXZ, _rectFacingRad, 60f, 9f,
                        rectStart, _rectEndSec,
                        id: AidRect, dangerWeight: 2f, actionId: AidRect));
                }

                if (_coneActive && _coneEndSec > world.NowSec)
                {
                    var coneStart = MathF.Max(world.NowSec, _coneEndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Cone(
                        _originXZ, _coneFacingRad, 60f, MathF.PI * 0.25f,
                        coneStart, _coneEndSec,
                        id: AidCone, dangerWeight: 2f, actionId: AidCone));
                }
            }
        }

        private sealed class KirinArenaChangesComponent : EncounterComponent
        {
            private const ushort ModIdArena = 1001;
            private const short ModPrioArena = 20;
            private const uint AidMightyGrip = 44465u;
            private const uint AidSummonShijin = 44414u;
            private const uint AidWroughtArms = 44433u;
            private const uint AidVermilionFlightVisual = 44426u;
            private const uint AidArmOfPurgatoryVisual = 44796u;
            private const uint AidDoubleCast = 43286u;
            private const uint AidQuakeVisual = 45179u;
            private const uint AidStonegaIIIVisual = 45177u;

            private static readonly Vector2 BaseCenter = new(-850f, 780f);
            private static readonly Vector2 MightyGripCenter = new(-850f, 785f);

            private bool _mightyGripWarnActive;
            private float _mightyGripWarnEndSec;

            public KirinArenaChangesComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _mightyGripWarnActive = false;
                _mightyGripWarnEndSec = 0f;
                Module.ClearArenaModifier(ModIdArena);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMightyGrip);
                sink.RegisterOwnedActionId(AidSummonShijin);
                sink.RegisterOwnedActionId(AidWroughtArms);
                sink.RegisterOwnedActionId(AidVermilionFlightVisual);
                sink.RegisterOwnedActionId(AidArmOfPurgatoryVisual);
                sink.RegisterOwnedActionId(AidDoubleCast);
                sink.RegisterOwnedActionId(AidQuakeVisual);
                sink.RegisterOwnedActionId(AidStonegaIIIVisual);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                switch (mapEffect.Index)
                {
                    case 0x3E:
                        if (mapEffect.State == 0x00020001u)
                        {
                            const float a45 = MathF.PI * 0.25f;
                            const float a90 = 89.98f * DegToRad;
                            Span<ArenaCutout> cutouts =
                            [
                                ArenaCutout.Rect(new Vector2(-850f, 752.5f), 5f, 2.5f, 0f),
                                ArenaCutout.Rect(new Vector2(-830.55426f, 760.55426f), 5f, 2.5f, -a45),
                                ArenaCutout.Rect(new Vector2(-822.5f, 780f), 5f, 2.5f, -a90),
                                ArenaCutout.Rect(new Vector2(-830.55426f, 799.44574f), 2.5f, 5f, -a45),
                                ArenaCutout.Rect(new Vector2(-850f, 807.5f), 5f, 2.5f, 0f),
                                ArenaCutout.Rect(new Vector2(-869.44574f, 799.44574f), 2.5f, 5f, a45),
                                ArenaCutout.Rect(new Vector2(-877.5f, 780f), 5f, 2.5f, a90),
                                ArenaCutout.Rect(new Vector2(-869.44574f, 760.55426f), 5f, 2.5f, a45)
                            ];
                            var byakko = ArenaBoundsSpec.CustomMultiDiff(BaseCenter, 30f, 0f, cutouts);
                            Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in byakko);
                        }
                        else if (mapEffect.State == 0x00080004u)
                        {
                            Module.ClearArenaModifier(ModIdArena);
                        }
                        break;

                    case 0x46:
                        if (mapEffect.State == 0x00200010u)
                        {
                            _mightyGripWarnActive = true;
                            _mightyGripWarnEndSec = mapEffect.ObservedAtSec + 11.1f;
                        }
                        else if (mapEffect.State == 0x00020001u)
                        {
                            _mightyGripWarnActive = false;
                            var gripArena = ArenaBoundsSpec.Rect(MightyGripCenter, 12.5f, 15f, 0f);
                            Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in gripArena);
                        }
                        else if (mapEffect.State == 0x00080004u)
                        {
                            _mightyGripWarnActive = false;
                            Module.ClearArenaModifier(ModIdArena);
                        }
                        break;

                    case 0x4B:
                        if (mapEffect.State == 0x00020001u)
                        {
                            var suzaku = ArenaBoundsSpec.Rect(BaseCenter, 20f, 20f, 0f);
                            Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in suzaku);
                        }
                        else if (mapEffect.State == 0x00080004u)
                        {
                            Module.ClearArenaModifier(ModIdArena);
                        }
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_mightyGripWarnActive && world.NowSec > _mightyGripWarnEndSec + 0.5f)
                    _mightyGripWarnActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_mightyGripWarnActive || _mightyGripWarnEndSec <= world.NowSec)
                    return;

                var startSec = MathF.Max(world.NowSec, _mightyGripWarnEndSec - SnapshotWindowSec);
                // Safe interior is Rect((-850, 785), 12.5, 15) => X in [-862.5, -837.5], Z in [770, 800].
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(-862.5f, 780f), -MathF.PI * 0.5f, 25f, 35f, startSec, _mightyGripWarnEndSec, id: 444651u, dangerWeight: 3f, actionId: AidMightyGrip));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(-837.5f, 780f), MathF.PI * 0.5f, 25f, 35f, startSec, _mightyGripWarnEndSec, id: 444652u, dangerWeight: 3f, actionId: AidMightyGrip));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(-850f, 770f), MathF.PI, 25f, 13f, startSec, _mightyGripWarnEndSec, id: 444653u, dangerWeight: 3f, actionId: AidMightyGrip));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(-850f, 800f), 0f, 25f, 13f, startSec, _mightyGripWarnEndSec, id: 444654u, dangerWeight: 3f, actionId: AidMightyGrip));
            }
        }

        private sealed class DeadlyHoldTowersComponent : EncounterComponent
        {
            private const uint AidDeadlyHold1 = 44466u;
            private const uint AidDeadlyHold2 = 44928u;
            private const uint AidDeadlyHold3 = 44470u;
            private const uint AidDeadlyHold4 = 44469u;
            private const uint AidCaptivatorVisual1 = 44467u;
            private const uint AidCaptivatorVisual2 = 44929u;
            private const uint SidStandingFirm = 4618u;

            private static readonly Vector2[] TowerPositions =
            [
                new Vector2(-858f, 781f),
                new Vector2(-858f, 789f),
                new Vector2(-842f, 781f),
                new Vector2(-842f, 789f)
            ];

            private bool _active;
            private float _resolveAtSec;

            public DeadlyHoldTowersComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _resolveAtSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDeadlyHold1);
                sink.RegisterOwnedActionId(AidDeadlyHold2);
                sink.RegisterOwnedActionId(AidDeadlyHold3);
                sink.RegisterOwnedActionId(AidDeadlyHold4);
                sink.RegisterOwnedActionId(AidCaptivatorVisual1);
                sink.RegisterOwnedActionId(AidCaptivatorVisual2);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x52 && mapEffect.State == 0x00020001u)
                {
                    _active = true;
                    _resolveAtSec = mapEffect.ObservedAtSec + 11.0f;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidStandingFirm)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _resolveAtSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _resolveAtSec <= world.NowSec)
                    return;

                var forbidden = PartyBitMask.Empty;
                var party = world.Party;
                for (var i = 0; i < party.Length; i++)
                {
                    ref readonly var m = ref party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (m.Role != JobRole.Tank && !m.IsNpcBuddy && (uint)slot < 8u)
                        forbidden = forbidden.With(slot);
                }

                var selfSlot = world.PlayerSlot;
                var selfIsTank = world.Player.Role == JobRole.Tank;
                if (!selfIsTank && (uint)selfSlot < 8u)
                    forbidden = forbidden.With(selfSlot);

                var startSec = MathF.Max(world.NowSec, _resolveAtSec - SnapshotWindowSec);
                var slots = default(SlotCandidateBuffer8);
                for (var i = 0; i < 4; i++)
                {
                    var pos = TowerPositions[i];
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = pos,
                        CoreRadiusYalms = 3f,
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = forbidden,
                        IsVitalSlot = true
                    };

                    if (!selfIsTank)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            pos, 3f, startSec, _resolveAtSec,
                            id: AidDeadlyHold1 + (uint)i, dangerWeight: 4f, actionId: AidDeadlyHold1));
                    }
                }

                var allowed = PartyBitMask.All8 & ~forbidden;
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidDeadlyHold1,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = 4,
                    Slots = slots,
                    ResolveAtSec = _resolveAtSec,
                    AllowedPartyMask = allowed
                });
            }
        }

        private sealed class GenbuConcentricComponent : EncounterComponent
        {
            private const uint AidVisual = 44423u;
            private const uint AidInner = 44337u;
            private const uint AidDonut = 44424u;

            private readonly ConcentricAoeComponent _inner;
            private bool _step0Advanced;
            private bool _step1Advanced;

            public GenbuConcentricComponent(EncounterModule module) : base(module)
            {
                _inner = new ConcentricAoeComponent(module, [AidInner, AidDonut], [0f, 12f], [12f, 60f], intervalSec: 5f);
            }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _inner.Reset();
                _step0Advanced = false;
                _step1Advanced = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                _inner.RegisterOwnedIds(sink);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidInner)
                {
                    _step0Advanced = false;
                    _step1Advanced = false;
                    _inner.OnCastStarted(in caster, in cast, nowSec);
                }
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
                _inner.OnCastCancelled(in caster, in cast, nowSec);

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidInner && !_step0Advanced)
                {
                    _step0Advanced = true;
                    _inner.OnEventCast(in caster, in cast, nowSec);
                }
                else if (cast.ActionId == AidDonut && !_step1Advanced)
                {
                    _step1Advanced = true;
                    _inner.OnEventCast(in caster, in cast, nowSec);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidInner && !_step0Advanced)
                {
                    _step0Advanced = true;
                    _inner.OnEventCast(in caster, in cast, nowSec);
                }
                else if (cast.ActionId == AidDonut && !_step1Advanced)
                {
                    _step1Advanced = true;
                    _inner.OnEventCast(in caster, in cast, nowSec);
                }
            }

            public override void Update(in EncounterWorldView world) => _inner.Update(in world);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
        }

        private sealed class WringerComponent : EncounterComponent
        {
            private const uint AidWringer1 = 44434u;
            private const uint AidWringer2 = 44450u;
            private const uint AidDoubleWringer = 44445u;
            private const uint AidWringerTelegraph = 44461u;
            private const uint AidDeadWringer1 = 44439u;
            private const uint AidDeadWringer2 = 44455u;
            private const uint AidDeadWringerVisual1 = 44440u;
            private const uint AidDeadWringerVisual2 = 44456u;

            private struct WringerEntry
            {
                public bool IsDonut;
                public Vector2 OriginXZ;
                public float EndSec;
                public uint ActionId;
                public bool SyncedCast;
            }

            private readonly WringerEntry[] _entries = new WringerEntry[4];
            private int _count;

            public WringerComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWringer1);
                sink.RegisterOwnedActionId(AidWringer2);
                sink.RegisterOwnedActionId(AidDoubleWringer);
                sink.RegisterOwnedActionId(AidWringerTelegraph);
                sink.RegisterOwnedActionId(AidDeadWringer1);
                sink.RegisterOwnedActionId(AidDeadWringer2);
                sink.RegisterOwnedActionId(AidDeadWringerVisual1);
                sink.RegisterOwnedActionId(AidDeadWringerVisual2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var id = cast.ActionId;
                var pos = CastOriginOrCaster(in caster, in cast);

                if (id == AidWringerTelegraph)
                {
                    var castEnd = ResolveEndSec(in cast, nowSec, 3.0f);
                    if (_count > 0 && !_entries[0].IsDonut)
                        return;
                    AddEntry(isDonut: false, pos, castEnd + 6.5f, AidWringer1, syncedCast: false);
                    AddEntry(isDonut: true, pos, castEnd + 11.5f, AidDeadWringer1, syncedCast: false);
                    return;
                }

                if (id is AidWringer1 or AidWringer2 or AidDoubleWringer)
                {
                    var castEnd = ResolveEndSec(in cast, nowSec, id == AidDoubleWringer ? 10.0f : (id == AidWringer2 ? 2.0f : 5.0f));
                    for (var i = 0; i < _count; i++)
                    {
                        if (!_entries[i].IsDonut)
                        {
                            _entries[i].OriginXZ = pos;
                            _entries[i].EndSec = castEnd;
                            _entries[i].ActionId = id;
                            _entries[i].SyncedCast = true;
                            SortEntriesByEndSec();
                            return;
                        }
                    }
                    AddEntry(isDonut: false, pos, castEnd, id, syncedCast: true);
                    return;
                }

                if (id is AidDeadWringer1 or AidDeadWringer2)
                {
                    var castEnd = ResolveEndSec(in cast, nowSec, id == AidDeadWringer2 ? 2.0f : 5.0f);
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].IsDonut)
                        {
                            _entries[i].OriginXZ = pos;
                            _entries[i].EndSec = castEnd;
                            _entries[i].ActionId = id;
                            _entries[i].SyncedCast = true;
                            SortEntriesByEndSec();
                            return;
                        }
                    }
                    AddEntry(isDonut: true, pos, castEnd, id, syncedCast: true);
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var id = cast.ActionId;
                if (id is not (AidWringer1 or AidWringer2 or AidDoubleWringer or AidDeadWringer1 or AidDeadWringer2))
                    return;

                var isDonut = id is AidDeadWringer1 or AidDeadWringer2;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].IsDonut == isDonut)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec <= world.NowSec)
                        continue;
                    var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    var spec = e.IsDonut
                        ? HazardSpec.Donut(e.OriginXZ, 14f, 30f, startSec, e.EndSec, id: e.ActionId, dangerWeight: 2f, actionId: e.ActionId)
                        : HazardSpec.Circle(e.OriginXZ, 14f, startSec, e.EndSec, id: e.ActionId, dangerWeight: 2f, actionId: e.ActionId);
                    if (i == 0)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }
            }

            private void AddEntry(bool isDonut, Vector2 pos, float endSec, uint actionId, bool syncedCast)
            {
                if (_count >= _entries.Length)
                    return;
                _entries[_count++] = new WringerEntry
                {
                    IsDonut = isDonut,
                    OriginXZ = pos,
                    EndSec = endSec,
                    ActionId = actionId,
                    SyncedCast = syncedCast
                };
                SortEntriesByEndSec();
            }

            private void SortEntriesByEndSec()
            {
                for (var i = 1; i < _count; i++)
                {
                    var key = _entries[i];
                    var j = i - 1;
                    while (j >= 0 && _entries[j].EndSec > key.EndSec)
                    {
                        _entries[j + 1] = _entries[j];
                        j--;
                    }
                    _entries[j + 1] = key;
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_entries, index + 1, _entries, index, rem);
                _entries[--_count] = default;
            }
        }

        private sealed class StrikingSmitingComponent : EncounterComponent
        {
            private const uint OidRightArm = 0x4941u;
            private const uint OidLeftArm = 0x4942u;
            private const uint AidStrikingRight1 = 44435u;
            private const uint AidStrikingLeft1 = 44436u;
            private const uint AidStrikingRight2 = 44451u;
            private const uint AidStrikingLeft2 = 44452u;
            private const uint AidSmitingRightSeq = 44446u;
            private const uint AidSmitingLeftSeq = 44447u;
            private const uint AidStrikingRightTele = 44462u;
            private const uint AidStrikingLeftTele = 44463u;
            private const uint AidSmitingRight1 = 44441u;
            private const uint AidSmitingLeft1 = 44442u;
            private const uint AidSmitingRight2 = 44457u;
            private const uint AidSmitingLeft2 = 44458u;

            private struct CircleEntry
            {
                public float Radius;
                public Vector2 OriginXZ;
                public float EndSec;
                public uint ActionId;
                public bool SyncedCast;
            }

            private readonly CircleEntry[] _entries = new CircleEntry[4];
            private int _count;
            private bool _hasLeftArm;
            private bool _hasRightArm;
            private Vector2 _leftArmPos;
            private Vector2 _rightArmPos;

            public StrikingSmitingComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _hasLeftArm = false;
                _hasRightArm = false;
                _leftArmPos = Vector2.Zero;
                _rightArmPos = Vector2.Zero;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidStrikingRight1);
                sink.RegisterOwnedActionId(AidStrikingLeft1);
                sink.RegisterOwnedActionId(AidStrikingRight2);
                sink.RegisterOwnedActionId(AidStrikingLeft2);
                sink.RegisterOwnedActionId(AidSmitingRightSeq);
                sink.RegisterOwnedActionId(AidSmitingLeftSeq);
                sink.RegisterOwnedActionId(AidStrikingRightTele);
                sink.RegisterOwnedActionId(AidStrikingLeftTele);
                sink.RegisterOwnedActionId(AidSmitingRight1);
                sink.RegisterOwnedActionId(AidSmitingLeft1);
                sink.RegisterOwnedActionId(AidSmitingRight2);
                sink.RegisterOwnedActionId(AidSmitingLeft2);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidLeftArm)
                {
                    _hasLeftArm = true;
                    _leftArmPos = actor.PosXZ;
                }
                else if (actor.DataId == OidRightArm)
                {
                    _hasRightArm = true;
                    _rightArmPos = actor.PosXZ;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var id = cast.ActionId;
                var pos = CastOriginOrCaster(in caster, in cast);

                switch (id)
                {
                    case AidStrikingLeft1:
                    case AidSmitingLeftSeq:
                    {
                        var castEnd = ResolveEndSec(in cast, nowSec, id == AidSmitingLeftSeq ? 10.0f : 5.0f);
                        UpsertCircle(10f, pos, castEnd, id, syncedCast: true);
                        if (_hasLeftArm)
                            UpsertCircle(30f, _leftArmPos, castEnd + 5.1f, AidSmitingLeft1, syncedCast: false);
                        break;
                    }
                    case AidStrikingRight1:
                    case AidSmitingRightSeq:
                    {
                        var castEnd = ResolveEndSec(in cast, nowSec, id == AidSmitingRightSeq ? 10.0f : 5.0f);
                        UpsertCircle(10f, pos, castEnd, id, syncedCast: true);
                        if (_hasRightArm)
                            UpsertCircle(30f, _rightArmPos, castEnd + 5.1f, AidSmitingRight1, syncedCast: false);
                        break;
                    }
                    case AidStrikingLeftTele:
                    {
                        var castEnd = ResolveEndSec(in cast, nowSec, 3.0f);
                        UpsertCircle(10f, pos, castEnd + 7.0f, AidStrikingLeft2, syncedCast: false);
                        if (_hasLeftArm)
                            UpsertCircle(30f, _leftArmPos, castEnd + 5.1f, AidSmitingLeft2, syncedCast: false);
                        break;
                    }
                    case AidStrikingRightTele:
                    {
                        var castEnd = ResolveEndSec(in cast, nowSec, 3.0f);
                        UpsertCircle(10f, pos, castEnd + 7.0f, AidStrikingRight2, syncedCast: false);
                        if (_hasRightArm)
                            UpsertCircle(30f, _rightArmPos, castEnd + 5.1f, AidSmitingRight2, syncedCast: false);
                        break;
                    }
                    case AidStrikingLeft2:
                    case AidStrikingRight2:
                    {
                        var castEnd = ResolveEndSec(in cast, nowSec, 2.0f);
                        UpsertCircle(10f, pos, castEnd, id, syncedCast: true);
                        break;
                    }
                    case AidSmitingLeft1:
                    case AidSmitingRight1:
                    case AidSmitingLeft2:
                    case AidSmitingRight2:
                    {
                        var castEnd = ResolveEndSec(in cast, nowSec, id is AidSmitingLeft2 or AidSmitingRight2 ? 2.0f : 5.0f);
                        UpsertCircle(30f, pos, castEnd, id, syncedCast: true);
                        break;
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var id = cast.ActionId;
                var isSmall = id is AidStrikingLeft1 or AidStrikingLeft2 or AidStrikingRight1 or AidStrikingRight2 or AidSmitingLeftSeq or AidSmitingRightSeq;
                var isBig = id is AidSmitingLeft1 or AidSmitingLeft2 or AidSmitingRight1 or AidSmitingRight2;
                if (!isSmall && !isBig)
                    return;

                var targetRadius = isBig ? 30f : 10f;
                for (var i = 0; i < _count; i++)
                {
                    if (MathF.Abs(_entries[i].Radius - targetRadius) < 0.5f)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId == OidLeftArm)
                    {
                        _hasLeftArm = true;
                        _leftArmPos = a.PosXZ;
                    }
                    else if (a.DataId == OidRightArm)
                    {
                        _hasRightArm = true;
                        _rightArmPos = a.PosXZ;
                    }
                }

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec <= world.NowSec)
                        continue;
                    var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Circle(
                        e.OriginXZ, e.Radius, startSec, e.EndSec,
                        id: e.ActionId ^ (uint)i, dangerWeight: 2f, actionId: e.ActionId));
                }
            }

            private void UpsertCircle(float radius, Vector2 pos, float endSec, uint actionId, bool syncedCast)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (MathF.Abs(_entries[i].Radius - radius) < 0.5f)
                    {
                        if (syncedCast || !_entries[i].SyncedCast)
                        {
                            _entries[i].OriginXZ = pos;
                            _entries[i].EndSec = endSec;
                            _entries[i].ActionId = actionId;
                            _entries[i].SyncedCast = syncedCast;
                        }
                        return;
                    }
                }

                if (_count >= _entries.Length)
                    return;
                _entries[_count++] = new CircleEntry
                {
                    Radius = radius,
                    OriginXZ = pos,
                    EndSec = endSec,
                    ActionId = actionId,
                    SyncedCast = syncedCast
                };
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_entries, index + 1, _entries, index, rem);
                _entries[--_count] = default;
            }
        }

        private sealed class SynchronizedStrikeSmiteComponent : EncounterComponent
        {
            private const uint OidRightArm = 0x4941u;
            private const uint OidLeftArm = 0x4942u;
            private const uint AidVisual1 = 44437u;
            private const uint AidVisual2 = 44453u;
            private const uint AidSeqVisual = 44448u;
            private const uint AidTelegraph = 44464u;
            private const uint AidStrike1 = 44438u;
            private const uint AidStrike2 = 44454u;
            private const uint AidSequence = 44449u;
            private const uint AidSmite1 = 44443u;
            private const uint AidSmite2 = 44444u;
            private const uint AidSmite3 = 44459u;
            private const uint AidSmite4 = 44460u;
            private const uint TetherArm = 342u;

            private struct RectEntry
            {
                public float HalfWidth;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public uint ActionId;
                public ulong CasterId;
                public bool SyncedCast;
            }

            private readonly RectEntry[] _entries = new RectEntry[6];
            private int _count;
            private bool _hasLeftArm;
            private bool _hasRightArm;
            private Vector2 _leftArmPos;
            private float _leftArmFacing;
            private Vector2 _rightArmPos;
            private float _rightArmFacing;

            public SynchronizedStrikeSmiteComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _hasLeftArm = false;
                _hasRightArm = false;
                _leftArmPos = Vector2.Zero;
                _leftArmFacing = 0f;
                _rightArmPos = Vector2.Zero;
                _rightArmFacing = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual1);
                sink.RegisterOwnedActionId(AidVisual2);
                sink.RegisterOwnedActionId(AidSeqVisual);
                sink.RegisterOwnedActionId(AidTelegraph);
                sink.RegisterOwnedActionId(AidStrike1);
                sink.RegisterOwnedActionId(AidStrike2);
                sink.RegisterOwnedActionId(AidSequence);
                sink.RegisterOwnedActionId(AidSmite1);
                sink.RegisterOwnedActionId(AidSmite2);
                sink.RegisterOwnedActionId(AidSmite3);
                sink.RegisterOwnedActionId(AidSmite4);
                sink.RegisterOwnedTetherId(TetherArm);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec) => TrackArm(in actor);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var id = cast.ActionId;
                var pos = CastOriginOrCaster(in caster, in cast);

                if (id == AidTelegraph)
                {
                    var castEnd = ResolveEndSec(in cast, nowSec, 3.0f);
                    AddOrSync(5f, pos, cast.RotationRad, castEnd + 7.1f, AidStrike1, caster.EntityId, syncedCast: false);
                    return;
                }

                if (id is AidStrike1 or AidSequence)
                {
                    var castEnd = ResolveEndSec(in cast, nowSec, id == AidSequence ? 10.0f : 5.0f);
                    AddOrSync(5f, pos, cast.RotationRad, castEnd, id, caster.EntityId, syncedCast: true);
                    return;
                }

                if (id == AidStrike2)
                {
                    var castEnd = ResolveEndSec(in cast, nowSec, 2.0f);
                    AddOrSync(5f, pos, cast.RotationRad, castEnd, id, caster.EntityId, syncedCast: true);
                    if (_hasLeftArm)
                    {
                        var lOrigin = _leftArmPos - (30f * MechanicsMath.DirectionFromFacing(RoundRadToDeg(_leftArmFacing, 1f)));
                        AddOrSync(16f, lOrigin, _leftArmFacing, castEnd + 5.1f, AidSmite4, 0UL, syncedCast: false);
                    }
                    if (_hasRightArm)
                    {
                        var rOrigin = _rightArmPos - (30f * MechanicsMath.DirectionFromFacing(RoundRadToDeg(_rightArmFacing, 1f)));
                        AddOrSync(16f, rOrigin, _rightArmFacing, castEnd + 5.1f, AidSmite3, 0UL, syncedCast: false);
                    }
                    return;
                }

                if (id is AidSmite1 or AidSmite2 or AidSmite3 or AidSmite4)
                {
                    var castEnd = ResolveEndSec(in cast, nowSec, id is AidSmite3 or AidSmite4 ? 2.0f : 5.0f);
                    AddOrSync(16f, pos, cast.RotationRad, castEnd, id, caster.EntityId, syncedCast: true);
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var id = cast.ActionId;
                var isNarrow = id is AidStrike1 or AidStrike2 or AidSequence;
                var isWide = id is AidSmite1 or AidSmite2 or AidSmite3 or AidSmite4;
                if (!isNarrow && !isWide)
                    return;

                var targetHalfW = isWide ? 16f : 5f;
                for (var i = 0; i < _count; i++)
                {
                    if (MathF.Abs(_entries[i].HalfWidth - targetHalfW) < 0.5f && _entries[i].CasterId == caster.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
                for (var i = 0; i < _count; i++)
                {
                    if (MathF.Abs(_entries[i].HalfWidth - targetHalfW) < 0.5f)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                    TrackArm(in actors[i]);

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var earliestEnd = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EndSec > world.NowSec && _entries[i].EndSec < earliestEnd)
                        earliestEnd = _entries[i].EndSec;
                }

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec <= world.NowSec)
                        continue;

                    var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    var spec = HazardSpec.Rect(
                        e.OriginXZ, e.FacingRad, 60f, e.HalfWidth,
                        startSec, e.EndSec,
                        id: e.ActionId ^ ((uint)i * 31u), dangerWeight: 2f, actionId: e.ActionId);

                    if (e.EndSec <= earliestEnd + 1.5f)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }
            }

            private void TrackArm(in EncounterActor actor)
            {
                if (actor.DataId == OidLeftArm)
                {
                    _hasLeftArm = true;
                    _leftArmPos = actor.PosXZ;
                    _leftArmFacing = actor.FacingRad;
                }
                else if (actor.DataId == OidRightArm)
                {
                    _hasRightArm = true;
                    _rightArmPos = actor.PosXZ;
                    _rightArmFacing = actor.FacingRad;
                }
            }

            private void AddOrSync(float halfWidth, Vector2 origin, float facing, float endSec, uint actionId, ulong casterId, bool syncedCast)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (MathF.Abs(_entries[i].HalfWidth - halfWidth) >= 0.5f)
                        continue;
                    if (Vector2.DistanceSquared(_entries[i].OriginXZ, origin) <= 9.0f)
                    {
                        if (syncedCast || !_entries[i].SyncedCast)
                        {
                            _entries[i].OriginXZ = origin;
                            _entries[i].FacingRad = facing;
                            _entries[i].EndSec = endSec;
                            _entries[i].ActionId = actionId;
                            if (casterId != 0UL)
                                _entries[i].CasterId = casterId;
                            _entries[i].SyncedCast = syncedCast;
                        }
                        return;
                    }
                }

                if (_count >= _entries.Length)
                    return;
                _entries[_count++] = new RectEntry
                {
                    HalfWidth = halfWidth,
                    OriginXZ = origin,
                    FacingRad = facing,
                    EndSec = endSec,
                    ActionId = actionId,
                    CasterId = casterId,
                    SyncedCast = syncedCast
                };
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_entries, index + 1, _entries, index, rem);
                _entries[--_count] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Trash 2: Detector
    // -------------------------------------------------------------------------

    private sealed class A20DetectorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20DetectorModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(650f, 400f), 18.72f, 23.5f, 0f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A20Trash/A20Detector.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(650f, 400f), 18.72f, 23.5f, 0f));
            b.Oid(0x4880u, 10, isBoss: true);
            b.SimpleAoe(43559u, HazardShape.Cone, 50f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43576u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 43559u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    // -------------------------------------------------------------------------
    // Boss 2: Ultima, the Feared & Omega, the One
    // -------------------------------------------------------------------------

    private sealed class A22UltimaOmegaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A22UltimaOmegaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(800f, 800f), 20f, 23.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A22UltimaOmega/A22UltimaOmega.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(800f, 800f), 20f, 23.5f, 0f));
            b.Oid(0x4919u, 10, isBoss: true);
            b.Oid(0x4918u, 11, isBoss: true);
            b.SimpleAoe(44312u, HazardShape.Rect, 48f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44303u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44335u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44295u, HazardShape.Rect, 40f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45037u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45036u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 44305u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44331u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44315u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44335u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44303u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CitadelSiegeArenaComponent(this));
            ActivatePersistentComponent(new EnergyRayReflectComponent(this));
            ActivatePersistentComponent(new SurfaceMissileComponent(this));
            ActivatePersistentComponent(new TrajectoryProjectionComponent(this));
            ActivatePersistentComponent(new OmegaBlasterComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45192u, 6f, suppressHeadmarkerId: 466u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 2f, 0f, actionId: 44305u, iconId: 218u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 6f));
            ActivatePersistentComponent(new KnockbackComponent(this, 45190u, 25f, isRadial: false, ignoreImmunity: false, isDrawIn: true));
        }

        private sealed class CitadelSiegeArenaComponent : EncounterComponent
        {
            private const ushort ModIdArena = 2001;
            private const short ModPrioArena = 20;
            private const uint AidVisual1 = 44308u;
            private const uint AidVisual2 = 44309u;
            private const uint AidVisual3 = 44310u;
            private const uint AidVisual4 = 44311u;
            private const uint AidAntimatterVisual = 44304u;
            private const uint AidTractorBeamVisual = 44294u;
            private const uint AidTractorFieldVisual = 44306u;
            private const uint AidChemicalBombVisual = 44302u;
            private const uint AidMultiMissileVisual = 45035u;
            private const uint AidAntiPersonnelVisual = 45191u;

            private static readonly Vector2 ArenaCenter1 = new(800f, 800f);
            private static readonly Vector2 ArenaCenter2 = new(735f, 800f);
            private static readonly Vector2 EscapeAnchor = new(782f, 800f);

            private bool _escapeActive;
            private float _escapeEndSec;
            private bool _onShip2;
            private int _ship1Stage;
            private int _appliedKey;

            public CitadelSiegeArenaComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _escapeActive = false;
                _escapeEndSec = 0f;
                _onShip2 = false;
                _ship1Stage = 0;
                _appliedKey = 0;
                Module.ClearArenaModifier(ModIdArena);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual1);
                sink.RegisterOwnedActionId(AidVisual2);
                sink.RegisterOwnedActionId(AidVisual3);
                sink.RegisterOwnedActionId(AidVisual4);
                sink.RegisterOwnedActionId(AidAntimatterVisual);
                sink.RegisterOwnedActionId(AidTractorBeamVisual);
                sink.RegisterOwnedActionId(AidTractorFieldVisual);
                sink.RegisterOwnedActionId(AidChemicalBombVisual);
                sink.RegisterOwnedActionId(AidMultiMissileVisual);
                sink.RegisterOwnedActionId(AidAntiPersonnelVisual);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                switch (mapEffect.Index)
                {
                    case 0x19:
                        if (mapEffect.State == 0x00020001u)
                        {
                            _escapeActive = true;
                            _escapeEndSec = mapEffect.ObservedAtSec + 20.5f;
                            _onShip2 = false;
                            _ship1Stage = 0;
                            ApplyShip1Stage(0);
                        }
                        else if (mapEffect.State == 0x00080004u)
                        {
                            _escapeActive = false;
                            _onShip2 = true;
                            ApplyShip2();
                        }
                        break;

                    case 0x18:
                        if (mapEffect.State == 0x00020001u)
                        {
                            _ship1Stage = 1;
                            if (!_onShip2)
                                ApplyShip1Stage(1);
                        }
                        else if (mapEffect.State == 0x00200010u)
                        {
                            _ship1Stage = 2;
                            if (!_onShip2)
                                ApplyShip1Stage(2);
                        }
                        else if (mapEffect.State == 0x00800040u)
                        {
                            _ship1Stage = 3;
                            if (!_onShip2)
                                ApplyShip1Stage(3);
                        }
                        else if (mapEffect.State == 0x02000100u)
                        {
                            _ship1Stage = 4;
                        }
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var px = world.Player.PosXZ.X;
                if (px > 1f && px <= 760f)
                {
                    if (!_onShip2)
                    {
                        _onShip2 = true;
                        _escapeActive = false;
                        ApplyShip2();
                    }
                }
                else if (px >= 780f && _ship1Stage <= 3)
                {
                    if (_onShip2)
                    {
                        _onShip2 = false;
                        ApplyShip1Stage(_ship1Stage);
                    }
                }

                if (_escapeActive && world.NowSec > _escapeEndSec + 1.0f)
                    _escapeActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_escapeActive && world.Player.PosXZ.X > 780f && _escapeEndSec > world.NowSec)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = EscapeAnchor,
                        RadiusYalms = 2f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 8f,
                        StartSec = world.NowSec,
                        EndSec = _escapeEndSec,
                        DeadbandYalms = 1.5f,
                        IsMandatory = true
                    });
                }
            }

            private void ApplyShip1Stage(int stage)
            {
                var clamped = Math.Clamp(stage, 0, 3);
                var key = 1 + clamped;
                if (_appliedKey == key)
                    return;
                _appliedKey = key;
                var halfW = 20f - (5f * clamped);
                var center = ArenaCenter1 - new Vector2(5f * clamped, 0f);
                var bounds = ArenaBoundsSpec.Rect(center, halfW, 23.5f, 0f);
                Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in bounds);
            }

            private void ApplyShip2()
            {
                if (_appliedKey == 10)
                    return;
                _appliedKey = 10;
                var bounds = ArenaBoundsSpec.Rect(ArenaCenter2, 20f, 23.5f, 0f);
                Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in bounds);
            }
        }

        private sealed class EnergyRayReflectComponent : EncounterComponent
        {
            private const uint OidManaScreen2 = 0x1EBE8Bu;
            private const uint OidManaScreen3 = 0x1EBE8Cu;
            private const uint AidEnergyOrb = 44296u;
            private const uint AidManaScreen = 44297u;
            private const uint AidEnergyRay = 44338u;
            private const uint AidReflect1 = 44300u;
            private const uint AidReflect2 = 44301u;
            private const uint AidReflect3 = 44298u;
            private const uint AidReflect4 = 44299u;
            private const uint TetherReflect = 278u;

            // BMR Angle.AnglesCardinals: [0] = -90 deg (West), [1] = 0 deg (South), [2] = 180 deg (North), [3] = +90 deg (East).
            private static readonly float[] CardinalAngles =
            [
                -MathF.PI * 0.5f,
                0f,
                MathF.PI,
                MathF.PI * 0.5f
            ];

            private readonly struct ReflectRule
            {
                public readonly Vector2 InitialPos;
                public readonly Vector2 FirstPos;
                public readonly int FirstDirIdx;
                public readonly bool HasSecond;
                public readonly Vector2 SecondPos;
                public readonly int SecondDirIdx;

                public ReflectRule(Vector2 initPos, Vector2 firstPos, int firstDir, bool hasSecond, Vector2 secondPos, int secondDir)
                {
                    InitialPos = initPos;
                    FirstPos = firstPos;
                    FirstDirIdx = firstDir;
                    HasSecond = hasSecond;
                    SecondPos = secondPos;
                    SecondDirIdx = secondDir;
                }
            }

            private static readonly ReflectRule[] Rules =
            [
                new(new Vector2(755f, 816f), new Vector2(725f, 816f), 2, true, new Vector2(725f, 784f), 3),
                new(new Vector2(755f, 816f), new Vector2(745f, 816f), 2, true, new Vector2(745f, 800f), 0),
                new(new Vector2(755f, 800f), new Vector2(745f, 800f), 1, true, new Vector2(745f, 816f), 0),
                new(new Vector2(755f, 800f), new Vector2(725f, 800f), 2, true, new Vector2(725f, 784f), 3),
                new(new Vector2(820f, 784f), new Vector2(810f, 784f), 1, false, Vector2.Zero, 0),
                new(new Vector2(820f, 816f), new Vector2(810f, 816f), 2, false, Vector2.Zero, 0),
                new(new Vector2(755f, 784f), new Vector2(745f, 784f), 1, true, new Vector2(745f, 816f), 0),
                new(new Vector2(755f, 784f), new Vector2(725f, 784f), 1, true, new Vector2(725f, 800f), 3)
            ];

            private struct RayEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public float HalfWidth;
                public float EndSec;
                public uint ActionId;
            }

            private readonly RayEntry[] _rays = new RayEntry[6];
            private int _rayCount;
            private readonly ulong[] _screenIds = new ulong[8];
            private readonly Vector2[] _screenPositions = new Vector2[8];
            private int _screenCount;
            private bool _pendingReflectResolve;
            private Vector2 _pendingCasterPos;
            private float _pendingCastEndSec;

            public EnergyRayReflectComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_rays, 0, _rayCount);
                _rayCount = 0;
                Array.Clear(_screenIds, 0, _screenCount);
                Array.Clear(_screenPositions, 0, _screenCount);
                _screenCount = 0;
                _pendingReflectResolve = false;
                _pendingCasterPos = Vector2.Zero;
                _pendingCastEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidEnergyOrb);
                sink.RegisterOwnedActionId(AidManaScreen);
                sink.RegisterOwnedActionId(AidEnergyRay);
                sink.RegisterOwnedActionId(AidReflect1);
                sink.RegisterOwnedActionId(AidReflect2);
                sink.RegisterOwnedActionId(AidReflect3);
                sink.RegisterOwnedActionId(AidReflect4);
                sink.RegisterOwnedTetherId(TetherReflect);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId is OidManaScreen2 or OidManaScreen3)
                    UpsertScreen(actor.EntityId, actor.PosXZ);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId is OidManaScreen2 or OidManaScreen3)
                    RemoveScreen(actor.EntityId, actor.PosXZ);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidEnergyRay)
                    return;

                var castEnd = ResolveEndSec(in cast, nowSec, 5.0f);
                var origin = CastOriginOrCaster(in caster, in cast);
                AddRay(origin, cast.RotationRad, 40f, 8f, castEnd, AidEnergyRay);

                _pendingCasterPos = caster.PosXZ != Vector2.Zero ? caster.PosXZ : origin;
                _pendingCastEndSec = castEnd;
                _pendingReflectResolve = !TryAppendReflections(_pendingCasterPos, _pendingCastEndSec);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_rayCount == 0)
                    return;

                if (cast.ActionId is AidEnergyRay or AidReflect1 or AidReflect2 or AidReflect3 or AidReflect4)
                {
                    RemoveRayAt(0);
                    if (_rayCount == 0)
                        _pendingReflectResolve = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                _screenCount = 0;
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId is OidManaScreen2 or OidManaScreen3)
                        UpsertScreen(a.EntityId, a.PosXZ);
                }

                if (_pendingReflectResolve && _rayCount > 0)
                {
                    if (TryAppendReflections(_pendingCasterPos, _pendingCastEndSec))
                        _pendingReflectResolve = false;
                }

                for (var i = _rayCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _rays[i].EndSec + 0.45f)
                        RemoveRayAt(i);
                }
                if (_rayCount == 0)
                    _pendingReflectResolve = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _rayCount; i++)
                {
                    ref readonly var r = ref _rays[i];
                    if (r.EndSec <= world.NowSec)
                        continue;
                    var startSec = MathF.Max(world.NowSec, r.EndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Rect(
                        r.OriginXZ, r.FacingRad, r.Length, r.HalfWidth,
                        startSec, r.EndSec,
                        id: r.ActionId ^ ((uint)i * 17u), dangerWeight: 2f, actionId: r.ActionId));
                }
            }

            private bool TryAppendReflections(Vector2 casterPos, float castEndSec)
            {
                if (_screenCount == 0)
                    return false;

                for (var r = 0; r < Rules.Length; r++)
                {
                    ref readonly var rule = ref Rules[r];
                    if (Vector2.DistanceSquared(casterPos, rule.InitialPos) > 1.0f)
                        continue;

                    for (var s = 0; s < _screenCount; s++)
                    {
                        if (Vector2.DistanceSquared(_screenPositions[s], rule.FirstPos) > 1.0f)
                            continue;

                        var firstAid = rule.FirstDirIdx == 2 ? AidReflect2 : AidReflect1;
                        AddRay(rule.FirstPos, CardinalAngles[rule.FirstDirIdx], 48f, 10f, castEndSec + 0.7f, firstAid);
                        if (rule.HasSecond)
                        {
                            var secondAid = rule.SecondDirIdx == 3 ? AidReflect4 : AidReflect3;
                            AddRay(rule.SecondPos, CardinalAngles[rule.SecondDirIdx], 40f, 8f, castEndSec + 1.2f, secondAid);
                        }
                        return true;
                    }
                }
                return false;
            }

            private void UpsertScreen(ulong id, Vector2 pos)
            {
                var usePosKey = id is 0UL or 0xE0000000UL;
                for (var i = 0; i < _screenCount; i++)
                {
                    var matched = usePosKey
                        ? Vector2.DistanceSquared(_screenPositions[i], pos) <= 0.25f
                        : _screenIds[i] == id;
                    if (matched)
                    {
                        _screenPositions[i] = pos;
                        return;
                    }
                }
                if (_screenCount < _screenIds.Length)
                {
                    _screenIds[_screenCount] = id;
                    _screenPositions[_screenCount] = pos;
                    _screenCount++;
                }
            }

            private void RemoveScreen(ulong id, Vector2 pos)
            {
                var usePosKey = id is 0UL or 0xE0000000UL;
                for (var i = _screenCount - 1; i >= 0; i--)
                {
                    var matched = usePosKey
                        ? Vector2.DistanceSquared(_screenPositions[i], pos) <= 0.25f
                        : _screenIds[i] == id;
                    if (!matched)
                        continue;
                    var rem = _screenCount - i - 1;
                    if (rem > 0)
                    {
                        Array.Copy(_screenIds, i + 1, _screenIds, i, rem);
                        Array.Copy(_screenPositions, i + 1, _screenPositions, i, rem);
                    }
                    _screenCount--;
                }
            }

            private void AddRay(Vector2 origin, float facing, float length, float halfWidth, float endSec, uint actionId)
            {
                if (_rayCount >= _rays.Length)
                    return;
                _rays[_rayCount++] = new RayEntry
                {
                    OriginXZ = origin,
                    FacingRad = facing,
                    Length = length,
                    HalfWidth = halfWidth,
                    EndSec = endSec,
                    ActionId = actionId
                };
            }

            private void RemoveRayAt(int index)
            {
                var rem = _rayCount - index - 1;
                if (rem > 0)
                    Array.Copy(_rays, index + 1, _rays, index, rem);
                _rays[--_rayCount] = default;
            }
        }

        private sealed class SurfaceMissileComponent : EncounterComponent
        {
            private const uint AidVisual = 45173u;
            private const uint AidSurfaceMissile = 45174u;
            private const uint IconSurfaceMissile = 616u;

            private struct MissileEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public ulong ActorId;
                public bool SyncedCast;
            }

            private readonly MissileEntry[] _entries = new MissileEntry[16];
            private int _count;

            public SurfaceMissileComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidSurfaceMissile);
                sink.RegisterOwnedHeadmarkerId(IconSurfaceMissile);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconSurfaceMissile || _count >= _entries.Length)
                    return;

                var delay = _count < 4 ? 10.1f : (_count < 8 ? 9.2f : 8.2f);
                var rot = actor.FacingRad;
                var dir = MechanicsMath.DirectionFromFacing(RoundRadToDeg(rot, 1f));
                var origin = actor.PosXZ - (6f * dir);

                _entries[_count++] = new MissileEntry
                {
                    OriginXZ = origin,
                    FacingRad = rot,
                    EndSec = nowSec + delay,
                    ActorId = actor.EntityId != 0UL ? actor.EntityId : targetEntityId,
                    SyncedCast = false
                };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSurfaceMissile)
                    return;

                var origin = CastOriginOrCaster(in caster, in cast);
                var endSec = ResolveEndSec(in cast, nowSec, 1.0f);

                // Pass 1: match by CastLocation origin first because Helper entities are pooled across tiles.
                for (var i = 0; i < _count; i++)
                {
                    if (!_entries[i].SyncedCast && Vector2.DistanceSquared(_entries[i].OriginXZ, origin) <= 4.0f)
                    {
                        _entries[i].OriginXZ = origin;
                        _entries[i].FacingRad = cast.RotationRad;
                        _entries[i].EndSec = endSec;
                        _entries[i].ActorId = caster.EntityId;
                        _entries[i].SyncedCast = true;
                        return;
                    }
                }

                // Pass 2: fallback to matching by ActorId only when no tile origin matched.
                for (var i = 0; i < _count; i++)
                {
                    if (!_entries[i].SyncedCast && caster.EntityId != 0UL && _entries[i].ActorId == caster.EntityId)
                    {
                        _entries[i].OriginXZ = origin;
                        _entries[i].FacingRad = cast.RotationRad;
                        _entries[i].EndSec = endSec;
                        _entries[i].ActorId = caster.EntityId;
                        _entries[i].SyncedCast = true;
                        return;
                    }
                }

                if (_count < _entries.Length)
                {
                    _entries[_count++] = new MissileEntry
                    {
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        EndSec = endSec,
                        ActorId = caster.EntityId,
                        SyncedCast = true
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSurfaceMissile || _count == 0)
                    return;

                if (cast.HasLocation)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (Vector2.DistanceSquared(_entries[i].OriginXZ, cast.LocationXZ) <= 4.0f)
                        {
                            RemoveAt(i);
                            return;
                        }
                    }
                }

                for (var i = 0; i < _count; i++)
                {
                    if (caster.EntityId != 0UL && _entries[i].ActorId == caster.EntityId && _entries[i].SyncedCast)
                    {
                        RemoveAt(i);
                        return;
                    }
                }

                for (var i = 0; i < _count; i++)
                {
                    if (caster.EntityId != 0UL && _entries[i].ActorId == caster.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
                RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var maxActive = Math.Min(_count, 4);
                for (var i = 0; i < maxActive; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec <= world.NowSec)
                        continue;
                    var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.OriginXZ, e.FacingRad, 12f, 10f,
                        startSec, e.EndSec,
                        id: AidSurfaceMissile ^ ((uint)i * 29u), dangerWeight: 2f, actionId: AidSurfaceMissile));
                }

                var maxFuture = Math.Min(_count, 8);
                for (var i = maxActive; i < maxFuture; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec <= world.NowSec)
                        continue;
                    var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    var futureSpec = HazardSpec.Rect(
                        e.OriginXZ, e.FacingRad, 12f, 10f,
                        startSec, e.EndSec,
                        id: AidSurfaceMissile ^ ((uint)i * 29u), dangerWeight: 2f, actionId: AidSurfaceMissile);
                    sink.SubmitFutureHazard(in futureSpec);
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_entries, index + 1, _entries, index, rem);
                _entries[--_count] = default;
            }
        }

        private sealed class TrajectoryProjectionComponent : EncounterComponent
        {
            private const uint AidProjection = 44323u;
            private const uint AidGuidedMissile = 44324u;
            private const uint IconEast = 617u;
            private const uint IconWest = 618u;
            private const uint IconSouth = 619u;
            private const uint IconNorth = 620u;

            private struct BaitEntry
            {
                public ulong TargetId;
                public Vector2 OffsetXZ;
                public float EndSec;
            }

            private struct ActiveMissile
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly BaitEntry[] _baits = new BaitEntry[24];
            private int _baitCount;
            private readonly ActiveMissile[] _missiles = new ActiveMissile[24];
            private int _missileCount;
            private float _activationSec;

            public TrajectoryProjectionComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_baits, 0, _baitCount);
                _baitCount = 0;
                Array.Clear(_missiles, 0, _missileCount);
                _missileCount = 0;
                _activationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidProjection);
                sink.RegisterOwnedActionId(AidGuidedMissile);
                sink.RegisterOwnedHeadmarkerId(IconEast);
                sink.RegisterOwnedHeadmarkerId(IconWest);
                sink.RegisterOwnedHeadmarkerId(IconSouth);
                sink.RegisterOwnedHeadmarkerId(IconNorth);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidProjection)
                {
                    var castEnd = ResolveEndSec(in cast, nowSec, 3.5f);
                    _activationSec = castEnd + 9.8f;
                    return;
                }

                if (cast.ActionId == AidGuidedMissile)
                {
                    _baitCount = 0;
                    if (_missileCount < _missiles.Length)
                    {
                        _missiles[_missileCount++] = new ActiveMissile
                        {
                            CasterId = caster.EntityId,
                            OriginXZ = CastOriginOrCaster(in caster, in cast),
                            EndSec = ResolveEndSec(in cast, nowSec, 1.0f)
                        };
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidGuidedMissile)
                    return;

                for (var i = _missileCount - 1; i >= 0; i--)
                {
                    if (_missiles[i].CasterId == caster.EntityId)
                    {
                        RemoveMissileAt(i);
                        return;
                    }
                }
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                Vector2 offset;
                switch (iconId)
                {
                    case IconEast: offset = new Vector2(5f, 0f); break;
                    case IconWest: offset = new Vector2(-5f, 0f); break;
                    case IconSouth: offset = new Vector2(0f, 5f); break;
                    case IconNorth: offset = new Vector2(0f, -5f); break;
                    default: return;
                }

                var targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                if (targetId == 0UL)
                    return;

                var endSec = _activationSec > nowSec ? _activationSec : nowSec + 9.8f;
                for (var i = 0; i < _baitCount; i++)
                {
                    if (_baits[i].TargetId == targetId)
                    {
                        _baits[i].OffsetXZ = offset;
                        _baits[i].EndSec = endSec;
                        return;
                    }
                }

                if (_baitCount < _baits.Length)
                {
                    _baits[_baitCount++] = new BaitEntry
                    {
                        TargetId = targetId,
                        OffsetXZ = offset,
                        EndSec = endSec
                    };
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _baitCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _baits[i].EndSec + 1.0f)
                        RemoveBaitAt(i);
                }

                for (var i = _missileCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _missiles[i].EndSec + 0.4f)
                        RemoveMissileAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _baitCount; i++)
                {
                    ref readonly var b = ref _baits[i];
                    if (b.EndSec <= world.NowSec)
                        continue;

                    var isSelf = b.TargetId == selfId;
                    EncounterActor target;
                    if (isSelf)
                    {
                        if (world.Player.IsDead)
                            continue;
                        target = world.Player;
                    }
                    else if (!world.TryFindActor(b.TargetId, out target) || target.IsDead)
                    {
                        continue;
                    }

                    var startSec = MathF.Max(world.NowSec, b.EndSec - SnapshotWindowSec);
                    var center = target.PosXZ + b.OffsetXZ;
                    var spec = HazardSpec.Circle(
                        center, 6f, startSec, b.EndSec,
                        certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: b.TargetId,
                        id: AidGuidedMissile ^ unchecked((uint)b.TargetId),
                        dangerWeight: 2f,
                        actionId: AidGuidedMissile) with
                    {
                        SuppressSpatialPreemptionJitter = true
                    };
                    sink.SubmitHazard(in spec);
                }

                for (var i = 0; i < _missileCount; i++)
                {
                    ref readonly var m = ref _missiles[i];
                    if (m.EndSec <= world.NowSec)
                        continue;
                    var startSec = MathF.Max(world.NowSec, m.EndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Circle(
                        m.OriginXZ, 6f, startSec, m.EndSec,
                        certainty: HazardCertainty.DeterministicStatic,
                        id: AidGuidedMissile ^ unchecked((uint)m.CasterId) ^ (uint)i,
                        dangerWeight: 2f,
                        actionId: AidGuidedMissile));
                }
            }

            private void RemoveBaitAt(int index)
            {
                var rem = _baitCount - index - 1;
                if (rem > 0)
                    Array.Copy(_baits, index + 1, _baits, index, rem);
                _baits[--_baitCount] = default;
            }

            private void RemoveMissileAt(int index)
            {
                var rem = _missileCount - index - 1;
                if (rem > 0)
                    Array.Copy(_missiles, index + 1, _missiles, index, rem);
                _missiles[--_missileCount] = default;
            }
        }

        private sealed class OmegaBlasterComponent : EncounterComponent
        {
            private const uint AidForeToAft = 44325u;
            private const uint AidForeward = 44326u;
            private const uint AidAftToFore = 44327u;
            private const uint AidAftward = 44328u;
            private const uint AidFirst = 44329u;
            private const uint AidSecond = 44330u;

            private struct ConeEntry
            {
                public Vector2 TrueOriginXZ;
                public float FacingRad;
                public float EndSec;
                public uint ActionId;
                public ulong CasterId;
            }

            private readonly ConeEntry[] _cones = new ConeEntry[4];
            private int _count;

            public OmegaBlasterComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_cones, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidForeToAft);
                sink.RegisterOwnedActionId(AidForeward);
                sink.RegisterOwnedActionId(AidAftToFore);
                sink.RegisterOwnedActionId(AidAftward);
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidSecond);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidFirst or AidSecond) || _count >= _cones.Length)
                    return;

                var entry = new ConeEntry
                {
                    TrueOriginXZ = CastOriginOrCaster(in caster, in cast),
                    FacingRad = cast.RotationRad,
                    EndSec = ResolveEndSec(in cast, nowSec, cast.ActionId == AidFirst ? 6.5f : 8.8f),
                    ActionId = cast.ActionId,
                    CasterId = caster.EntityId
                };

                var insertIdx = _count;
                for (var i = 0; i < _count; i++)
                {
                    if (entry.EndSec < _cones[i].EndSec)
                    {
                        insertIdx = i;
                        break;
                    }
                }
                if (insertIdx < _count)
                    Array.Copy(_cones, insertIdx, _cones, insertIdx + 1, _count - insertIdx);
                _cones[insertIdx] = entry;
                _count++;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidFirst or AidSecond) || _count == 0)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_cones[i].ActionId == cast.ActionId && (caster.EntityId == 0UL || _cones[i].CasterId == caster.EntityId))
                    {
                        RemoveAt(i);
                        return;
                    }
                }
                RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _cones[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _cones[i];
                    if (c.EndSec <= world.NowSec)
                        continue;

                    // Offset simultaneous 2nd 180-deg cone by +5y along its facing so the safe seam stays navigable.
                    var origin = i == 0
                        ? c.TrueOriginXZ
                        : c.TrueOriginXZ + (5f * MechanicsMath.DirectionFromFacing(c.FacingRad));
                    var startSec = MathF.Max(world.NowSec, c.EndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Cone(
                        origin, c.FacingRad, 50f, MathF.PI * 0.5f,
                        startSec, c.EndSec,
                        id: c.ActionId ^ (uint)i, dangerWeight: 2f, actionId: c.ActionId));
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_cones, index + 1, _cones, index, rem);
                _cones[--_count] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Trash 3: Kraken & Alkyoneus
    // -------------------------------------------------------------------------

    private sealed class A20KrakenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20KrakenModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-846.53f, -856.5f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A20Trash/A20Kraken.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-846.53f, -856.5f), 29.5f));
            b.Oid(0x4885u, 10, isBoss: true);
            b.Oid(0x488Bu, 11, isBoss: true);
            b.SimpleAoe(43792u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43567u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43568u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43562u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43570u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43569u, HazardShape.Cone, 20f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43566u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 43575u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 43791u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
        }
    }

    // -------------------------------------------------------------------------
    // Boss 3: Kam'lanaut
    // -------------------------------------------------------------------------

    private sealed class A23KamlanautModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private KamlanautArenaChangesComponent? _arenaChanges;

        public A23KamlanautModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-200f, 150f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A23Kam'lanaut/A23Kam'lanaut.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-200f, 150f), 29.5f));
            b.Oid(0x48F8u, 10, isBoss: true);
            b.SimpleAoe(44209u, HazardShape.Cone, 80f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44205u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44206u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44207u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44208u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44218u, HazardShape.Rect, 120f, 6.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44203u, HazardShape.Rect, 120f, 6.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44182u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44183u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44179u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44180u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44181u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44184u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44188u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44189u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44185u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44186u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44187u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44190u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44216u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44194u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44195u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44191u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44192u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44193u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44196u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44200u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44201u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44197u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44198u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44199u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44202u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44221u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44211u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44212u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44213u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            _arenaChanges = new KamlanautArenaChangesComponent(this);
            ActivatePersistentComponent(_arenaChanges);
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 5f, actionId: 44220u, iconId: 613u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 8.3f));
            ActivatePersistentComponent(new PrincelyBlowKbComponent(this, _arenaChanges));
            ActivatePersistentComponent(new SublimeEstocComponent(this));
            ActivatePersistentComponent(new ShieldBashComponent(this, _arenaChanges));
            ActivatePersistentComponent(new StackWithCastComponent(this, 44224u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 93u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 44223u, 5f, suppressHeadmarkerId: 376u));
        }

        private sealed class KamlanautArenaChangesComponent : EncounterComponent
        {
            private const ushort ModIdArena = 3001;
            private const short ModPrioArena = 20;
            private const uint OidProvingGroundVoidzone = 0x1EBEEFu;
            private const uint AidProvingGround = 45065u;
            private const uint AidSublimeElements = 45066u;
            private const uint AidElementalBlade1 = 44177u;
            private const uint AidElementalBlade2 = 44178u;
            private const uint AidEsotericScrivening = 44210u;
            private const uint AidEsotericPalisade = 44214u;
            private const uint AidCrystallineResonance = 44215u;
            private const uint AidIllumedFacet = 44217u;
            private const uint AidEmpyrealBanishIVVisual = 44907u;

            private const float P2MainRadius = 20f;
            private const float BridgeHalfWidth = 5f;
            private const float BridgeOuterLength = 40f;
            private const float CenterHoleRadius = 5f;
            internal const float BridgeLaunchRadius = 7.5f;
            internal const float BridgeLaunchAnchorRadius = 0.6f;

            private static readonly Vector2 Center = new(-200f, 150f);
            private static readonly float[] BridgeAngles =
            [
                0f,
                120f * DegToRad,
                240f * DegToRad
            ];

            private static readonly ArenaBoundsSpec P2BridgesArenaSpec =
                ArenaBoundsSpec.FromComplexPolygon(BuildP2BridgesPolygon(withCenterHole: false));

            private static readonly ArenaBoundsSpec P2BridgesWithHoleArenaSpec =
                ArenaBoundsSpec.FromComplexPolygon(BuildP2BridgesPolygon(withCenterHole: true));

            private bool _hasCenterVoidzone;
            private bool _inPhase2;
            private bool _bridgesCollapsed;
            private bool _provingGroundCastActive;
            private Vector2 _provingGroundLoc;
            private float _provingGroundEndSec;
            private bool _donutWarnActive;
            private float _donutWarnOuterRadius;
            private float _donutWarnEndSec;
            private uint _donutWarnActionId;

            public KamlanautArenaChangesComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public bool HasActiveBridges => _inPhase2 && !_bridgesCollapsed;

            public static Vector2 FindNearestBridgeDirection(Vector2 posXZ)
            {
                var rel = posXZ - Center;
                var bestDir = new Vector2(0f, -1f);
                if (rel.LengthSquared() < 1e-4f)
                    return bestDir;

                var bestDot = float.NegativeInfinity;
                for (var i = 0; i < BridgeAngles.Length; i++)
                {
                    var (sin, cos) = MathF.SinCos(BridgeAngles[i]);
                    var dir = new Vector2(-sin, -cos);
                    var dot = Vector2.Dot(rel, dir);
                    if (dot > bestDot)
                    {
                        bestDot = dot;
                        bestDir = dir;
                    }
                }
                return bestDir;
            }

            private static ComplexPolygonArena BuildP2BridgesPolygon(bool withCenterHole)
            {
                var alpha = MathF.Asin(BridgeHalfWidth / P2MainRadius);
                var joinRadius = P2MainRadius * MathF.Cos(alpha);
                const int arcSegments = 16;
                var outerCount = BridgeAngles.Length * (4 + (arcSegments - 1));
                var outer = new Vector2[outerCount];
                var idx = 0;

                for (var i = 0; i < BridgeAngles.Length; i++)
                {
                    var theta = BridgeAngles[i];
                    var (sin, cos) = MathF.SinCos(theta);
                    var u = new Vector2(-sin, -cos);
                    var v = new Vector2(-cos, sin);

                    outer[idx++] = Center + (u * joinRadius) - (v * BridgeHalfWidth);
                    outer[idx++] = Center + (u * BridgeOuterLength) - (v * BridgeHalfWidth);
                    outer[idx++] = Center + (u * BridgeOuterLength) + (v * BridgeHalfWidth);
                    outer[idx++] = Center + (u * joinRadius) + (v * BridgeHalfWidth);

                    var nextTheta = i + 1 < BridgeAngles.Length ? BridgeAngles[i + 1] : (MathF.PI * 2f);
                    var arcStart = theta + alpha;
                    var arcEnd = nextTheta - alpha;
                    for (var s = 1; s < arcSegments; s++)
                    {
                        var phi = arcStart + ((arcEnd - arcStart) * s / arcSegments);
                        var (pSin, pCos) = MathF.SinCos(phi);
                        outer[idx++] = new Vector2(Center.X - (P2MainRadius * pSin), Center.Y - (P2MainRadius * pCos));
                    }
                }

                if (!withCenterHole)
                    return ComplexPolygonArena.Create([outer]);

                const int holeSegments = 24;
                var hole = new Vector2[holeSegments];
                for (var s = 0; s < holeSegments; s++)
                {
                    var phi = (MathF.PI * 2f) * s / holeSegments;
                    var (hSin, hCos) = MathF.SinCos(phi);
                    hole[s] = new Vector2(Center.X - (CenterHoleRadius * hSin), Center.Y - (CenterHoleRadius * hCos));
                }
                return ComplexPolygonArena.Create([outer], [hole]);
            }

            public override void Reset()
            {
                _hasCenterVoidzone = false;
                _inPhase2 = false;
                _bridgesCollapsed = false;
                _provingGroundCastActive = false;
                _provingGroundLoc = Vector2.Zero;
                _provingGroundEndSec = 0f;
                _donutWarnActive = false;
                _donutWarnOuterRadius = 0f;
                _donutWarnEndSec = 0f;
                _donutWarnActionId = 0u;
                Module.ClearArenaModifier(ModIdArena);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidProvingGround);
                sink.RegisterOwnedActionId(AidSublimeElements);
                sink.RegisterOwnedActionId(AidElementalBlade1);
                sink.RegisterOwnedActionId(AidElementalBlade2);
                sink.RegisterOwnedActionId(AidEsotericScrivening);
                sink.RegisterOwnedActionId(AidEsotericPalisade);
                sink.RegisterOwnedActionId(AidCrystallineResonance);
                sink.RegisterOwnedActionId(AidIllumedFacet);
                sink.RegisterOwnedActionId(AidEmpyrealBanishIVVisual);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidProvingGround)
                    return;

                _provingGroundCastActive = true;
                _provingGroundLoc = CastOriginOrCaster(in caster, in cast);
                _provingGroundEndSec = ResolveEndSec(in cast, nowSec, 3.0f);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidProvingGround)
                    _provingGroundCastActive = false;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidProvingGroundVoidzone && actor.RenderFlags != 256u)
                {
                    _provingGroundCastActive = false;
                    _hasCenterVoidzone = true;
                    ApplyArena();
                }
            }

            public override void OnActorRenderFlagsChanged(in EncounterActor actor, uint oldFlags, uint newFlags, float nowSec)
            {
                if (actor.DataId == OidProvingGroundVoidzone)
                {
                    var active = newFlags != 256u;
                    if (_hasCenterVoidzone != active)
                    {
                        _hasCenterVoidzone = active;
                        ApplyArena();
                    }
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidProvingGroundVoidzone && _hasCenterVoidzone)
                {
                    _hasCenterVoidzone = false;
                    ApplyArena();
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                switch (mapEffect.Index)
                {
                    case 0x00:
                        if (mapEffect.State == 0x00020001u)
                        {
                            _donutWarnActive = true;
                            _donutWarnOuterRadius = 30f;
                            _donutWarnEndSec = mapEffect.ObservedAtSec + 5.1f;
                            _donutWarnActionId = AidEsotericScrivening;
                        }
                        else if (mapEffect.State == 0x00200010u)
                        {
                            _donutWarnActive = false;
                            _inPhase2 = true;
                            _bridgesCollapsed = false;
                            ApplyArena();
                        }
                        break;

                    case 0x63:
                        if (mapEffect.State == 0x00200010u)
                        {
                            _donutWarnActive = true;
                            _donutWarnOuterRadius = 40f;
                            _donutWarnEndSec = mapEffect.ObservedAtSec + 4.3f;
                            _donutWarnActionId = AidEsotericPalisade;
                        }
                        else if (mapEffect.State == 0x00020001u)
                        {
                            _donutWarnActive = false;
                            _inPhase2 = true;
                            _bridgesCollapsed = true;
                            ApplyArena();
                        }
                        else if (mapEffect.State == 0x00080004u)
                        {
                            _donutWarnActive = false;
                            _inPhase2 = true;
                            _bridgesCollapsed = false;
                            ApplyArena();
                        }
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_provingGroundCastActive && world.NowSec > _provingGroundEndSec + 0.5f)
                    _provingGroundCastActive = false;
                if (_donutWarnActive && world.NowSec > _donutWarnEndSec + 0.5f)
                    _donutWarnActive = false;

                var foundActiveVoidzone = false;
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId == OidProvingGroundVoidzone && a.RenderFlags != 256u)
                    {
                        foundActiveVoidzone = true;
                        break;
                    }
                }
                if (_hasCenterVoidzone != foundActiveVoidzone)
                {
                    _hasCenterVoidzone = foundActiveVoidzone;
                    ApplyArena();
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_provingGroundCastActive && _provingGroundEndSec > world.NowSec)
                {
                    var startSec = MathF.Max(world.NowSec, _provingGroundEndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Circle(
                        _provingGroundLoc, 5f, startSec, _provingGroundEndSec,
                        id: AidProvingGround, dangerWeight: 2f, actionId: AidProvingGround));
                }

                if (_donutWarnActive && _donutWarnEndSec > world.NowSec)
                {
                    var startSec = MathF.Max(world.NowSec, _donutWarnEndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Donut(
                        Center, 20f, _donutWarnOuterRadius, startSec, _donutWarnEndSec,
                        id: _donutWarnActionId, dangerWeight: 3f, actionId: _donutWarnActionId));
                }
            }

            private void ApplyArena()
            {
                if (!_inPhase2)
                {
                    if (!_hasCenterVoidzone)
                    {
                        Module.ClearArenaModifier(ModIdArena);
                        return;
                    }
                    var p1Hole = ArenaBoundsSpec.CustomDiff(Center, 29.5f, 0f, Center, CenterHoleRadius);
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in p1Hole);
                    return;
                }

                if (!_bridgesCollapsed)
                {
                    var p2BridgeBounds = _hasCenterVoidzone ? P2BridgesWithHoleArenaSpec : P2BridgesArenaSpec;
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in p2BridgeBounds);
                    return;
                }

                var p2Bounds = _hasCenterVoidzone
                    ? ArenaBoundsSpec.CustomDiff(Center, P2MainRadius, 0f, Center, CenterHoleRadius)
                    : ArenaBoundsSpec.Circle(Center, P2MainRadius);
                Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in p2Bounds);
            }
        }

        private sealed class ShieldBashComponent : EncounterComponent
        {
            private const uint AidShieldBash = 44222u;
            private const float KnockbackDistance = 30f;

            private readonly KamlanautArenaChangesComponent? _arenaChanges;
            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public ShieldBashComponent(EncounterModule module, KamlanautArenaChangesComponent? arenaChanges) : base(module)
            {
                _arenaChanges = arenaChanges;
            }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
                _originXZ = Vector2.Zero;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidShieldBash);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidShieldBash)
                    return;

                _active = true;
                _casterId = caster.EntityId;
                _originXZ = CastOriginOrCaster(in caster, in cast);
                _startSec = nowSec;
                _endSec = ResolveEndSec(in cast, nowSec, 6.7f);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidShieldBash && (_casterId == 0UL || caster.EntityId == _casterId))
                    Reset();
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidShieldBash && (_casterId == 0UL || caster.EntityId == _casterId))
                    Reset();
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (_active && actor.EntityId == _casterId)
                    Reset();
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (_active && actor.EntityId == _casterId)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _endSec <= world.NowSec)
                    return;

                var startSec = _startSec > world.NowSec ? _startSec : world.NowSec;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = AidShieldBash,
                    OriginXZ = _originXZ,
                    DistanceYalms = KnockbackDistance,
                    StartSec = startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                if (_arenaChanges is { HasActiveBridges: true })
                {
                    var bridgeDir = KamlanautArenaChangesComponent.FindNearestBridgeDirection(world.Player.PosXZ);
                    var launchPos = _originXZ + (bridgeDir * KamlanautArenaChangesComponent.BridgeLaunchRadius);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = launchPos,
                        RadiusYalms = KamlanautArenaChangesComponent.BridgeLaunchAnchorRadius,
                        IsMandatory = true,
                        KnockbackDependent = true,
                        StartSec = startSec,
                        EndSec = _endSec
                    });
                }
            }
        }

        private sealed class PrincelyBlowKbComponent : EncounterComponent
        {
            private const uint AidVisual = 44219u;
            private const uint AidPrincelyBlow = 44220u;
            private const uint IconPrincelyBlow = 613u;

            private static readonly Vector2 ArenaCenter = new(-200f, 150f);

            private readonly KamlanautArenaChangesComponent? _arenaChanges;
            private readonly ulong[] _targets = new ulong[8];
            private int _targetCount;
            private float _endSec;

            public PrincelyBlowKbComponent(EncounterModule module, KamlanautArenaChangesComponent? arenaChanges) : base(module)
            {
                _arenaChanges = arenaChanges;
            }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_targets, 0, _targetCount);
                _targetCount = 0;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidPrincelyBlow);
                sink.RegisterOwnedHeadmarkerId(IconPrincelyBlow);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconPrincelyBlow)
                    return;

                var targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                if (targetId == 0UL)
                    return;

                if (_targetCount == 0)
                    _endSec = nowSec + 8.3f;

                for (var i = 0; i < _targetCount; i++)
                {
                    if (_targets[i] == targetId)
                        return;
                }
                if (_targetCount < _targets.Length)
                    _targets[_targetCount++] = targetId;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidPrincelyBlow)
                {
                    _targetCount = 0;
                    _endSec = 0f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_targetCount > 0 && world.NowSec > _endSec + 0.5f)
                {
                    _targetCount = 0;
                    _endSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targetCount == 0 || _endSec <= world.NowSec)
                    return;

                var selfId = world.Player.EntityId;
                var selfTargeted = false;
                for (var i = 0; i < _targetCount; i++)
                {
                    if (_targets[i] == selfId)
                    {
                        selfTargeted = true;
                        break;
                    }
                }
                if (!selfTargeted)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = AidPrincelyBlow,
                    OriginXZ = ArenaCenter,
                    DistanceYalms = 30f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });

                if (_arenaChanges is { HasActiveBridges: true })
                {
                    var bridgeDir = KamlanautArenaChangesComponent.FindNearestBridgeDirection(world.Player.PosXZ);
                    var launchPos = ArenaCenter + (bridgeDir * KamlanautArenaChangesComponent.BridgeLaunchRadius);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = launchPos,
                        RadiusYalms = KamlanautArenaChangesComponent.BridgeLaunchAnchorRadius,
                        IsMandatory = true,
                        KnockbackDependent = true,
                        StartSec = world.NowSec,
                        EndSec = _endSec
                    });
                }
            }
        }

        private sealed class SublimeEstocComponent : EncounterComponent
        {
            private const uint OidSublimeEstoc = 0x48FAu;
            private const ushort TimelineSublimeEstoc = 0x2488;
            private const uint AidSublimeEstoc = 44204u;

            private struct EstocEntry
            {
                public ulong ActorId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public bool SyncedCast;
            }

            private readonly EstocEntry[] _entries = new EstocEntry[16];
            private int _count;

            public SublimeEstocComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSublimeEstoc);
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (timelineId != TimelineSublimeEstoc || actor.DataId != OidSublimeEstoc || _count >= _entries.Length)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActorId == actor.EntityId && actor.EntityId != 0UL)
                    {
                        _entries[i].OriginXZ = actor.PosXZ;
                        _entries[i].FacingRad = actor.FacingRad;
                        _entries[i].EndSec = nowSec + 5.1f;
                        return;
                    }
                }

                _entries[_count++] = new EstocEntry
                {
                    ActorId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    EndSec = nowSec + 5.1f,
                    SyncedCast = false
                };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSublimeEstoc)
                    return;

                var origin = CastOriginOrCaster(in caster, in cast);
                var endSec = ResolveEndSec(in cast, nowSec, 3.0f);

                for (var i = 0; i < _count; i++)
                {
                    if ((caster.EntityId != 0UL && _entries[i].ActorId == caster.EntityId) || Vector2.DistanceSquared(_entries[i].OriginXZ, origin) <= 2.25f)
                    {
                        _entries[i].OriginXZ = origin;
                        _entries[i].FacingRad = cast.RotationRad;
                        _entries[i].EndSec = endSec;
                        _entries[i].SyncedCast = true;
                        return;
                    }
                }

                if (_count < _entries.Length)
                {
                    _entries[_count++] = new EstocEntry
                    {
                        ActorId = caster.EntityId,
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        EndSec = endSec,
                        SyncedCast = true
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSublimeEstoc)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if ((caster.EntityId != 0UL && _entries[i].ActorId == caster.EntityId) || _entries[i].EndSec <= nowSec + 0.3f)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.45f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec <= world.NowSec)
                        continue;
                    var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.OriginXZ, e.FacingRad, 40f, 2.5f,
                        startSec, e.EndSec,
                        id: AidSublimeEstoc ^ ((uint)i * 19u), dangerWeight: 2f, actionId: AidSublimeEstoc));
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_entries, index + 1, _entries, index, rem);
                _entries[--_count] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Boss 4: Eald'narche
    // -------------------------------------------------------------------------

    private sealed class A24EaldnarcheModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A24EaldnarcheModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(800f, -800f), 24f, 24f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A24Eald'narche/A24Eald'narche.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(800f, -800f), 24f, 24f));
            b.Oid(0x460Fu, 10, isBoss: true);
            b.SimpleAoe(44385u, HazardShape.Rect, 70f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44341u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44384u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44386u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44390u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44388u, HazardShape.Rect, 16f, 24f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44389u, HazardShape.Rect, 16f, 24f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44401u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44382u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44366u, HazardShape.Donut, 70f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44365u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44367u, HazardShape.Rect, 70f, 68f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44368u, HazardShape.Rect, 70f, 68f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44379u, HazardShape.Rect, 16f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 3463u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 3466u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44397u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44399u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new EaldnarcheArenaChangesComponent(this));
            ActivatePersistentComponent(new DuplicateComponent(this));
            ActivatePersistentComponent(new GaeaStreamComponent(this));
            ActivatePersistentComponent(new SleepgaComponent(this));
            ActivatePersistentComponent(new TetherComponent(this, 6u, TetherMechanicKind.StretchTether, distanceYalms: 8f));
            ActivatePersistentComponent(new KnockbackComponent(this, 44395u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 18747u, dropActionId: 0u, requireZeroRenderFlags: true));
            ActivatePersistentComponent(new StackWithIconComponent(this, 608u, 44404u, 5f, durationSec: 5.1f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 466u, 6f, durationSec: 5.1f, clearActionId: 44381u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 44400u, 5f, suppressHeadmarkerId: 376u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 44370u, iconId: 344u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [44391u, 44392u, 44393u, 44394u], [0f, 8f, 16f, 24f], [8f, 16f, 24f, 36f], intervalSec: 2f));
        }

        private sealed class EaldnarcheArenaChangesComponent : EncounterComponent
        {
            private const ushort ModIdTiles = 4001;
            private const short ModPrioTiles = 20;
            private const uint AidQuake = 44388u;
            private const uint AidFreeze = 44389u;
            private const uint AidUranosVisual = 44369u;
            private const uint AidCronosVisual1 = 44361u;
            private const uint AidCronosVisual2 = 44362u;
            private const uint AidCronosVisual3 = 44363u;
            private const uint AidCronosVisual4 = 44364u;
            private const uint AidGaeaVisual = 44371u;
            private const uint AidOmegaJavelinVisual = 44380u;
            private const uint AidEmpyrealVortexVisual2 = 44398u;
            private const uint AidExcelsior = 45120u;
            private const uint AidPhaseShift1 = 44377u;
            private const uint AidPhaseShift2 = 44334u;
            private const uint AidPhaseShift3 = 44378u;
            private const uint AidAncientTriad = 44383u;
            private const uint AidStellarBurstMarker = 44413u;
            private const uint AidStellarBurstVisual1 = 44402u;
            private const uint AidStellarBurstVisual2 = 44403u;
            private const uint IconStellarPreMarker = 23u;
            private const uint IconPhaseMarker = 210u;

            private static readonly Vector2 ArenaCenter = new(800f, -800f);

            private ushort _removedMask;

            public EaldnarcheArenaChangesComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _removedMask = 0;
                Module.ClearArenaModifier(ModIdTiles);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidUranosVisual);
                sink.RegisterOwnedActionId(AidCronosVisual1);
                sink.RegisterOwnedActionId(AidCronosVisual2);
                sink.RegisterOwnedActionId(AidCronosVisual3);
                sink.RegisterOwnedActionId(AidCronosVisual4);
                sink.RegisterOwnedActionId(AidGaeaVisual);
                sink.RegisterOwnedActionId(AidOmegaJavelinVisual);
                sink.RegisterOwnedActionId(AidEmpyrealVortexVisual2);
                sink.RegisterOwnedActionId(AidExcelsior);
                sink.RegisterOwnedActionId(AidPhaseShift1);
                sink.RegisterOwnedActionId(AidPhaseShift2);
                sink.RegisterOwnedActionId(AidPhaseShift3);
                sink.RegisterOwnedActionId(AidAncientTriad);
                sink.RegisterOwnedActionId(AidStellarBurstMarker);
                sink.RegisterOwnedActionId(AidStellarBurstVisual1);
                sink.RegisterOwnedActionId(AidStellarBurstVisual2);
                sink.RegisterOwnedHeadmarkerId(IconStellarPreMarker);
                sink.RegisterOwnedHeadmarkerId(IconPhaseMarker);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index is < 0x1A or > 0x22)
                    return;

                var tile = mapEffect.Index - 0x1A;
                var bit = (ushort)(1 << tile);
                switch (mapEffect.State)
                {
                    case 0x02000004u:
                    case 0x00040004u:
                        if ((_removedMask & bit) == 0)
                        {
                            _removedMask |= bit;
                            UpdateArena();
                        }
                        break;

                    case 0x01000001u:
                    case 0x04000001u:
                    case 0x00200001u:
                        if ((_removedMask & bit) != 0)
                        {
                            _removedMask &= (ushort)~bit;
                            UpdateArena();
                        }
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidQuake or AidFreeze))
                    return;

                var origin = CastOriginOrCaster(in caster, in cast);
                var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                var sideAxis = new Vector2(dir.Y, -dir.X);
                var changed = false;

                for (var i = 0; i < 9; i++)
                {
                    var center = new Vector2(784f + ((i % 3) * 16f), -816f + ((i / 3) * 16f));
                    var rel = center - origin;
                    var forward = Vector2.Dot(rel, dir);
                    var side = MathF.Abs(Vector2.Dot(rel, sideAxis));
                    if (forward >= -0.05f && forward <= 16.05f && side <= 24.05f)
                    {
                        var bit = (ushort)(1 << i);
                        if ((_removedMask & bit) == 0)
                        {
                            _removedMask |= bit;
                            changed = true;
                        }
                    }
                }

                if (changed)
                    UpdateArena();
            }

            private void UpdateArena()
            {
                var count = 0;
                for (var i = 0; i < 9; i++)
                {
                    if ((_removedMask & (1 << i)) != 0)
                        count++;
                }

                // Match BMR transition guard: skip transient 2- or 3-tile mid-swap states.
                if (count is 2 or 3)
                    return;

                if (count == 0)
                {
                    Module.ClearArenaModifier(ModIdTiles);
                    return;
                }

                Span<ArenaCutout> cutouts = stackalloc ArenaCutout[9];
                var n = 0;
                for (var i = 0; i < 9; i++)
                {
                    if ((_removedMask & (1 << i)) == 0)
                        continue;
                    var center = new Vector2(784f + ((i % 3) * 16f), -816f + ((i / 3) * 16f));
                    cutouts[n++] = ArenaCutout.Rect(center, 8f, 8f, 0f);
                }

                var arena = ArenaBoundsSpec.CustomMultiDiff(ArenaCenter, 24f, 24f, cutouts[..n]);
                Module.SetArenaModifier(ModIdTiles, ModPrioTiles, ArenaModifierOp.ReplaceOuter, in arena);
            }
        }

        private sealed class DuplicateComponent : EncounterComponent
        {
            private const uint AidVisionsOfParadise = 44405u;
            private const uint AidDuplicate2 = 44406u;
            private const uint AidDuplicateVisual = 44407u;
            private const uint AidDuplicate1 = 44408u;
            private const uint TetherDuplicate = 352u;

            private static readonly (int Dr, int Dc)[] PlusOffsets =
            [
                (0, 0),
                (-1, 0),
                (1, 0),
                (0, -1),
                (0, 1)
            ];

            private struct TileAoe
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public uint ActionId;
                public bool FromCast;
            }

            private readonly TileAoe[] _entries = new TileAoe[16];
            private int _count;
            private bool _phase2;

            public DuplicateComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _phase2 = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisionsOfParadise);
                sink.RegisterOwnedActionId(AidDuplicate2);
                sink.RegisterOwnedActionId(AidDuplicateVisual);
                sink.RegisterOwnedActionId(AidDuplicate1);
                sink.RegisterOwnedTetherId(TetherDuplicate);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                var index = mapEffect.Index;
                var state = mapEffect.State;

                if (index == 0x24 && state == 0x00200040u)
                {
                    _phase2 = true;
                    return;
                }

                if (index is >= 0x2C and <= 0x34)
                {
                    if ((!_phase2 && state == 0x00020001u) || (_phase2 && state == 0x00080010u))
                    {
                        var tile = index - 0x2C;
                        AddPlusPattern(tile / 3, tile % 3, mapEffect.ObservedAtSec + (_phase2 ? 11.1f : 10.4f));
                    }
                    return;
                }

                if (index is >= 0x35 and <= 0x3D)
                {
                    if (!_phase2)
                    {
                        _phase2 = true;
                        ClearPreShiftPhase1Entries();
                    }

                    var tile = index - 0x35;
                    if (state == 0x00080010u)
                        AddPlusPattern(tile / 3, tile % 3, mapEffect.ObservedAtSec + 11.1f);
                    else if (state == 0x00020001u)
                        AddTile(tile / 3, tile % 3, mapEffect.ObservedAtSec + 7.8f, AidDuplicate1);
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVisionsOfParadise)
                {
                    if (!_phase2)
                    {
                        _phase2 = true;
                        ClearPreShiftPhase1Entries();
                    }
                    return;
                }

                if (cast.ActionId is not (AidDuplicate1 or AidDuplicate2))
                    return;

                var origin = CastOriginOrCaster(in caster, in cast);
                var endSec = ResolveEndSec(in cast, nowSec, cast.ActionId == AidDuplicate2 ? 1.0f : 0.7f);

                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_entries[i].OriginXZ, origin) <= 2.25f)
                    {
                        _entries[i].OriginXZ = origin;
                        _entries[i].FacingRad = cast.RotationRad;
                        _entries[i].EndSec = endSec;
                        _entries[i].ActionId = cast.ActionId;
                        _entries[i].FromCast = true;
                        return;
                    }
                }

                if (_count < _entries.Length)
                {
                    _entries[_count++] = new TileAoe
                    {
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        EndSec = endSec,
                        ActionId = cast.ActionId,
                        FromCast = true
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidDuplicate1 or AidDuplicate2))
                    return;

                var origin = CastOriginOrCaster(in caster, in cast);
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_entries[i].OriginXZ, origin) <= 2.25f || _entries[i].EndSec <= nowSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.45f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec <= world.NowSec)
                        continue;
                    var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.OriginXZ, e.FacingRad, 16f, 8f,
                        startSec, e.EndSec,
                        id: e.ActionId ^ ((uint)i * 23u), dangerWeight: 2f, actionId: e.ActionId));
                }
            }

            private void AddPlusPattern(int row, int col, float endSec)
            {
                var aid = _phase2 ? AidDuplicate2 : AidDuplicate1;
                for (var i = 0; i < PlusOffsets.Length; i++)
                {
                    var nr = row + PlusOffsets[i].Dr;
                    var nc = col + PlusOffsets[i].Dc;
                    if ((uint)nr < 3u && (uint)nc < 3u)
                        AddTile(nr, nc, endSec, aid);
                }
            }

            private void AddTile(int row, int col, float endSec, uint actionId)
            {
                var origin = new Vector2(784f + (col * 16f), -816f + (row * 16f) - 8f);
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_entries[i].OriginXZ, origin) <= 1.0f && MathF.Abs(_entries[i].EndSec - endSec) <= 1.5f)
                        return;
                }
                if (_count >= _entries.Length)
                    return;

                _entries[_count++] = new TileAoe
                {
                    OriginXZ = origin,
                    FacingRad = 0f,
                    EndSec = endSec,
                    ActionId = actionId,
                    FromCast = false
                };
            }

            private void ClearPreShiftPhase1Entries()
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (!_entries[i].FromCast && _entries[i].ActionId == AidDuplicate1)
                        RemoveAt(i);
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_entries, index + 1, _entries, index, rem);
                _entries[--_count] = default;
            }
        }

        private sealed class GaeaStreamComponent : EncounterComponent
        {
            private const uint AidFirst = 44372u;
            private const uint AidRest = 44373u;
            private const float StepDistance = 4f;
            private const float StepIntervalSec = 2.1f;
            private const int TotalSteps = 6;
            private const int MaxFutureSteps = 2;

            private struct StreamLine
            {
                public uint WaveId;
                public Vector2 NextOriginXZ;
                public Vector2 DirXZ;
                public float FacingRad;
                public float NextHitSec;
                public int ExplosionsLeft;
            }

            private readonly StreamLine[] _lines = new StreamLine[8];
            private int _count;
            private uint _seq = 1u;

            public GaeaStreamComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_lines, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFirst)
                {
                    if (_count >= _lines.Length)
                        return;
                    var origin = CastOriginOrCaster(in caster, in cast);
                    var dir = MechanicsMath.DirectionFromFacing(RoundRadToDeg(cast.RotationRad, 1f));
                    _lines[_count++] = new StreamLine
                    {
                        WaveId = AidFirst ^ (_seq++ * 2654435761u),
                        NextOriginXZ = origin,
                        DirXZ = dir,
                        FacingRad = cast.RotationRad,
                        NextHitSec = ResolveEndSec(in cast, nowSec, 4.0f),
                        ExplosionsLeft = TotalSteps
                    };
                    return;
                }

                if (cast.ActionId == AidRest)
                {
                    var origin = CastOriginOrCaster(in caster, in cast);
                    var hitSec = ResolveEndSec(in cast, nowSec, 2.0f);
                    for (var i = 0; i < _count; i++)
                    {
                        if (Vector2.DistanceSquared(_lines[i].NextOriginXZ, origin) <= 2.25f)
                        {
                            _lines[i].NextOriginXZ = origin;
                            _lines[i].FacingRad = cast.RotationRad;
                            _lines[i].NextHitSec = hitSec;
                            return;
                        }
                    }

                    if (_count < _lines.Length)
                    {
                        var dir = MechanicsMath.DirectionFromFacing(RoundRadToDeg(cast.RotationRad, 1f));
                        _lines[_count++] = new StreamLine
                        {
                            WaveId = AidRest ^ (_seq++ * 2654435761u),
                            NextOriginXZ = origin,
                            DirXZ = dir,
                            FacingRad = cast.RotationRad,
                            NextHitSec = hitSec,
                            ExplosionsLeft = 1
                        };
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidFirst or AidRest))
                    return;

                var pos = CastOriginOrCaster(in caster, in cast);
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_lines[i].NextOriginXZ, pos) > 2.25f)
                        continue;

                    _lines[i].ExplosionsLeft--;
                    if (_lines[i].ExplosionsLeft <= 0)
                    {
                        RemoveAt(i);
                    }
                    else
                    {
                        _lines[i].NextOriginXZ = pos + (_lines[i].DirXZ * StepDistance);
                        _lines[i].NextHitSec = nowSec + StepIntervalSec;
                    }
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lines[i].NextHitSec + (StepIntervalSec * 2f))
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var line = ref _lines[i];
                    if (line.ExplosionsLeft <= 0)
                        continue;

                    var curAid = line.ExplosionsLeft < TotalSteps ? AidRest : AidFirst;
                    if (line.NextHitSec > world.NowSec)
                    {
                        var startSec = MathF.Max(world.NowSec, line.NextHitSec - SnapshotWindowSec);
                        sink.SubmitHazard(HazardSpec.Rect(
                            line.NextOriginXZ, line.FacingRad, 4f, 12f,
                            startSec, line.NextHitSec,
                            id: line.WaveId, dangerWeight: 2f, actionId: curAid));
                    }

                    var futureCount = Math.Min(MaxFutureSteps, line.ExplosionsLeft - 1);
                    for (var step = 1; step <= futureCount; step++)
                    {
                        var hitSec = line.NextHitSec + (StepIntervalSec * step);
                        if (hitSec <= world.NowSec)
                            continue;
                        var startSec = MathF.Max(world.NowSec, hitSec - SnapshotWindowSec);
                        var nextPos = line.NextOriginXZ + (line.DirXZ * (StepDistance * step));
                        var futureSpec = HazardSpec.Rect(
                            nextPos, line.FacingRad, 4f, 12f,
                            startSec, hitSec,
                            id: unchecked(line.WaveId + (uint)step), dangerWeight: 2f, actionId: AidRest);
                        sink.SubmitFutureHazard(in futureSpec);
                    }
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_lines, index + 1, _lines, index, rem);
                _lines[--_count] = default;
            }
        }

        private sealed class SleepgaComponent : EncounterComponent
        {
            private const uint OidBoss = 0x460Fu;
            private const uint AidWarpVisual2 = 44374u;
            private const uint AidWarpVisual1 = 44375u;
            private const uint AidSleepga = 44376u;

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;
            private bool _hasBossSnapshot;
            private Vector2 _bossPosXZ;
            private float _bossFacingRad;

            public SleepgaComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _originXZ = Vector2.Zero;
                _facingRad = 0f;
                _endSec = 0f;
                _hasBossSnapshot = false;
                _bossPosXZ = Vector2.Zero;
                _bossFacingRad = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWarpVisual2);
                sink.RegisterOwnedActionId(AidWarpVisual1);
                sink.RegisterOwnedActionId(AidSleepga);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidBoss)
                {
                    _hasBossSnapshot = true;
                    _bossPosXZ = actor.PosXZ;
                    _bossFacingRad = actor.FacingRad;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (caster.DataId == OidBoss)
                {
                    _hasBossSnapshot = true;
                    _bossPosXZ = caster.PosXZ;
                    _bossFacingRad = caster.FacingRad;
                }

                if (cast.ActionId == AidWarpVisual1)
                {
                    var posDiff = !_hasBossSnapshot || Vector2.DistanceSquared(caster.PosXZ, _bossPosXZ) > 0.01f;
                    var rotDiff = !_hasBossSnapshot || MathF.Abs(MechanicsMath.AngleDelta(cast.RotationRad, _bossFacingRad)) > 0.01f;
                    if (posDiff && rotDiff)
                    {
                        var castEnd = ResolveEndSec(in cast, nowSec, 4.0f);
                        _active = true;
                        _originXZ = CastOriginOrCaster(in caster, in cast);
                        _facingRad = cast.RotationRad;
                        _endSec = castEnd + 6.5f;
                    }
                    return;
                }

                if (cast.ActionId == AidSleepga)
                {
                    _active = true;
                    _originXZ = CastOriginOrCaster(in caster, in cast);
                    _facingRad = cast.RotationRad;
                    _endSec = ResolveEndSec(in cast, nowSec, 3.0f);
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSleepga)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (world.HasPrimaryBoss && world.PrimaryBoss.DataId == OidBoss)
                {
                    _hasBossSnapshot = true;
                    _bossPosXZ = world.PrimaryBoss.PosXZ;
                    _bossFacingRad = world.PrimaryBoss.FacingRad;
                }
                else
                {
                    var actors = world.Actors;
                    for (var i = 0; i < actors.Length; i++)
                    {
                        if (actors[i].DataId == OidBoss)
                        {
                            _hasBossSnapshot = true;
                            _bossPosXZ = actors[i].PosXZ;
                            _bossFacingRad = actors[i].FacingRad;
                            break;
                        }
                    }
                }

                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _endSec <= world.NowSec)
                    return;

                var startSec = MathF.Max(world.NowSec, _endSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    _originXZ, _facingRad, 70f, 35f,
                    startSec, _endSec,
                    id: AidSleepga, dangerWeight: 2.5f, actionId: AidSleepga));
            }
        }
    }
}
