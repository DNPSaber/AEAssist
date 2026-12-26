using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Cll1brionac4thlegionhelldiver;

public sealed partial class Cll1brionac4thlegionhelldiverEncounterScript
{
    // =========================================================================
    // CE11: Shadow of Death's Hand (Boss: 0x2DA7)
    // =========================================================================

    private sealed class CE11ShadowOfDeathHandModule : EncounterModule
    {
        public static readonly Vector2 ArenaCenter = new(825f, 640f);

        public CE11ShadowOfDeathHandModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE11ShadowOfDeathHand.cs
            ActivatePersistentComponent(new CE11ArenaChangeComponent(this));
            ActivatePersistentComponent(new CE11WindComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 0x2DAAu, dropActionId: 0u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20188u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20174u, HazardShape.Rect, 40f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 20173u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20172u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20191u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20175u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20171u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 20166u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = 20163u, StatusId = 0u, Severity = 2, HintCode = "summon_crows" },
            ]));
        }
    }

    private sealed class CE11ArenaChangeComponent : EncounterComponent
    {
        private const uint BlindsideBarrageAoeActionId = 20182u;
        private const uint DeathwallDataId = 0x1EB02Eu;

        private bool _donutActive;
        private float _startSec;
        private float _endSec;

        public CE11ArenaChangeComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _donutActive = false;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(BlindsideBarrageAoeActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != BlindsideBarrageAoeActionId)
                return;

            _donutActive = true;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.5f) + 0.8f;
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != DeathwallDataId)
                return;

            Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(CE11ShadowOfDeathHandModule.ArenaCenter, 25f));
            _donutActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_donutActive && world.NowSec > _endSec + 0.5f)
                _donutActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_donutActive)
                return;

            var spec = HazardSpec.Donut(
                CE11ShadowOfDeathHandModule.ArenaCenter,
                innerRadiusYalms: 20f,
                outerRadiusYalms: 30f,
                startSec: _startSec,
                endSec: _endSec,
                id: BlindsideBarrageAoeActionId,
                dangerWeight: 2f, actionId: BlindsideBarrageAoeActionId);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class CE11WindComponent : EncounterComponent
    {
        private const uint WindVisualActionId = 20183u;
        private const uint NorthWindAoeActionId = 20184u;
        private const uint SouthWindAoeActionId = 20185u;
        private const uint EastWindAoeActionId = 20186u;
        private const uint WestWindAoeActionId = 20187u;
        private const float HalfAngleRad = 135f * (MathF.PI / 180f);

        private bool _active;
        private Vector2 _originXZ;
        private float _directionRad;
        private float _startSec;
        private float _endSec;

        public CE11WindComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _active = false;
            _originXZ = Vector2.Zero;
            _directionRad = 0f;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(WindVisualActionId);
            sink.RegisterOwnedActionId(NorthWindAoeActionId);
            sink.RegisterOwnedActionId(SouthWindAoeActionId);
            sink.RegisterOwnedActionId(EastWindAoeActionId);
            sink.RegisterOwnedActionId(WestWindAoeActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != WindVisualActionId)
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _directionRad = cast.RotationRad;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.5f) + 0.1f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is NorthWindAoeActionId or SouthWindAoeActionId or EastWindAoeActionId or WestWindAoeActionId)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DirectionRad = _directionRad,
                DistanceYalms = 30f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = false,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            if (world.HasKnockbackImmunity(world.Player.EntityId))
                return;

            var dirXZ = MechanicsMath.DirectionFromFacing(_directionRad);
            var coneOrigin = CE11ShadowOfDeathHandModule.ArenaCenter - (dirXZ * 10f);
            var hazard = HazardSpec.Cone(
                coneOrigin,
                _directionRad,
                radiusYalms: 30f,
                halfAngleRad: HalfAngleRad,
                startSec: _startSec,
                endSec: _endSec,
                id: WindVisualActionId,
                dangerWeight: 3f, actionId: WindVisualActionId);
            sink.SubmitHazard(in hazard);
        }
    }

    // =========================================================================
    // CE12: Baying of Hounds (Boss: 0x2E66)
    // =========================================================================

    private sealed class CE12BayingOfHoundsModule : EncounterModule
    {
        public static readonly Vector2 ArenaCenter = new(154f, 785f);

        public CE12BayingOfHoundsModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE12BayingOfHounds.cs
            ActivatePersistentComponent(new CE12HellpounceComponent(this));
            ActivatePersistentComponent(new CE12VoidQuakeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20544u, HazardShape.Cone, 60f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20545u, HazardShape.Cone, 60f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20542u, HazardShape.Cone, 60f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20553u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20538u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20535u, HazardShape.Cone, 19f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20534u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.HealCheck, ActionId = 20546u, StatusId = 0u, Severity = 4, HintCode = "set_hp_to_1" },
            ]));
        }
    }

    private sealed class CE12HellpounceComponent : EncounterComponent
    {
        private const uint HellpounceActionId = 20539u;
        private const uint HellpounceSecondActionId = 20540u;

        private bool _active;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _lengthYalms;
        private float _startSec;
        private float _endSec;

        public CE12HellpounceComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _active = false;
            _originXZ = Vector2.Zero;
            _facingRad = 0f;
            _lengthYalms = 0f;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(HellpounceActionId);
            sink.RegisterOwnedActionId(HellpounceSecondActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (HellpounceActionId or HellpounceSecondActionId))
                return;

            var targetXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == HellpounceActionId ? 4f : 1f);
            Activate(caster.PosXZ, targetXZ, nowSec, endSec);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == HellpounceActionId)
            {
                var center = CE12BayingOfHoundsModule.ArenaCenter;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var offset = loc - center;
                Activate(loc, center - offset, nowSec, nowSec + 3.7f);
            }
            else if (cast.ActionId == HellpounceSecondActionId)
            {
                _active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _lengthYalms <= 0.1f)
                return;

            var spec = HazardSpec.Rect(
                _originXZ,
                _facingRad,
                _lengthYalms,
                halfWidthYalms: 5f,
                startSec: _startSec,
                endSec: _endSec,
                id: HellpounceActionId,
                dangerWeight: 2f, actionId: HellpounceActionId);
            sink.SubmitHazard(in spec);
        }

        private void Activate(Vector2 sourceXZ, Vector2 targetXZ, float nowSec, float endSec)
        {
            var toTarget = targetXZ - sourceXZ;
            _originXZ = sourceXZ;
            _lengthYalms = toTarget.Length();
            _facingRad = MechanicsMath.FacingFromDirection(toTarget);
            _startSec = nowSec;
            _endSec = endSec;
            _active = _lengthYalms > 0.1f;
        }
    }

    private sealed class CE12VoidQuakeComponent : EncounterComponent
    {
        private const uint VoidQuakeAoe1 = 20549u; // circle 10
        private const uint VoidQuakeAoe2 = 20550u; // donut 10-20
        private const uint VoidQuakeAoe3 = 20551u; // donut 20-30
        private const int MaxEntries = 4;

        private struct QuakeEntry
        {
            public uint ActionId;
            public float InnerRadius;
            public float OuterRadius;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly QuakeEntry[] _entries = new QuakeEntry[MaxEntries];
        private int _count;

        public CE12VoidQuakeComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(VoidQuakeAoe1);
            sink.RegisterOwnedActionId(VoidQuakeAoe2);
            sink.RegisterOwnedActionId(VoidQuakeAoe3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            float inner;
            float outer;
            switch (cast.ActionId)
            {
                case VoidQuakeAoe1:
                    inner = 0f;
                    outer = 10f;
                    break;
                case VoidQuakeAoe2:
                    inner = 10f;
                    outer = 20f;
                    break;
                case VoidQuakeAoe3:
                    inner = 20f;
                    outer = 30f;
                    break;
                default:
                    return;
            }

            if (_count >= MaxEntries)
                return;

            _entries[_count++] = new QuakeEntry
            {
                ActionId = cast.ActionId,
                InnerRadius = inner,
                OuterRadius = outer,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;

            if (cast.ActionId is VoidQuakeAoe1 or VoidQuakeAoe2 or VoidQuakeAoe3)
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
            if (_count == 0)
                return;

            ref readonly var first = ref _entries[0];
            var spec = first.InnerRadius > 0.1f
                ? HazardSpec.Donut(first.OriginXZ, first.InnerRadius, first.OuterRadius, first.StartSec, first.EndSec, id: first.ActionId, actionId: first.ActionId)
                : HazardSpec.Circle(first.OriginXZ, first.OuterRadius, first.StartSec, first.EndSec, id: first.ActionId, actionId: first.ActionId);
            sink.SubmitHazard(in spec);
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    // =========================================================================
    // CE13: Kill It with Fire (Boss: 0x2E2F)
    // =========================================================================

    private sealed class CE13KillItWithFireModule : EncounterModule
    {
        public CE13KillItWithFireModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-90f, 700f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE13KillItWithFire.cs
            ActivatePersistentComponent(new CE13DeadLeavesComponent(this));
            ActivatePersistentComponent(new StackWithCastComponent(this, 20524u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20522u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20520u, HazardShape.Rect, 30f, 1f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 0x2E31u, dropActionId: 0u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20527u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20525u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class CE13DeadLeavesComponent : EncounterComponent
    {
        private const uint TenderActionId = 20518u;
        private const uint JealousActionId = 20519u;
        private const uint TenderStatusId = 2301u;
        private const uint JealousStatusId = 2302u;
        private const float HalfAngleRad = MathF.PI * 0.25f;
        private const int MaxCones = 4;

        private struct ConeEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly ConeEntry[] _tenderCones = new ConeEntry[MaxCones];
        private int _tenderCount;
        private readonly ConeEntry[] _jealousCones = new ConeEntry[MaxCones];
        private int _jealousCount;
        private bool _hasTender;
        private bool _hasJealous;

        public CE13DeadLeavesComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_tenderCones, 0, _tenderCount);
            Array.Clear(_jealousCones, 0, _jealousCount);
            _tenderCount = 0;
            _jealousCount = 0;
            _hasTender = false;
            _hasJealous = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(TenderActionId);
            sink.RegisterOwnedActionId(JealousActionId);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer)
                return;
            if (status.StatusId == TenderStatusId)
                _hasTender = true;
            else if (status.StatusId == JealousStatusId)
                _hasJealous = true;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer)
                return;
            if (status.StatusId == TenderStatusId)
                _hasTender = false;
            else if (status.StatusId == JealousStatusId)
                _hasJealous = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var entry = new ConeEntry
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f
            };

            if (cast.ActionId == TenderActionId && _tenderCount < MaxCones)
                _tenderCones[_tenderCount++] = entry;
            else if (cast.ActionId == JealousActionId && _jealousCount < MaxCones)
                _jealousCones[_jealousCount++] = entry;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is TenderActionId or JealousActionId)
            {
                _tenderCount = 0;
                _jealousCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var hasTender = _hasTender || world.HasStatus(world.Player.EntityId, TenderStatusId);
            var hasJealous = _hasJealous || world.HasStatus(world.Player.EntityId, JealousStatusId);

            if (hasTender)
            {
                EmitCones(_tenderCones, _tenderCount, TenderActionId, sink);
            }
            else if (hasJealous)
            {
                EmitCones(_jealousCones, _jealousCount, JealousActionId, sink);
            }
        }

        private static void EmitCones(ConeEntry[] cones, int count, uint id, IMechanicSink sink)
        {
            for (var i = 0; i < count; i++)
            {
                ref readonly var c = ref cones[i];
                var spec = HazardSpec.Cone(
                    c.OriginXZ,
                    c.FacingRad,
                    radiusYalms: 30f,
                    halfAngleRad: HalfAngleRad,
                    startSec: c.StartSec,
                    endSec: c.EndSec,
                    id: id + (uint)i);
                sink.SubmitHazard(in spec);
            }
        }
    }

    // =========================================================================
    // CE14: Vigil for the Lost (Boss: 0x2DBD)
    // =========================================================================

    private sealed class CE14VigilForLostModule : EncounterModule
    {
        public CE14VigilForLostModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(451f, 830f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE14VigilForLost.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21268u, HazardShape.Rect, 50f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new TowerComponent(this, 21266u, defaultRadiusYalms: 6f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20151u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20150u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20148u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20146u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20152u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20154u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20153u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    // =========================================================================
    // CE21: The Final Furlong (Boss: 0x2DBB)
    // =========================================================================

    private sealed class CE21FinalFurlongModule : EncounterModule
    {
        public CE21FinalFurlongModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(644f, 228f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE21FinalFurlong.cs
            ActivatePersistentComponent(new CE21CoffinNailsComponent(this));
            ActivatePersistentComponent(new CE21GraspingRancorComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20126u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21019u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 20125u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20131u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20130u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class CE21CoffinNailsComponent : EncounterComponent
    {
        private const uint CoffinNailsActionId = 20129u;
        private const float HalfAngleRad = MathF.PI * 0.25f;
        private const int MaxCasts = 8;

        private struct CastEntry
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
        private int _count;

        public CE21CoffinNailsComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(CoffinNailsActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != CoffinNailsActionId || _count >= MaxCasts)
                return;

            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.7f;
            var entry = new CastEntry
            {
                CasterId = caster.EntityId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = endSec
            };

            // Keep sorted by EndSec ascending so indices 0..1 are always the active pair.
            var insertAt = _count;
            while (insertAt > 0 && _casts[insertAt - 1].EndSec > endSec)
            {
                _casts[insertAt] = _casts[insertAt - 1];
                insertAt--;
            }
            _casts[insertAt] = entry;
            _count++;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != CoffinNailsActionId)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var emitCount = _count < 2 ? _count : 2;
            for (var i = 0; i < emitCount; i++)
            {
                ref readonly var c = ref _casts[i];
                var spec = HazardSpec.Cone(
                    c.OriginXZ,
                    c.FacingRad,
                    radiusYalms: 60f,
                    halfAngleRad: HalfAngleRad,
                    startSec: c.StartSec,
                    endSec: c.EndSec,
                    ownerEntityId: c.CasterId,
                    id: CoffinNailsActionId + (uint)i, actionId: CoffinNailsActionId);
                sink.SubmitHazard(in spec);
            }

            // Stay close to the origin when a second cone pair is queued.
            if (_count > 2)
            {
                ref readonly var first = ref _casts[0];
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = first.OriginXZ,
                    RadiusYalms = 4f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 4f,
                    StartSec = world.NowSec,
                    EndSec = first.EndSec,
                    IsMandatory = false,
                    RequiresExactOccupancy = false
                });
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_casts, index + 1, _casts, index, remaining);
            _casts[--_count] = default;
        }
    }

    private sealed class CE21GraspingRancorComponent : EncounterComponent
    {
        private const uint PurifyingLightActionId = 20132u;
        private const uint GraspingRancorDataId = 0x2DBCu;
        private const uint TetherMovableId = 1u;
        private const uint TetherFrozenId = 2u;
        private const uint TetherUnfreezableId = 17u;
        private const float SafeRadiusYalms = 12f;
        private const float SafeRadiusSq = SafeRadiusYalms * SafeRadiusYalms;

        private bool _lightActive;
        private Vector2 _lightOriginXZ;
        private float _lightEndSec;
        private ulong _tetheredHandId;
        private ulong _tetheredPlayerId;

        public CE21GraspingRancorComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _lightActive = false;
            _lightOriginXZ = Vector2.Zero;
            _lightEndSec = 0f;
            _tetheredHandId = 0UL;
            _tetheredPlayerId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Mark PurifyingLight owned so AutoHazardSensor does not treat the safe zone as a hazard.
            sink.RegisterOwnedActionId(PurifyingLightActionId);
            sink.RegisterOwnedTetherId(TetherMovableId);
            sink.RegisterOwnedTetherId(TetherFrozenId);
            sink.RegisterOwnedTetherId(TetherUnfreezableId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != PurifyingLightActionId)
                return;

            _lightActive = true;
            _lightOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _lightEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 12f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == PurifyingLightActionId)
                _lightActive = false;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.DataId != GraspingRancorDataId)
                return;

            if (tether.TetherId is TetherMovableId or TetherFrozenId or TetherUnfreezableId)
            {
                _tetheredHandId = source.EntityId;
                _tetheredPlayerId = tether.TargetEntityId;
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.EntityId == _tetheredHandId)
            {
                _tetheredHandId = 0UL;
                _tetheredPlayerId = 0UL;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_lightActive && world.NowSec > _lightEndSec + 0.5f)
                _lightActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_lightActive)
                return;

            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = PurifyingLightActionId,
                Kind = RadarMarkerKind.CircleRing,
                PosXZ = _lightOriginXZ,
                RadiusYalms = SafeRadiusYalms,
                Label = "SAFE_LIGHT",
                ExpiresAtSec = _lightEndSec
            });

            if (_tetheredHandId == 0UL || _tetheredPlayerId != world.Player.EntityId)
                return;

            if (!world.TryFindActor(_tetheredHandId, out var hand) || hand.IsDead)
                return;

            var toHandRad = MechanicsMath.FacingBetween(world.Player.PosXZ, hand.PosXZ);
            var handInsideSafe = Vector2.DistanceSquared(hand.PosXZ, _lightOriginXZ) <= SafeRadiusSq;

            if (handInsideSafe)
            {
                // Face the hand to keep it frozen inside PurifyingLight.
                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                {
                    CenterAngleRad = MechanicsMath.NormalizeSignedAngle(toHandRad + MathF.PI),
                    HalfAngleRad = 135f * (MathF.PI / 180f),
                    ActivateAtSec = world.NowSec,
                    ExpireAtSec = _lightEndSec,
                    IsReturnStun = false
                });
            }
            else
            {
                // Look away from the hand and kite it into PurifyingLight.
                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                {
                    CenterAngleRad = toHandRad,
                    HalfAngleRad = 120f * (MathF.PI / 180f),
                    ActivateAtSec = world.NowSec,
                    ExpireAtSec = _lightEndSec,
                    IsReturnStun = false
                });
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _lightOriginXZ,
                    RadiusYalms = 10f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 3f,
                    StartSec = world.NowSec,
                    EndSec = _lightEndSec,
                    IsMandatory = false,
                    RequiresExactOccupancy = false
                });
            }
        }
    }

    // =========================================================================
    // CE22: The Hunt for Red Choctober (Boss: 0x2E68)
    // =========================================================================

    private sealed class CE22TheHuntForRedChoctoberModule : EncounterModule
    {
        public static readonly Vector2 ArenaCenter = new(393f, 268f);

        public CE22TheHuntForRedChoctoberModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE22TheHuntForRedChoctober.cs
            ActivatePersistentComponent(new ExaflareComponent(
                this,
                firstActionId: 20575u,
                restActionId: 20576u,
                radiusYalms: 8f,
                stepDistanceYalms: 4f,
                intervalSec: 1.1f,
                totalExplosions: 8));
            ActivatePersistentComponent(new CE22ChocoMeteorStreamComponent(this));
            ActivatePersistentComponent(new StackWithIconComponent(this, 161u, 20570u, 5f, durationSec: 5.1f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21424u, HazardShape.Circle, 21f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new TowerComponent(this, 20580u, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20568u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20582u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20574u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20588u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class CE22ChocoMeteorStreamComponent : EncounterComponent
    {
        private const uint FirstActionId = 20586u;
        private const uint RestActionId = 20587u;
        private const int TotalMeteors = 28;
        private const float RadiusYalms = 8f;
        private const float StepAngleRad = MathF.PI * 0.25f;

        private struct MeteorEntry
        {
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly MeteorEntry[] _meteors = new MeteorEntry[TotalMeteors];
        private readonly Vector2[] _initialPositions = new Vector2[2];
        private int _count;
        private int _initCount;
        private int _numCasts;

        public CE22ChocoMeteorStreamComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_meteors, 0, _count);
            _initialPositions[0] = Vector2.Zero;
            _initialPositions[1] = Vector2.Zero;
            _count = 0;
            _initCount = 0;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(FirstActionId);
            sink.RegisterOwnedActionId(RestActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;

            if (cast.ActionId == FirstActionId)
            {
                if (_count < TotalMeteors)
                {
                    _meteors[_count++] = new MeteorEntry
                    {
                        OriginXZ = loc,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f
                    };
                }
                if (_initCount < 2)
                    _initialPositions[_initCount++] = loc;
                return;
            }

            if (cast.ActionId != RestActionId)
                return;

            if (_count < TotalMeteors && _initCount >= 2)
            {
                var center = CE22TheHuntForRedChoctoberModule.ArenaCenter;
                var dir = loc - center;
                var a = _initialPositions[0];
                var b = _initialPositions[1];
                var closest = Vector2.DistanceSquared(a, loc) < Vector2.DistanceSquared(b, loc) ? a : b;
                var dirClosest = closest - center;
                // BMR WDir.Cross: X * b.Z - Z * b.X
                var cross = (dirClosest.X * dir.Y) - (dirClosest.Y * dir.X);
                var stepAngle = (cross > 0f ? -1f : 1f) * StepAngleRad;
                var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f;

                for (var i = 0; i < 13 && _count < TotalMeteors; i++)
                {
                    var pos = i == 0 ? loc : center + RotateVector(dir, i * stepAngle);
                    _meteors[_count++] = new MeteorEntry
                    {
                        OriginXZ = pos,
                        StartSec = nowSec,
                        EndSec = baseEnd + (i * 2f)
                    };
                }

                if (_count == TotalMeteors)
                    InsertionSortByEndSec(_meteors, _count);
            }
            else
            {
                var maxIdx = Math.Min(_numCasts + 2, _count);
                for (var i = _numCasts; i < maxIdx; i++)
                {
                    if (Vector2.DistanceSquared(_meteors[i].OriginXZ, loc) <= 1f)
                    {
                        _meteors[i].OriginXZ = loc;
                        return;
                    }
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (FirstActionId or RestActionId))
                return;

            _numCasts++;
            if (_numCasts >= TotalMeteors)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || _numCasts >= _count)
                return;

            var maxEmit = Math.Min(_count - _numCasts, 4);
            var urgentLimit = _numCasts + 2;
            for (var offset = 0; offset < maxEmit; offset++)
            {
                var idx = _numCasts + offset;
                ref readonly var m = ref _meteors[idx];
                var weight = idx < urgentLimit && idx < 26 ? 2f : 1f;
                var spec = HazardSpec.Circle(m.OriginXZ, RadiusYalms, m.StartSec, m.EndSec, id: FirstActionId + (uint)idx, dangerWeight: weight, actionId: FirstActionId);
                sink.SubmitHazard(in spec);
            }
        }

        private static Vector2 RotateVector(Vector2 v, float angleRad)
        {
            var (sin, cos) = MathF.SinCos(angleRad);
            return new Vector2((v.X * cos) + (v.Y * sin), (v.Y * cos) - (v.X * sin));
        }

        private static void InsertionSortByEndSec(MeteorEntry[] arr, int count)
        {
            for (var i = 1; i < count; i++)
            {
                var key = arr[i];
                var j = i - 1;
                while (j >= 0 && arr[j].EndSec > key.EndSec)
                {
                    arr[j + 1] = arr[j];
                    j--;
                }
                arr[j + 1] = key;
            }
        }
    }

    // =========================================================================
    // CE23: Fires of War (Boss: 0x2E75 / PyrobolusMater: 0x2E74)
    // =========================================================================

    private sealed class CE23FiresOfWarModule : EncounterModule
    {
        public const uint BossDataId = 0x2E75u;
        public const uint ImperialPyromancer1DataId = 0x2E72u;
        public const uint ImperialPyromancer2DataId = 0x2E73u;
        public const uint PyrobolusMaterDataId = 0x2E74u;
        public const uint PyrobolusSororDataId = 0x2E76u;
        public const uint PyrobolusFraterDataId = 0x2E77u;
        public const uint WanderingFlameDataId = 0x2E78u;

        private bool _hasSeenEnemy;

        public CE23FiresOfWarModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(83f, 563f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            _hasSeenEnemy = false;
            RegisterComponents();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_hasSeenEnemy)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    var did = world.Actors[i].DataId;
                    if (did is BossDataId or ImperialPyromancer1DataId or ImperialPyromancer2DataId or PyrobolusFraterDataId or PyrobolusMaterDataId)
                    {
                        _hasSeenEnemy = true;
                        break;
                    }
                }
            }

            base.Update(in world);
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            if (!_hasSeenEnemy)
                return false;

            var anyTrashAlive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == PyrobolusMaterDataId && a.IsDead)
                    return true;

                if (!a.IsDead && a.DataId is BossDataId or ImperialPyromancer1DataId or ImperialPyromancer2DataId or PyrobolusFraterDataId)
                    anyTrashAlive = true;
            }

            return !anyTrashAlive;
        }

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE23FiresOfWar.cs
            ActivatePersistentComponent(new CE23CantTouchThisComponent(this));
            ActivatePersistentComponent(new CE23TooHotToHandleComponent(this));
            ActivatePersistentComponent(new CE23ExplosiveCountdownComponent(this));
            ActivatePersistentComponent(new CleaveComponent(this, 21255u, HazardShape.Cone, 8f, 1.0471976f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20668u, HazardShape.Circle, 24f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new TowerComponent(this, 20659u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20666u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20669u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }
    }

    private sealed class CE23CantTouchThisComponent : EncounterComponent
    {
        private const uint StatusCantTouchThis = 2056u;
        private const uint ActionCantTouchThis = 20661u;
        private const uint ActionOutWithABang = 20662u;
        private const int MaxBombs = 8;

        private struct BombStackEntry
        {
            public ulong EntityId;
            public float StartSec;
            public float EndSec;
        }

        private readonly BombStackEntry[] _bombs = new BombStackEntry[MaxBombs];
        private int _count;

        public CE23CantTouchThisComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_bombs, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(ActionCantTouchThis);
            sink.RegisterOwnedActionId(ActionOutWithABang);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != StatusCantTouchThis || _count >= MaxBombs)
                return;

            for (var i = 0; i < _count; i++)
            {
                if (_bombs[i].EntityId == actor.EntityId)
                    return;
            }

            _bombs[_count++] = new BombStackEntry
            {
                EntityId = actor.EntityId,
                StartSec = nowSec,
                EndSec = nowSec + 16f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (ActionCantTouchThis or ActionOutWithABang))
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_bombs[i].EntityId == caster.EntityId)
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
                if (world.NowSec > _bombs[i].EndSec + 1.0f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var b = ref _bombs[i];
                if (!world.TryFindActor(b.EntityId, out var bomb) || bomb.IsDead)
                    continue;

                var bombPos = bomb.PosXZ;
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = ActionCantTouchThis ^ unchecked((uint)b.EntityId),
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = bombPos,
                    RadiusYalms = 6f,
                    Label = "BOMB_STACK",
                    ExpiresAtSec = b.EndSec
                });

                var canSoak = world.Player.CurrentHp > 30000u;
                if (!canSoak)
                {
                    var nearbyPlayers = 0;
                    for (var j = 0; j < world.Actors.Length; j++)
                    {
                        ref readonly var a = ref world.Actors[j];
                        if (a.DataId != 0u || a.IsDead)
                            continue;
                        if (Vector2.DistanceSquared(a.PosXZ, bombPos) <= 36f)
                        {
                            nearbyPlayers++;
                            if (nearbyPlayers > 1)
                            {
                                canSoak = true;
                                break;
                            }
                        }
                    }
                }

                if (canSoak)
                {
                    var offset = MechanicsMath.DirectionFromFacing(bomb.FacingRad) * 0.5f;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = bombPos + offset,
                        RadiusYalms = 0.7f,
                        TargetEntityId = b.EntityId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = b.StartSec,
                        EndSec = b.EndSec,
                        IsMandatory = false,
                        RequiresExactOccupancy = true
                    });
                }
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_bombs, index + 1, _bombs, index, remaining);
            _bombs[--_count] = default;
        }
    }

    private sealed class CE23TooHotToHandleComponent : EncounterComponent
    {
        private const uint ActionId = 20667u;
        private const int MaxCasts = 9;

        private struct BombCast
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly BombCast[] _casts = new BombCast[MaxCasts];
        private int _count;
        private bool _hasMaterPos;
        private Vector2 _materPosXZ;

        public CE23TooHotToHandleComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
            _hasMaterPos = false;
            _materPosXZ = Vector2.Zero;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(ActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != ActionId || _count >= MaxCasts)
                return;

            _casts[_count++] = new BombCast
            {
                CasterId = caster.EntityId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 15f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != ActionId)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_hasMaterPos)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == CE23FiresOfWarModule.PyrobolusMaterDataId)
                    {
                        _materPosXZ = world.Actors[i].PosXZ;
                        _hasMaterPos = true;
                        break;
                    }
                }
            }

            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            if (_count == MaxCasts && _hasMaterPos)
            {
                var furthestIdx = 0;
                var maxDistSq = float.MinValue;
                for (var i = 0; i < _count; i++)
                {
                    var distSq = Vector2.DistanceSquared(_casts[i].OriginXZ, _materPosXZ);
                    if (distSq > maxDistSq)
                    {
                        maxDistSq = distSq;
                        furthestIdx = i;
                    }
                }

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (i == furthestIdx)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = c.CasterId,
                            DataId = CE23FiresOfWarModule.PyrobolusFraterDataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "safe_bomb"
                        });
                    }
                    else
                    {
                        var spec = HazardSpec.Circle(c.OriginXZ, 10f, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: ActionId + (uint)i, actionId: ActionId);
                        sink.SubmitHazard(in spec);
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = c.CasterId,
                            DataId = CE23FiresOfWarModule.PyrobolusFraterDataId,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 80,
                            ReasonCode = "unsafe_bomb"
                        });
                    }
                }
                return;
            }

            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _casts[i];
                var spec = HazardSpec.Circle(c.OriginXZ, 10f, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: ActionId + (uint)i, actionId: ActionId);
                sink.SubmitHazard(in spec);
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = c.CasterId,
                    DataId = CE23FiresOfWarModule.PyrobolusFraterDataId,
                    Kind = PriorityTargetKind.Forbidden,
                    Priority = 80,
                    ReasonCode = "too_hot_to_handle"
                });
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_casts, index + 1, _casts, index, remaining);
            _casts[--_count] = default;
        }
    }

    private sealed class CE23ExplosiveCountdownComponent : EncounterComponent
    {
        private const uint Step1ActionId = 20665u; // donut 11-18
        private const uint Step2ActionId = 20664u; // donut 5-12
        private const uint Step3ActionId = 20663u; // circle 6
        private const int MaxSequences = 4;

        private struct Sequence
        {
            public Vector2 OriginXZ;
            public int Step;
            public float StartSec;
            public float NextHitSec;
        }

        private readonly Sequence[] _sequences = new Sequence[MaxSequences];
        private int _count;

        public CE23ExplosiveCountdownComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_sequences, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Step1ActionId);
            sink.RegisterOwnedActionId(Step2ActionId);
            sink.RegisterOwnedActionId(Step3ActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Step1ActionId || _count >= MaxSequences)
                return;

            _sequences[_count++] = new Sequence
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                Step = 0,
                StartSec = nowSec,
                NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;

            var order = cast.ActionId switch
            {
                Step1ActionId => 0,
                Step2ActionId => 1,
                Step3ActionId => 2,
                _ => -1
            };
            if (order < 0)
                return;

            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_sequences[i].Step != order || Vector2.DistanceSquared(_sequences[i].OriginXZ, loc) > 4f)
                    continue;

                if (order >= 2)
                {
                    RemoveAt(i);
                }
                else
                {
                    _sequences[i].Step = order + 1;
                    _sequences[i].StartSec = nowSec;
                    _sequences[i].NextHitSec = nowSec + 4f;
                }
                return;
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == CE23FiresOfWarModule.WanderingFlameDataId)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _sequences[i].NextHitSec + 1.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _sequences[i];
                var spec = s.Step switch
                {
                    0 => HazardSpec.Donut(s.OriginXZ, 11f, 18f, s.StartSec, s.NextHitSec, id: Step1ActionId + (uint)i, actionId: Step1ActionId),
                    1 => HazardSpec.Donut(s.OriginXZ, 5f, 12f, s.StartSec, s.NextHitSec, id: Step2ActionId + (uint)i, actionId: Step2ActionId),
                    _ => HazardSpec.Circle(s.OriginXZ, 6f, s.StartSec, s.NextHitSec, id: Step3ActionId + (uint)i, actionId: Step3ActionId)
                };
                sink.SubmitHazard(in spec);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_sequences, index + 1, _sequences, index, remaining);
            _sequences[--_count] = default;
        }
    }

    // =========================================================================
    // CE24: Patriot Games (Boss: 0x2E14)
    // =========================================================================

    private sealed class CE24PatriotGamesModule : EncounterModule
    {
        public CE24PatriotGamesModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-239.999f, 413.999f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE24PatriotGames.cs
            var rods = new CE24LightningRodComponent(this);
            ActivatePersistentComponent(rods);
            ActivatePersistentComponent(new CE24ElectrochemicalReactionComponent(this, rods));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20455u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20446u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20444u, HazardShape.Cone, 30f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20453u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20451u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class CE24LightningRodComponent : EncounterComponent
    {
        private const uint LightningRodActionId = 20448u;
        private const uint ExplosionActionId = 20449u;
        private const uint MassiveExplosionActionId = 20450u;
        private const int MaxMines = 16;

        private readonly Vector2[] _positions = new Vector2[MaxMines];
        private readonly float[] _spawnTimes = new float[MaxMines];
        private int _count;

        public CE24LightningRodComponent(EncounterModule module)
            : base(module)
        {
        }

        public int MineCount => _count;

        public static bool IsPlayerForbidden(in EncounterActor player) =>
            player.Role != JobRole.Tank && player.CurrentHp < 40000u;

        public override void Reset()
        {
            Array.Clear(_positions, 0, _count);
            Array.Clear(_spawnTimes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(LightningRodActionId);
            sink.RegisterOwnedActionId(ExplosionActionId);
            sink.RegisterOwnedActionId(MassiveExplosionActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == LightningRodActionId)
            {
                if (_count < MaxMines)
                {
                    _positions[_count] = caster.PosXZ;
                    _spawnTimes[_count] = nowSec;
                    _count++;
                }
            }
            else if (cast.ActionId is ExplosionActionId or MassiveExplosionActionId)
            {
                var pos = caster.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_positions[i], pos) <= 1f)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _spawnTimes[i] + 15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var forbidden = IsPlayerForbidden(world.Player);
            if (forbidden)
            {
                for (var i = 0; i < _count; i++)
                {
                    var spec = HazardSpec.Circle(_positions[i], 8f, world.NowSec, _spawnTimes[i] + 12f, id: LightningRodActionId + (uint)i, dangerWeight: 4f, actionId: LightningRodActionId);
                    sink.SubmitHazard(in spec);
                }
                return;
            }

            if (_count == 1)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _positions[0],
                    RadiusYalms = 4f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = world.NowSec,
                    EndSec = _spawnTimes[0] + 12f,
                    IsMandatory = true
                });
                return;
            }

            var slots = default(SlotCandidateBuffer8);
            var slotCount = (byte)Math.Min(_count, 8);
            var earliestEnd = float.MaxValue;
            for (var i = 0; i < slotCount; i++)
            {
                var endAt = _spawnTimes[i] + 12f;
                if (endAt < earliestEnd)
                    earliestEnd = endAt;
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = _positions[i],
                    CoreRadiusYalms = 4f,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true
                };
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = LightningRodActionId,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = slotCount,
                Slots = slots,
                ResolveAtSec = earliestEnd,
                AllowedPartyMask = PartyBitMask.All8
            });
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
            {
                Array.Copy(_positions, index + 1, _positions, index, remaining);
                Array.Copy(_spawnTimes, index + 1, _spawnTimes, index, remaining);
            }
            _positions[--_count] = Vector2.Zero;
            _spawnTimes[_count] = 0f;
        }
    }

    private sealed class CE24ElectrochemicalReactionComponent : EncounterComponent
    {
        private const uint ReactionActionId = 20443u;
        private const uint Laser1TetherId = 114u;
        private const uint Laser2TetherId = 115u;
        private const int MaxBartizans = 4;
        private const int MaxAoes = 4;

        private struct BartizanState
        {
            public Vector2 PositionXZ;
            public int Charges;
        }

        private struct LaserAoe
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly CE24LightningRodComponent _rods;
        private readonly BartizanState[] _bartizans = new BartizanState[MaxBartizans];
        private int _bartizanCount;
        private readonly LaserAoe[] _aoes = new LaserAoe[MaxAoes];
        private int _aoeCount;

        public CE24ElectrochemicalReactionComponent(EncounterModule module, CE24LightningRodComponent rods)
            : base(module)
        {
            _rods = rods;
        }

        public override void Reset()
        {
            Array.Clear(_bartizans, 0, _bartizanCount);
            Array.Clear(_aoes, 0, _aoeCount);
            _bartizanCount = 0;
            _aoeCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(ReactionActionId);
            sink.RegisterOwnedTetherId(Laser1TetherId);
            sink.RegisterOwnedTetherId(Laser2TetherId);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId is not (Laser1TetherId or Laser2TetherId))
                return;

            var pos = source.PosXZ;
            var foundIdx = -1;
            for (var i = 0; i < _bartizanCount; i++)
            {
                if (Vector2.DistanceSquared(_bartizans[i].PositionXZ, pos) <= 1f)
                {
                    foundIdx = i;
                    break;
                }
            }

            if (foundIdx < 0 && _bartizanCount < MaxBartizans)
            {
                foundIdx = _bartizanCount++;
                _bartizans[foundIdx] = new BartizanState { PositionXZ = pos, Charges = 0 };
            }

            if (foundIdx < 0)
                return;

            _bartizans[foundIdx].Charges++;
            if (_bartizans[foundIdx].Charges >= 2)
            {
                if (_aoeCount < MaxAoes)
                {
                    _aoes[_aoeCount++] = new LaserAoe
                    {
                        OriginXZ = _bartizans[foundIdx].PositionXZ,
                        FacingRad = source.FacingRad,
                        StartSec = nowSec,
                        EndSec = nowSec + 10.2f
                    };
                }
                _bartizans[foundIdx].Charges = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == ReactionActionId)
            {
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1.0f)
                {
                    var remaining = _aoeCount - i - 1;
                    if (remaining > 0)
                        Array.Copy(_aoes, i + 1, _aoes, i, remaining);
                    _aoes[--_aoeCount] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_aoeCount == 0)
                return;

            // Eligible mine soakers suppress laser avoidance while mines are active.
            if (_rods.MineCount > 0 && !CE24LightningRodComponent.IsPlayerForbidden(world.Player))
                return;

            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 50f, 12.5f, a.StartSec, a.EndSec, id: ReactionActionId + (uint)i, dangerWeight: 2f, actionId: ReactionActionId);
                sink.SubmitHazard(in spec);
            }
        }
    }

    // =========================================================================
    // CE31: Metal Fox Chaos (Boss: 0x2DB5)
    // =========================================================================

    private sealed class CE31MetalFoxChaosModule : EncounterModule
    {
        public CE31MetalFoxChaosModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-234f, 262f), 29.5f, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE31MetalFoxChaos.cs
            ActivatePersistentComponent(new CE31MagitekBitLasersComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 7f, actionId: 20139u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20140u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21251u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20138u, HazardShape.Cone, 60f, 1.3089969f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20137u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class CE31MagitekBitLasersComponent : EncounterComponent
    {
        private enum PatternType : byte
        {
            None = 0,
            SatelliteLaser = 1,
            DiffractiveLaser = 2,
            LaserShower = 3
        }

        private const uint MagitekBitDataId = 0x2DB6u;
        private const uint SatelliteLaserActionId = 20137u;
        private const uint DiffractiveLaserActionId = 20138u;
        private const uint LaserShowerActionId = 20140u;
        private const uint RefractedLaserActionId = 20141u;
        private const float HalfPi = MathF.PI * 0.5f;
        private const float DegToRad = MathF.PI / 180f;

        private PatternType _type;
        private float _startRotationRad;
        private float _t0;
        private float _t1;
        private float _t2;
        private float _t3;
        private int _numCasts;

        public CE31MagitekBitLasersComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _type = PatternType.None;
            _startRotationRad = 0f;
            _t0 = 0f;
            _t1 = 0f;
            _t2 = 0f;
            _t3 = 0f;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(RefractedLaserActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_type != PatternType.None)
                return;

            switch (cast.ActionId)
            {
                case SatelliteLaserActionId:
                    _type = PatternType.SatelliteLaser;
                    _t0 = nowSec + 2.5f;
                    _t1 = nowSec + 12.3f;
                    _t2 = _t1;
                    _t3 = _t1;
                    break;
                case DiffractiveLaserActionId:
                    _startRotationRad = cast.RotationRad + MathF.PI;
                    _type = PatternType.DiffractiveLaser;
                    _t0 = nowSec + 2.0f;
                    _t1 = nowSec + 8.8f;
                    _t2 = nowSec + 10.6f;
                    _t3 = nowSec + 12.4f;
                    break;
                case LaserShowerActionId:
                    _startRotationRad = caster.FacingRad;
                    _type = PatternType.LaserShower;
                    _t0 = nowSec;
                    _t1 = nowSec + 6.5f;
                    _t2 = nowSec + 8.3f;
                    _t3 = nowSec + 10.1f;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != RefractedLaserActionId)
                return;

            _numCasts++;
            if (_numCasts >= 14)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_type != PatternType.None && world.NowSec > _t3 + 2.0f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_type == PatternType.None)
                return;

            var timeReady = world.NowSec > _t0;
            if (_type == PatternType.SatelliteLaser)
            {
                if (!timeReady)
                    return;

                uint seq = 0u;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var bit = ref world.Actors[i];
                    if (bit.DataId != MagitekBitDataId)
                        continue;

                    var spec = HazardSpec.Rect(bit.PosXZ, bit.FacingRad, 100f, 3f, world.NowSec, _t1, ownerEntityId: bit.EntityId, id: RefractedLaserActionId + seq++, actionId: RefractedLaserActionId);
                    sink.SubmitHazard(in spec);
                }
                return;
            }

            if (_type == PatternType.DiffractiveLaser && !timeReady)
                return;

            var isFirstWave = _numCasts < 5;
            uint idx = 0u;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var bit = ref world.Actors[i];
                if (bit.DataId != MagitekBitDataId)
                    continue;

                var rot = bit.FacingRad;
                var targetPrimary = _startRotationRad + (isFirstWave ? 0f : MathF.PI);
                if (AnglesAlmostEqual(rot, targetPrimary, DegToRad))
                {
                    var endAt = isFirstWave ? _t1 : _t3;
                    var weight = isFirstWave ? 2f : 1f;
                    var spec = HazardSpec.Rect(bit.PosXZ, rot, 100f, 3f, world.NowSec, endAt, ownerEntityId: bit.EntityId, id: RefractedLaserActionId + idx++, dangerWeight: weight, actionId: RefractedLaserActionId);
                    sink.SubmitHazard(in spec);
                }
                else if (_numCasts < 9 && (AnglesAlmostEqual(rot, _startRotationRad + HalfPi, DegToRad) || AnglesAlmostEqual(rot, _startRotationRad - HalfPi, DegToRad)))
                {
                    var weight = isFirstWave ? 1f : 2f;
                    var spec = HazardSpec.Rect(bit.PosXZ, rot, 100f, 3f, world.NowSec, _t2, ownerEntityId: bit.EntityId, id: RefractedLaserActionId + idx++, dangerWeight: weight, actionId: RefractedLaserActionId);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private static bool AnglesAlmostEqual(float a, float b, float tolRad) =>
            MathF.Abs(MechanicsMath.AngleDelta(a, b)) <= tolRad;
    }

    // =========================================================================
    // CE32: Rise of the Robots (Boss: 0x2E8C)
    // =========================================================================

    private sealed class CE32RiseOfTheRobotsModule : EncounterModule
    {
        public static readonly Vector2 ArenaCenter = new(104f, 237f);

        public CE32RiseOfTheRobotsModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE32RiseOfTheRobots.cs
            ActivatePersistentComponent(new CE32ArenaChangeComponent(this));
            ActivatePersistentComponent(new CE32TrainComponent(this));
            var towers = new CE32OrderTowersComponent(this);
            ActivatePersistentComponent(towers);
            ActivatePersistentComponent(new CE32OrderForcedMarchComponent(this, towers));
            // Exact BMR SIDs: ForwardMarch=1293, AboutFace=1294, LeftFace=1295, RightFace=1296
            ActivatePersistentComponent(new ForcedMarchComponent(this, forwardStatusId: 1293u, backwardStatusId: 1294u, leftStatusId: 1295u, rightStatusId: 1296u, marchDistanceYalms: 12f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20687u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20681u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class CE32ArenaChangeComponent : EncounterComponent
    {
        private const uint BootCampModeActionId = 20671u;
        private const uint DeathwallDataId = 0x1EB032u;

        private bool _donutActive;
        private float _startSec;
        private float _endSec;

        public CE32ArenaChangeComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _donutActive = false;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(BootCampModeActionId);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != BootCampModeActionId)
                return;

            _donutActive = true;
            _startSec = nowSec;
            _endSec = nowSec + 4.3f;
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != DeathwallDataId)
                return;

            Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(CE32RiseOfTheRobotsModule.ArenaCenter, 25f));
            _donutActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_donutActive && world.NowSec > _endSec + 0.5f)
                _donutActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_donutActive)
                return;

            var spec = HazardSpec.Donut(CE32RiseOfTheRobotsModule.ArenaCenter, 25f, 30f, _startSec, _endSec, id: BootCampModeActionId, dangerWeight: 2f, actionId: BootCampModeActionId);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class CE32TrainComponent : EncounterComponent
    {
        private const uint RotateCwIconId = 235u;
        private const uint RotateCcwIconId = 236u;
        private const uint BasicTrainingFFirst = 20672u;
        private const uint BasicTrainingFRest = 20673u;
        private const uint BasicTrainingBFirst = 20674u;
        private const uint BasicTrainingBRest = 20675u;
        private const uint AnnihilationFFirst = 20683u;
        private const uint AnnihilationFRest = 20684u;
        private const uint AnnihilationBFirst = 20685u;
        private const uint AnnihilationBRest = 20686u;
        private const float HalfAngleRad = MathF.PI / 6f;
        private const float StepRad = MathF.PI / 3f;
        private const float IntervalSec = 1.2f;

        private struct RotatingSequence
        {
            public float FacingRad;
            public float IncrementRad;
            public float NextActivationSec;
            public int Remaining;
        }

        private readonly float[] _pendingRotations = new float[2];
        private int _pendingCount;
        private float _pendingIncrementRad;
        private float _pendingActivationSec;
        private int _pendingCasts;

        private readonly RotatingSequence[] _sequences = new RotatingSequence[2];
        private int _sequenceCount;

        public CE32TrainComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _pendingCount = 0;
            _pendingIncrementRad = 0f;
            _pendingActivationSec = 0f;
            _pendingCasts = 0;
            _sequenceCount = 0;
            _sequences[0] = default;
            _sequences[1] = default;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(BasicTrainingFFirst);
            sink.RegisterOwnedActionId(BasicTrainingFRest);
            sink.RegisterOwnedActionId(BasicTrainingBFirst);
            sink.RegisterOwnedActionId(BasicTrainingBRest);
            sink.RegisterOwnedActionId(AnnihilationFFirst);
            sink.RegisterOwnedActionId(AnnihilationFRest);
            sink.RegisterOwnedActionId(AnnihilationBFirst);
            sink.RegisterOwnedActionId(AnnihilationBRest);
            sink.RegisterOwnedHeadmarkerId(RotateCwIconId);
            sink.RegisterOwnedHeadmarkerId(RotateCcwIconId);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == RotateCwIconId)
                _pendingIncrementRad = -StepRad;
            else if (iconId == RotateCcwIconId)
                _pendingIncrementRad = StepRad;
            else
                return;

            _pendingActivationSec = nowSec + 8f;
            InitIfReady();
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (BasicTrainingBFirst or BasicTrainingFFirst or AnnihilationFFirst or AnnihilationBFirst))
                return;

            if (_pendingCount < 2)
                _pendingRotations[_pendingCount++] = cast.RotationRad;
            _pendingCasts = cast.ActionId >= AnnihilationFFirst ? 12 : 6;
            InitIfReady();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_sequenceCount == 0)
                return;

            if (cast.ActionId is not (BasicTrainingFFirst or BasicTrainingFRest or AnnihilationFFirst or AnnihilationFRest))
                return;

            for (var i = _sequenceCount - 1; i >= 0; i--)
            {
                _sequences[i].Remaining--;
                if (_sequences[i].Remaining <= 0)
                {
                    if (i < _sequenceCount - 1)
                        _sequences[i] = _sequences[_sequenceCount - 1];
                    _sequenceCount--;
                }
                else
                {
                    _sequences[i].FacingRad = MechanicsMath.NormalizeSignedAngle(_sequences[i].FacingRad + _sequences[i].IncrementRad);
                    _sequences[i].NextActivationSec = nowSec + IntervalSec;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _sequenceCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _sequences[i].NextActivationSec + 2.5f)
                {
                    if (i < _sequenceCount - 1)
                        _sequences[i] = _sequences[_sequenceCount - 1];
                    _sequenceCount--;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_sequenceCount == 0)
                return;

            var center = CE32RiseOfTheRobotsModule.ArenaCenter;
            for (var i = 0; i < _sequenceCount; i++)
            {
                ref readonly var s = ref _sequences[i];
                var angVel = s.IncrementRad / IntervalSec;
                var spec = HazardSpec.Cone(
                    center,
                    s.FacingRad,
                    radiusYalms: 100f,
                    halfAngleRad: HalfAngleRad,
                    startSec: world.NowSec,
                    endSec: s.NextActivationSec,
                    id: BasicTrainingFFirst + (uint)i,
                    isRotating: true,
                    angularVelocityRadPerSec: angVel,
                    motionRefSec: world.NowSec);
                sink.SubmitHazard(in spec);
            }

            // Stay close to arena center during rotating cones (mirrors BMR SDInvertedCircle(center, 3f)).
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = center,
                RadiusYalms = 3f,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 4f,
                StartSec = world.NowSec,
                EndSec = _sequences[0].NextActivationSec,
                IsMandatory = false,
                RequiresExactOccupancy = false
            });
        }

        private void InitIfReady()
        {
            if (_pendingCount != 2 || MathF.Abs(_pendingIncrementRad) < 0.01f)
                return;

            _sequenceCount = 2;
            for (var i = 0; i < 2; i++)
            {
                _sequences[i] = new RotatingSequence
                {
                    FacingRad = _pendingRotations[i],
                    IncrementRad = _pendingIncrementRad,
                    NextActivationSec = _pendingActivationSec,
                    Remaining = _pendingCasts > 0 ? _pendingCasts : 6
                };
            }

            _pendingCount = 0;
            _pendingIncrementRad = 0f;
            _pendingCasts = 0;
        }
    }

    private sealed class CE32OrderTowersComponent : EncounterComponent
    {
        private const uint DivideByThreeActionId = 20677u;
        private const uint DivideByFourActionId = 20678u;
        private const uint DivideByFiveActionId = 20679u;
        private const uint IndivisibleActionId = 20680u;

        // N (1), E (2), S (3), W (4) at 20y from arena center (104, 237).
        public static readonly Vector2[] TowerPositions =
        [
            new(104f, 217f),
            new(124f, 237f),
            new(104f, 257f),
            new(84f, 237f)
        ];

        private bool _active;
        private uint _divisor;
        private uint _activeActionId;
        private float _endSec;

        public CE32OrderTowersComponent(EncounterModule module)
            : base(module)
        {
        }

        public bool IsOrderActive => _active;
        public float OrderEndSec => _endSec;

        public override void Reset()
        {
            _active = false;
            _divisor = 0u;
            _activeActionId = 0u;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(DivideByThreeActionId);
            sink.RegisterOwnedActionId(DivideByFourActionId);
            sink.RegisterOwnedActionId(DivideByFiveActionId);
            sink.RegisterOwnedActionId(IndivisibleActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            uint divisor;
            switch (cast.ActionId)
            {
                case DivideByThreeActionId:
                    divisor = 3u;
                    break;
                case DivideByFourActionId:
                    divisor = 4u;
                    break;
                case DivideByFiveActionId:
                    divisor = 5u;
                    break;
                case IndivisibleActionId:
                    divisor = 0u;
                    break;
                default:
                    return;
            }

            _active = true;
            _divisor = divisor;
            _activeActionId = cast.ActionId;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 16f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is DivideByThreeActionId or DivideByFourActionId or DivideByFiveActionId or IndivisibleActionId)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public bool TryGetFirstSolution(uint maxHp, out bool outsideSafe, out uint targetNumber)
        {
            outsideSafe = false;
            targetNumber = 0u;
            if (!_active || maxHp == 0u || maxHp > 9u)
                return false;

            for (var j = 0u; j < 5u; j++)
            {
                var value = maxHp + j;
                var isMatch = _divisor == 0u ? IsPrime(value) : (value % _divisor) == 0u;
                if (isMatch)
                {
                    outsideSafe = j == 0u;
                    targetNumber = j;
                    return true;
                }
            }

            return false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var maxHp = world.Player.MaxHp;
            if (maxHp == 0u || maxHp > 9u)
                return;

            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            var outsideSafe = false;

            for (var j = 0u; j < 5u; j++)
            {
                var value = maxHp + j;
                var isMatch = _divisor == 0u ? IsPrime(value) : (value % _divisor) == 0u;
                if (j == 0u)
                {
                    if (isMatch)
                        outsideSafe = true;
                    continue;
                }

                var towerPos = TowerPositions[j - 1u];
                if (outsideSafe)
                {
                    if (!isMatch)
                    {
                        var spec = HazardSpec.Circle(towerPos, 5f, world.NowSec, _endSec, id: _activeActionId + j, dangerWeight: 3f, actionId: _activeActionId);
                        sink.SubmitHazard(in spec);
                    }
                }
                else if (isMatch)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = towerPos,
                        RadiusYalms = 5f,
                        TargetPartyMask = selfMask,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }
        }

        private static bool IsPrime(uint n)
        {
            if (n < 2u)
                return false;
            if (n == 2u || n == 3u)
                return true;
            if ((n % 2u) == 0u || (n % 3u) == 0u)
                return false;
            for (var i = 5u; i * i <= n; i += 6u)
            {
                if ((n % i) == 0u || (n % (i + 2u)) == 0u)
                    return false;
            }
            return true;
        }
    }

    private sealed class CE32OrderForcedMarchComponent : EncounterComponent
    {
        private const uint ForwardMarchStatusId = 1293u;
        private const uint AboutFaceStatusId = 1294u;
        private const uint LeftFaceStatusId = 1295u;
        private const uint RightFaceStatusId = 1296u;
        private const float ForbiddenHalfAngleRad = 175f * (MathF.PI / 180f);
        // Fixed diagonal direction (45 deg NE) for the outside-safe case; avoids System.Random.
        private const float DefaultDiagonalFacingRad = 135f * (MathF.PI / 180f);

        private readonly CE32OrderTowersComponent _towers;
        private bool _hasMarch;
        private float _moveOffsetRad;
        private float _marchEndSec;

        public CE32OrderForcedMarchComponent(EncounterModule module, CE32OrderTowersComponent towers)
            : base(module)
        {
            _towers = towers;
        }

        public override void Reset()
        {
            _hasMarch = false;
            _moveOffsetRad = 0f;
            _marchEndSec = 0f;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer)
                return;

            switch (status.StatusId)
            {
                case ForwardMarchStatusId:
                    _moveOffsetRad = 0f;
                    break;
                case AboutFaceStatusId:
                    _moveOffsetRad = MathF.PI;
                    break;
                case LeftFaceStatusId:
                    _moveOffsetRad = MathF.PI * 0.5f;
                    break;
                case RightFaceStatusId:
                    _moveOffsetRad = -MathF.PI * 0.5f;
                    break;
                default:
                    return;
            }

            _hasMarch = true;
            _marchEndSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer)
                return;

            if (status.StatusId is ForwardMarchStatusId or AboutFaceStatusId or LeftFaceStatusId or RightFaceStatusId)
                _hasMarch = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_hasMarch && world.NowSec > _marchEndSec + 0.5f)
                _hasMarch = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_hasMarch || !_towers.TryGetFirstSolution(world.Player.MaxHp, out var outsideSafe, out var targetNumber))
                return;

            var center = CE32RiseOfTheRobotsModule.ArenaCenter;
            float marchTargetRad;
            Vector2 standAnchor;

            if (outsideSafe)
            {
                marchTargetRad = DefaultDiagonalFacingRad;
                standAnchor = center + (MechanicsMath.DirectionFromFacing(DefaultDiagonalFacingRad) * 4f);
            }
            else
            {
                var towerPos = CE32OrderTowersComponent.TowerPositions[targetNumber - 1u];
                marchTargetRad = MechanicsMath.FacingBetween(center, towerPos);
                standAnchor = center + (MechanicsMath.DirectionFromFacing(marchTargetRad) * 4f);
            }

            var desiredFacingRad = MechanicsMath.NormalizeSignedAngle(marchTargetRad - _moveOffsetRad);
            var forbiddenCenterRad = MechanicsMath.NormalizeSignedAngle(desiredFacingRad + MathF.PI);

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = standAnchor,
                RadiusYalms = 3f,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 7f,
                StartSec = world.NowSec,
                EndSec = _marchEndSec,
                IsMandatory = false,
                RequiresExactOccupancy = false
            });

            sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
            {
                CenterAngleRad = forbiddenCenterRad,
                HalfAngleRad = ForbiddenHalfAngleRad,
                ActivateAtSec = world.NowSec,
                ExpireAtSec = _marchEndSec,
                IsReturnStun = false
            });
        }
    }

    // =========================================================================
    // CE33: Where Strode the Behemoth (Boss: 0x2DCB)
    // =========================================================================

    private sealed class CE33WhereStrodeTheBehemothModule : EncounterModule
    {
        public CE33WhereStrodeTheBehemothModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(231f, 95f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE33WhereStrodeTheBehemoth.cs
            ActivatePersistentComponent(new CE33ThunderboltComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20198u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 18f, 1.0471976f, actionId: 20193u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 0x1E972Cu, dropActionId: 20196u));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 20194u, 30f, [0x2DCCu], mode: LineOfSightMode.Radial));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20200u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20201u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class CE33ThunderboltComponent : EncounterComponent
    {
        private const uint BestialCorpseDataId = 0x2DCCu;
        private const uint ZombieJuiceFirstActionId = 20196u;
        private const uint ZombieBreathActionId = 20198u;
        private const uint ThunderboltActionId = 20197u;
        private const float HalfAngleRad = MathF.PI * 0.25f;
        private const int MaxCorpses = 16;
        private const int MaxAoes = 8;

        private struct CorpseSnapshot
        {
            public Vector2 PosXZ;
            public float FacingRad;
        }

        private struct ConeAoe
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly CorpseSnapshot[] _corpses = new CorpseSnapshot[MaxCorpses];
        private int _corpseCount;
        private readonly ConeAoe[] _aoes = new ConeAoe[MaxAoes];
        private int _aoeCount;

        public CE33ThunderboltComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_corpses, 0, _corpseCount);
            Array.Clear(_aoes, 0, _aoeCount);
            _corpseCount = 0;
            _aoeCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(ThunderboltActionId);
        }

        public override void Update(in EncounterWorldView world)
        {
            _corpseCount = 0;
            for (var i = 0; i < world.Actors.Length && _corpseCount < MaxCorpses; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != BestialCorpseDataId)
                    continue;

                _corpses[_corpseCount++] = new CorpseSnapshot
                {
                    PosXZ = a.PosXZ,
                    FacingRad = a.FacingRad
                };
            }

            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1.0f)
                {
                    var remaining = _aoeCount - i - 1;
                    if (remaining > 0)
                        Array.Copy(_aoes, i + 1, _aoes, i, remaining);
                    _aoes[--_aoeCount] = default;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == ThunderboltActionId)
            {
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
                return;
            }

            if (cast.ActionId == ZombieJuiceFirstActionId)
            {
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _corpseCount; i++)
                {
                    if (Vector2.DistanceSquared(_corpses[i].PosXZ, loc) <= 36f)
                    {
                        AddAoe(_corpses[i].PosXZ, _corpses[i].FacingRad, nowSec);
                        return;
                    }
                }
            }
            else if (cast.ActionId == ZombieBreathActionId)
            {
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var forward = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                var right = new Vector2(-forward.Y, forward.X);

                for (var i = 0; i < _corpseCount; i++)
                {
                    var delta = _corpses[i].PosXZ - loc;
                    var along = Vector2.Dot(delta, forward);
                    var across = MathF.Abs(Vector2.Dot(delta, right));
                    // Rect lenFront=60, lenBack=0, halfWidth=3 + corpse hitbox 4.35 = 7.35.
                    if (along >= 0f && along <= 60f && across <= 7.35f)
                        AddAoe(_corpses[i].PosXZ, _corpses[i].FacingRad, nowSec);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, 45f, HalfAngleRad, a.StartSec, a.EndSec, id: ThunderboltActionId + (uint)i, actionId: ThunderboltActionId);
                sink.SubmitHazard(in spec);
            }
        }

        private void AddAoe(Vector2 originXZ, float facingRad, float nowSec)
        {
            if (_aoeCount >= MaxAoes)
                return;

            _aoes[_aoeCount++] = new ConeAoe
            {
                OriginXZ = originXZ,
                FacingRad = facingRad,
                StartSec = nowSec,
                EndSec = nowSec + 12.8f
            };
        }
    }

    // =========================================================================
    // CE34: Trampled Under Hoof (Boss: 0x2ECF)
    // =========================================================================

    private sealed class CE34TrampledUnderHoofModule : EncounterModule
    {
        public static readonly Vector2 ArenaCenter = new(-450f, 262f);

        public CE34TrampledUnderHoofModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE34TrampledUnderHoof.cs
            ActivatePersistentComponent(new CE34AddPriorityComponent(this));
            ActivatePersistentComponent(new CE34ArenaChangeComponent(this));
            ActivatePersistentComponent(new CE34GlimmerInTheDarkComponent(this));
            ActivatePersistentComponent(new CE34DemonEyeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20964u, HazardShape.Cone, 40f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20966u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 20967u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20968u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class CE34AddPriorityComponent : EncounterComponent
    {
        private const uint EalesGolemDataId = 0x2D89u;
        private const uint AquiliferDataId = 0x2D8Au;

        public CE34AddPriorityComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.IsDead || !a.IsTargetable || !a.IsHostile)
                    continue;

                if (a.DataId is EalesGolemDataId or AquiliferDataId)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "focus_add"
                    });
                    return;
                }
            }
        }
    }

    private sealed class CE34ArenaChangeComponent : EncounterComponent
    {
        private const uint BullHornActionId = 20968u;
        private const uint DeathwallDataId = 0x1EB030u;

        private bool _donutActive;
        private float _startSec;
        private float _endSec;

        public CE34ArenaChangeComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _donutActive = false;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != BullHornActionId)
                return;

            _donutActive = true;
            _startSec = nowSec;
            _endSec = nowSec + 6f;
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != DeathwallDataId)
                return;

            Module.SetArenaModifier(12, 22, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(CE34TrampledUnderHoofModule.ArenaCenter, 20f));
            _donutActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_donutActive && world.NowSec > _endSec + 0.5f)
                _donutActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_donutActive)
                return;

            var spec = HazardSpec.Donut(CE34TrampledUnderHoofModule.ArenaCenter, 20f, 25f, _startSec, _endSec, id: BullHornActionId, dangerWeight: 2f, actionId: BullHornActionId);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class CE34GlimmerInTheDarkComponent : EncounterComponent
    {
        private const uint DemonicEye2DataId = 0x2ED1u;
        private const uint GlimmerActionId = 20963u;
        private const int MaxEyes = 8;

        private struct EyeAoe
        {
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public int CastCount;
        }

        private readonly EyeAoe[] _eyes = new EyeAoe[MaxEyes];
        private int _count;

        public CE34GlimmerInTheDarkComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_eyes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(GlimmerActionId);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != DemonicEye2DataId || _count >= MaxEyes)
                return;

            _eyes[_count++] = new EyeAoe
            {
                OriginXZ = actor.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + 4.9f,
                CastCount = 0
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != GlimmerActionId)
                return;

            var pos = caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_eyes[i].OriginXZ, pos) <= 0.01f)
                {
                    _eyes[i].CastCount++;
                    if (_eyes[i].CastCount >= 10)
                        RemoveAt(i);
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _eyes[i].EndSec + 12f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _eyes[i];
                var spec = HazardSpec.Circle(e.OriginXZ, 6f, e.StartSec, e.EndSec, id: GlimmerActionId + (uint)i, actionId: GlimmerActionId);
                sink.SubmitHazard(in spec);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_eyes, index + 1, _eyes, index, remaining);
            _eyes[--_count] = default;
        }
    }

    private sealed class CE34DemonEyeComponent : EncounterComponent
    {
        private const uint FalseDemonEyeActionId = 20962u;
        private const uint DemonEyeActionId = 20961u;
        private const int MaxEyes = 8;

        private struct EyeGaze
        {
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly EyeGaze[] _eyes = new EyeGaze[MaxEyes];
        private int _count;
        private bool _inverted;

        public CE34DemonEyeComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_eyes, 0, _count);
            _count = 0;
            _inverted = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(FalseDemonEyeActionId);
            sink.RegisterOwnedActionId(DemonEyeActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == FalseDemonEyeActionId && _count < MaxEyes)
            {
                _eyes[_count++] = new EyeGaze
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                };
            }
            else if (cast.ActionId == DemonEyeActionId)
            {
                _inverted = true;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == FalseDemonEyeActionId)
            {
                Array.Clear(_eyes, 0, _count);
                _count = 0;
                _inverted = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _eyes[i].EndSec + 0.5f)
                {
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_eyes, i + 1, _eyes, i, remaining);
                    _eyes[--_count] = default;
                }
            }
            if (_count == 0)
                _inverted = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _eyes[i];
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Gaze,
                    OriginXZ = e.OriginXZ,
                    StartSec = e.StartSec,
                    EndSec = e.EndSec,
                    ExtraParam = _inverted ? 1 : 0,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }
    }
}
