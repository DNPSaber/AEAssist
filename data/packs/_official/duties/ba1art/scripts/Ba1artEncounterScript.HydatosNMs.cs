using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ba1art;

public sealed partial class Ba1artEncounterScript
{
    private const float DegToRad = MathF.PI / 180f;

    // -------------------------------------------------------------------------
    // Shared Hydatos zero-alloc helper components
    // -------------------------------------------------------------------------

    /// <summary>Suppresses pointless adds by DataId using PriorityTargetKind.Forbidden.</summary>
    private sealed class ForbiddenDataIdsComponent : EncounterComponent
    {
        private readonly uint[] _dataIds;
        private readonly string _reasonCode;

        public ForbiddenDataIdsComponent(EncounterModule module, uint[] dataIds, string reasonCode)
            : base(module)
        {
            _dataIds = dataIds ?? [];
            _reasonCode = reasonCode;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _dataIds.Length; i++)
            {
                var dataId = _dataIds[i];
                if (dataId == 0u)
                    continue;

                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    DataId = dataId,
                    Kind = PriorityTargetKind.Forbidden,
                    Priority = 100,
                    ReasonCode = _reasonCode
                });
            }
        }
    }

    /// <summary>Emits both CombatHintKind.Dispel and PriorityTargetKind.Dispel for enemies holding a status ID.</summary>
    private sealed class DispelStatusComponent : EncounterComponent
    {
        private readonly uint _statusId;
        private readonly string _reasonCode;

        public DispelStatusComponent(EncounterModule module, uint statusId, string reasonCode)
            : base(module)
        {
            _statusId = statusId;
            _reasonCode = reasonCode;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var statuses = world.Statuses;
            for (var i = 0; i < statuses.Length; i++)
            {
                ref readonly var s = ref statuses[i];
                if (s.StatusId != _statusId || s.TargetEntityId == 0UL)
                    continue;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Dispel,
                    SourceEntityId = s.SourceEntityId,
                    TargetEntityId = s.TargetEntityId,
                    ActionOrStatusId = _statusId,
                    TriggerAtSec = world.NowSec + MathF.Max(0.5f, s.RemainingSec),
                    Severity = 3,
                    HintCode = _reasonCode
                });

                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = s.TargetEntityId,
                    Kind = PriorityTargetKind.Dispel,
                    Priority = 15,
                    ReasonCode = _reasonCode
                });
            }
        }
    }

    /// <summary>Multi-action, multi-caster gaze component with optional range limit (zero allocation).</summary>
    private sealed class MultiCastGazeComponent : EncounterComponent
    {
        private const int MaxActive = 8;

        private struct ActiveGaze
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly uint[] _actionIds;
        private readonly float _rangeYalmsSq;
        private readonly ActiveGaze[] _entries = new ActiveGaze[MaxActive];
        private int _count;

        public MultiCastGazeComponent(EncounterModule module, uint[] actionIds, float rangeYalms = 0f)
            : base(module)
        {
            _actionIds = actionIds ?? [];
            _rangeYalmsSq = rangeYalms > 0f ? rangeYalms * rangeYalms : 0f;
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
            {
                if (_actionIds[i] != 0u)
                    sink.RegisterOwnedActionId(_actionIds[i]);
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!MatchesAction(cast.ActionId) || _count >= MaxActive)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;

            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                {
                    _entries[i].OriginXZ = origin;
                    _entries[i].StartSec = nowSec;
                    _entries[i].EndSec = endSec;
                    return;
                }
            }

            _entries[_count++] = new ActiveGaze
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                OriginXZ = origin,
                StartSec = nowSec,
                EndSec = endSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!MatchesAction(cast.ActionId))
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var playerPos = world.Player.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (_rangeYalmsSq > 0f && Vector2.DistanceSquared(playerPos, e.OriginXZ) > _rangeYalmsSq)
                    continue;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Gaze,
                    OriginXZ = e.OriginXZ,
                    StartSec = e.StartSec,
                    EndSec = e.EndSec,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private bool MatchesAction(uint actionId)
        {
            for (var i = 0; i < _actionIds.Length; i++)
            {
                if (_actionIds[i] == actionId)
                    return true;
            }
            return false;
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    // -------------------------------------------------------------------------
    // 1. Stegodon (OID 0x2742, Hydatos NM)
    // Source: Stormblood/Foray/Hydatos/Stegodon.cs
    // -------------------------------------------------------------------------
    private sealed class StegodonModule : EncounterModule
    {
        private const uint OidBoss = 0x2742u;
        private const uint AidTrunkTawse = 14938u;
        private const uint AidTuskCharge1 = 14939u;
        private const uint AidTuskCharge2 = 14940u;
        private const uint AidTuskCharge3 = 14945u;
        private const uint AidSiphon = 14941u;
        private const uint AidTuskButt = 14942u;
        private const uint AidRear = 14953u;
        private const uint AidRockOfAges = 14954u;

        public StegodonModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidBoss], priority: 10, reasonCode: "focus_boss"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTrunkTawse, HazardShape.Cone, 10f, 60f * DegToRad, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTuskCharge1, HazardShape.Rect, 0f, 5f, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTuskCharge2, HazardShape.Rect, 0f, 5f, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTuskCharge3, HazardShape.Rect, 0f, 5f, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidSiphon, HazardShape.Cone, 40f, 30f * DegToRad, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidRear, HazardShape.Circle, 14f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidRockOfAges, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new TuskButtComponent(this));
        }

        /// <summary>Follow-up cone (10y, 60 deg half-angle) triggered 2.6s after Siphon finishes, cleared on TuskButt event cast.</summary>
        private sealed class TuskButtComponent : EncounterComponent
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _activateAtSec;
            private float _expireAtSec;
            private ulong _casterId;

            public TuskButtComponent(EncounterModule module)
                : base(module)
            {
            }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTuskButt);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSiphon)
                    return;

                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                _active = true;
                _casterId = caster.EntityId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _activateAtSec = castEnd + 2.6f;
                _expireAtSec = _activateAtSec + 2.0f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTuskButt)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec >= _expireAtSec)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var endSec = _activateAtSec > world.NowSec ? _activateAtSec : _expireAtSec;
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Cone(_originXZ, _facingRad, 10f, 60f * DegToRad, startSec, endSec, ownerEntityId: _casterId, id: AidTuskButt, actionId: AidTuskButt));
            }
        }
    }

    // -------------------------------------------------------------------------
    // 2. Molech (OID 0x275D, Hydatos NM)
    // Source: Stormblood/Foray/Hydatos/Molech.cs
    // -------------------------------------------------------------------------
    private sealed class MolechModule : EncounterModule
    {
        private const uint OidBoss = 0x275Du;
        private const uint OidAdulator = 0x275Eu;
        private const uint AidW11TonzeSwipe = 14972u;
        private const uint AidW111TonzeSwing = 14973u;
        private const uint AidW111TonzeSwingBig = 14974u;
        private const uint AidW111TonzeSwingAdds = 14979u;
        private const uint AidZoomIn = 14980u;

        public MolechModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ForbiddenDataIdsComponent(this, [OidAdulator], "pointless_adulator"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidBoss], priority: 10, reasonCode: "focus_boss"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidW11TonzeSwipe, HazardShape.Cone, 9f, 60f * DegToRad, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidW111TonzeSwing, HazardShape.Circle, 13f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidW111TonzeSwingAdds, HazardShape.Circle, 13f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidW111TonzeSwingBig, HazardShape.Circle, 20f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidZoomIn, HazardShape.Rect, 0f, 4f, isChargeRect: true));
        }
    }

    // -------------------------------------------------------------------------
    // 3. Piasa (OID 0x2762, Hydatos NM)
    // Source: Stormblood/Foray/Hydatos/Piasa.cs
    // -------------------------------------------------------------------------
    private sealed class PiasaModule : EncounterModule
    {
        private const uint OidBoss = 0x2762u;
        private const uint OidPlumePortentious = 0x2764u;
        private const uint AidFeathercut = 15335u;
        private const uint AidThermalTumult = 15274u;
        private const uint AidWingbeat = 15271u;

        public PiasaModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidBoss], priority: 10, reasonCode: "focus_boss"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidFeathercut, HazardShape.Rect, 10f, 2f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidWingbeat, HazardShape.Cone, 12f, 30f * DegToRad, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new ThermalTumultComponent(this));
        }

        /// <summary>Predicts 20y circle sleep AoE on the PlumePortentious best aligned with Feathercut's facing.</summary>
        private sealed class ThermalTumultComponent : EncounterComponent
        {
            private bool _hasPending;
            private Vector2 _pendingCasterPos;
            private Vector2 _pendingDir;
            private float _pendingActivateAtSec;

            private bool _active;
            private ulong _targetEntityId;
            private Vector2 _targetPosXZ;
            private float _activateAtSec;
            private float _expireAtSec;

            public ThermalTumultComponent(EncounterModule module)
                : base(module)
            {
            }

            public override void Reset()
            {
                _hasPending = false;
                _active = false;
                _targetEntityId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidThermalTumult);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFeathercut)
                    return;

                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f;
                _hasPending = true;
                _pendingCasterPos = caster.PosXZ;
                _pendingDir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                _pendingActivateAtSec = castEnd + 2.3f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidThermalTumult)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_hasPending)
                {
                    _hasPending = false;
                    var bestDot = 0f;
                    var found = false;
                    var bestId = 0UL;
                    var bestPos = Vector2.Zero;

                    var actors = world.Actors;
                    for (var i = 0; i < actors.Length; i++)
                    {
                        ref readonly var a = ref actors[i];
                        if (a.DataId != OidPlumePortentious || a.IsDead)
                            continue;

                        var rel = MechanicsMath.NormalizeOrDefault(a.PosXZ - _pendingCasterPos, Vector2.Zero);
                        var dot = Vector2.Dot(_pendingDir, rel);
                        if (dot > bestDot)
                        {
                            bestDot = dot;
                            bestId = a.EntityId;
                            bestPos = a.PosXZ;
                            found = true;
                        }
                    }

                    if (found)
                    {
                        _active = true;
                        _targetEntityId = bestId;
                        _targetPosXZ = bestPos;
                        _activateAtSec = _pendingActivateAtSec;
                        _expireAtSec = _pendingActivateAtSec + 2.0f;
                    }
                }

                if (_active && world.NowSec >= _expireAtSec)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var endSec = _activateAtSec > world.NowSec ? _activateAtSec : _expireAtSec;
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(_targetPosXZ, 20f, startSec, endSec, ownerEntityId: _targetEntityId, id: AidThermalTumult, actionId: AidThermalTumult));
            }
        }
    }

    // -------------------------------------------------------------------------
    // 4. Daphne (OID 0x2744, Hydatos NM)
    // Source: Stormblood/Foray/Hydatos/Daphne.cs
    // -------------------------------------------------------------------------
    private sealed class DaphneModule : EncounterModule
    {
        private const uint OidBoss = 0x2744u;
        private const uint AidSpellwindCast = 15031u;
        private const uint AidUpburst = 15025u;
        private const uint AidRoilingReach = 15029u;
        private const uint AidWallop = 15027u;
        private const uint AidChillingGlare = 15030u;
        private const uint AidNetherwater = 15033u;
        private const uint AidSpiritus = 15417u;
        private const uint IconStackmarker = 62u;

        public DaphneModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidBoss], priority: 10, reasonCode: "focus_boss"));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidSpellwindCast, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidUpburst, HazardShape.Circle, 8f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidRoilingReach, HazardShape.Cross, 32f, 3.5f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidWallop, HazardShape.Rect, 50f, 3.5f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new MultiCastGazeComponent(this, [AidChillingGlare], rangeYalms: 40f));
            ActivatePersistentComponent(new StackWithIconComponent(this, IconStackmarker, AidNetherwater, 6f, durationSec: 4.9f, repeatCount: 1));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidSpiritus, HazardShape.Cone, 5f, 30f * DegToRad, originSource: AoeOriginSource.CastLocation));
        }
    }

    // -------------------------------------------------------------------------
    // 5. Ceto (OID 0x2765, Hydatos NM)
    // Source: Stormblood/Foray/Hydatos/Ceto.cs
    // -------------------------------------------------------------------------
    private sealed class CetoModule : EncounterModule
    {
        private const uint OidBoss = 0x2765u;
        private const uint OidFaithlessGuard = 0x2767u;
        private const uint AidSickleStrike = 15466u;
        private const uint AidPetrifactionBoss = 15469u;
        private const uint AidPetrifactionAdds = 15475u;
        private const uint AidAbyssalReaper = 15468u;
        private const uint AidCircleOfFlames = 15472u;
        private const uint AidTailSlap = 15471u;
        private const uint AidPetrattractionVisual = 15473u;
        private const uint AidPetrattraction = 15476u;
        private const uint AidGrimFate = 15451u;
        private const uint AidDesolation = 15453u;
        private const uint AidCircleBlade1 = 15470u;
        private const uint AidCircleBlade2 = 15448u;
        private const uint AidFireToss = 15449u;

        public CetoModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ForbiddenDataIdsComponent(this, [OidFaithlessGuard], "pointless_faithless_guard"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidBoss], priority: 10, reasonCode: "focus_boss"));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidSickleStrike, Severity = 3, HintCode = "tankbuster" }
            ]));
            ActivatePersistentComponent(new MultiCastGazeComponent(this, [AidPetrifactionBoss, AidPetrifactionAdds], rangeYalms: 50f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidAbyssalReaper, HazardShape.Circle, 18f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidCircleOfFlames, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTailSlap, HazardShape.Cone, 12f, 60f * DegToRad, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidGrimFate, HazardShape.Cone, 8f, 60f * DegToRad, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidDesolation, HazardShape.Rect, 12f, 4f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidCircleBlade1, HazardShape.Circle, 7f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidCircleBlade2, HazardShape.Circle, 7f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidFireToss, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new PetrattractionComponent(this));
        }

        /// <summary>Tracks 50y pull (Kind.TowardsOrigin) triggered by PetrattractionVisual (15473) and cleared by Petrattraction (15476).</summary>
        private sealed class PetrattractionComponent : EncounterComponent
        {
            private const int MaxPulls = 8;

            private struct PullEntry
            {
                public Vector2 OriginXZ;
                public float CasterRadius;
                public float StartSec;
                public float EndSec;
            }

            private readonly PullEntry[] _pulls = new PullEntry[MaxPulls];
            private int _count;

            public PetrattractionComponent(EncounterModule module)
                : base(module)
            {
            }

            public override void Reset()
            {
                Array.Clear(_pulls, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidPetrattractionVisual);
                sink.RegisterOwnedActionId(AidPetrattraction);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPetrattractionVisual || _count >= MaxPulls)
                    return;

                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
                _pulls[_count++] = new PullEntry
                {
                    OriginXZ = caster.PosXZ,
                    CasterRadius = caster.HitboxRadius,
                    StartSec = nowSec,
                    EndSec = castEnd + 1.4f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPetrattraction || _count == 0)
                    return;

                var bestIdx = 0;
                var bestDistSq = float.PositiveInfinity;
                for (var i = 0; i < _count; i++)
                {
                    var dSq = Vector2.DistanceSquared(_pulls[i].OriginXZ, caster.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }
                RemoveAt(bestIdx);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _pulls[i].EndSec + 1.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var playerPos = world.Player.PosXZ;
                var playerRadius = world.Player.HitboxRadius;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var p = ref _pulls[i];
                    var dist = Vector2.Distance(playerPos, p.OriginXZ);
                    if (dist > 50f)
                        continue;

                    var pullDist = MathF.Min(50f, MathF.Max(0f, dist - p.CasterRadius - playerRadius));
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = p.OriginXZ,
                        DistanceYalms = -pullDist,
                        StartSec = p.StartSec,
                        EndSec = p.EndSec,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_pulls, index + 1, _pulls, index, remaining);
                _pulls[--_count] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // 6. Provenance Watcher (OID 0x2686, Hydatos NM)
    // Source: Stormblood/Foray/Hydatos/ProvenanceWatcher.cs
    // -------------------------------------------------------------------------
    private sealed class ProvenanceWatcherModule : EncounterModule
    {
        private const uint OidBoss = 0x2686u;
        private const uint OidCharybdis = 0x2768u;
        private const uint AidTheScarletPrice = 15001u;
        private const uint AidTheScarletWhisper = 15000u;
        private const uint AidEuhedralSwat = 14992u;
        private const uint AidTouchdown = 14993u;
        private const uint AidPillarImpact = 15346u;
        private const uint AidPillarPierce = 15344u;
        private const uint AidThunderstorm = 15005u;
        private const uint AidIceAndLevin = 14997u;
        private const uint AidChillstorm = 15006u;
        private const uint AidCharybdis = 15002u;
        private const uint AidHotTailFirst = 14999u;
        private const uint AidHotTailSecond = 15007u;
        private const uint AidAkhMornFirst = 14994u;
        private const uint AidAkhMornRest = 14995u;

        public ProvenanceWatcherModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidBoss], priority: 10, reasonCode: "focus_boss"));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, actionId: AidTheScarletPrice, isTankBuster: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTheScarletWhisper, HazardShape.Cone, 22f, 60f * DegToRad, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidEuhedralSwat, HazardShape.Rect, 100f, 13f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new TouchdownRaidwideComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidPillarImpact, HazardShape.Circle, 6.5f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidPillarPierce, HazardShape.Rect, 52.5f, 5f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidThunderstorm, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new IceAndLevinComponent(this));
            ActivatePersistentComponent(new CharybdisComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidHotTailFirst, HazardShape.Rect, 77f, 8f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new HotTailSecondComponent(this));
            ActivatePersistentComponent(new AkhMornComponent(this));
        }

        /// <summary>Raidwide hint scheduled 3.1s after EuhedralSwat event cast, cleared on Touchdown.</summary>
        private sealed class TouchdownRaidwideComponent : EncounterComponent
        {
            private bool _active;
            private float _triggerAtSec;

            public TouchdownRaidwideComponent(EncounterModule module)
                : base(module)
            {
            }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTouchdown);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTouchdown)
                {
                    _active = false;
                }
                else if (!_active && cast.ActionId == AidEuhedralSwat)
                {
                    _active = true;
                    _triggerAtSec = nowSec + 3.1f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _triggerAtSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidTouchdown,
                    TriggerAtSec = _triggerAtSec,
                    Severity = 3,
                    HintCode = "raidwide"
                });
            }
        }

        /// <summary>Donut (11-40y) triggered by IceAndLevin (14997) with +1.0s delay, cleared on Chillstorm (15006).</summary>
        private sealed class IceAndLevinComponent : EncounterComponent
        {
            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _endSec;

            public IceAndLevinComponent(EncounterModule module)
                : base(module)
            {
            }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidIceAndLevin);
                sink.RegisterOwnedActionId(AidChillstorm);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidIceAndLevin)
                    return;

                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _active = true;
                _casterId = caster.EntityId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = castEnd + 1.0f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidChillstorm)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 2.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Donut(_originXZ, 11f, 40f, startSec, _endSec, ownerEntityId: _casterId, id: AidChillstorm, actionId: AidChillstorm));
            }
        }

        /// <summary>Tracks spawned Charybdis (0x2768) 6y circle hazards for up to 19 ticks each.</summary>
        private sealed class CharybdisComponent : EncounterComponent
        {
            private const int MaxEntries = 32;

            private struct CharybdisEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
                public int CastsLeft;
            }

            private readonly CharybdisEntry[] _entries = new CharybdisEntry[MaxEntries];
            private int _count;

            public CharybdisComponent(EncounterModule module)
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
                sink.RegisterOwnedActionId(AidCharybdis);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidCharybdis || _count >= MaxEntries)
                    return;

                _entries[_count++] = new CharybdisEntry
                {
                    EntityId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    StartSec = nowSec,
                    EndSec = nowSec + 4f,
                    CastsLeft = 19
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCharybdis)
                    return;

                var id = caster.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EntityId != id)
                        continue;

                    if (--_entries[i].CastsLeft <= 0)
                        RemoveAt(i);
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 60f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var endSec = e.EndSec > world.NowSec ? e.EndSec : world.NowSec + 0.5f;
                    var id = AidCharybdis ^ unchecked((uint)e.EntityId);
                    sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 6f, e.StartSec, endSec, ownerEntityId: e.EntityId, id: id, actionId: AidCharybdis));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        /// <summary>Bidirectional rect (77y front + 77y back, 8y half-width) triggered by HotTailFirst event cast.</summary>
        private sealed class HotTailSecondComponent : EncounterComponent
        {
            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;

            public HotTailSecondComponent(EncounterModule module)
                : base(module)
            {
            }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHotTailSecond);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHotTailFirst)
                {
                    _active = true;
                    _casterId = caster.EntityId;
                    _originXZ = caster.PosXZ;
                    _facingRad = cast.RotationRad;
                    _endSec = nowSec + 3.1f;
                }
                else if (cast.ActionId == AidHotTailSecond)
                {
                    _active = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 2.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(_originXZ, _facingRad, 77f, 8f, startSec, _endSec, backLengthYalms: 77f, ownerEntityId: _casterId, id: AidHotTailSecond, actionId: AidHotTailSecond));
            }
        }

        /// <summary>Multi-hit stack (6y) on AkhMornFirst target, cleared after 3 AkhMornRest ticks.</summary>
        private sealed class AkhMornComponent : EncounterComponent
        {
            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;
            private int _castsLeft;

            public AkhMornComponent(EncounterModule module)
                : base(module)
            {
            }

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
                _castsLeft = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAkhMornFirst);
                sink.RegisterOwnedActionId(AidAkhMornRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidAkhMornFirst || cast.TargetEntityId == 0UL)
                    return;

                _active = true;
                _targetId = cast.TargetEntityId;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _castsLeft = 3;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || cast.ActionId != AidAkhMornRest)
                    return;

                if (--_castsLeft <= 0)
                    _active = false;
                else
                    _endSec = nowSec + 1.5f;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 10.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId)
                    return;
                if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = 6f * 0.8f,
                    TargetEntityId = _targetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }
    }

    // -------------------------------------------------------------------------
    // 7. Ovni (OID 0x2685, Hydatos NM)
    // Source: Stormblood/Foray/Hydatos/Ovni.cs
    // -------------------------------------------------------------------------
    private sealed class OvniModule : EncounterModule
    {
        private const uint OidBoss = 0x2685u;
        private const uint AidPullOfTheVoid = 14782u;
        private const uint AidConcussiveOscillation = 14783u;
        private const uint AidMegastorm = 14784u;
        private const uint AidTorrentialTorment = 14785u;
        private const uint AidRockHard = 14786u;
        private const uint AidIonStorm = 14788u;
        private const uint AidVitriolicBarrage = 14790u;
        private const uint AidPlainPound = 15431u;
        private const uint IconIonShower = 111u;
        private const uint SidDamageUp = 1766u;

        public OvniModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidBoss], priority: 10, reasonCode: "focus_boss"));
            ActivatePersistentComponent(new PullOfTheVoidComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidMegastorm, HazardShape.Donut, 40f, 5f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidConcussiveOscillation, HazardShape.Circle, 24f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidVitriolicBarrage, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidRockHard, HazardShape.Circle, 8f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTorrentialTorment, HazardShape.Cone, 56f, 22.5f * DegToRad, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new DispelStatusComponent(this, SidDamageUp, "dispel_damage_up"));
            ActivatePersistentComponent(new IonShowerComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidPlainPound, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation));
        }

        /// <summary>30y radial pull toward Ovni (minDistanceBetweenHitboxes=true).</summary>
        private sealed class PullOfTheVoidComponent : EncounterComponent
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _casterRadius;
            private float _startSec;
            private float _endSec;

            public PullOfTheVoidComponent(EncounterModule module)
                : base(module)
            {
            }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidPullOfTheVoid);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPullOfTheVoid)
                    return;

                _active = true;
                _originXZ = caster.PosXZ;
                _casterRadius = caster.HitboxRadius;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidPullOfTheVoid)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var dist = Vector2.Distance(world.Player.PosXZ, _originXZ);
                if (dist > 30f)
                    return;

                var pullDist = MathF.Min(30f, MathF.Max(0f, dist - _casterRadius - world.Player.HitboxRadius));
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = -pullDist,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        /// <summary>Ion Shower icon (111): 3x 20y spreads; targeted player is pushed >40y from boss.</summary>
        private sealed class IonShowerComponent : EncounterComponent
        {
            private const int MaxSpreads = 8;

            private struct SpreadEntry
            {
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxSpreads];
            private int _count;
            private int _numCasts;

            public IonShowerComponent(EncounterModule module)
                : base(module)
            {
            }

            public override void Reset()
            {
                Array.Clear(_spreads, 0, _count);
                _count = 0;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconIonShower);
                sink.RegisterOwnedActionId(AidIonStorm);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconIonShower || targetEntityId == 0UL)
                    return;

                _numCasts = 0;
                for (var i = 0; i < _count; i++)
                {
                    if (_spreads[i].TargetId == targetEntityId)
                    {
                        _spreads[i].StartSec = nowSec;
                        _spreads[i].EndSec = nowSec + 5f;
                        return;
                    }
                }

                if (_count < MaxSpreads)
                {
                    _spreads[_count++] = new SpreadEntry
                    {
                        TargetId = targetEntityId,
                        StartSec = nowSec,
                        EndSec = nowSec + 5f
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidIonStorm && ++_numCasts >= 3)
                {
                    Array.Clear(_spreads, 0, _count);
                    _count = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _spreads[i].EndSec + 10.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfId = world.Player.EntityId;
                var selfIdx = -1;
                for (var i = 0; i < _count; i++)
                {
                    if (_spreads[i].TargetId == selfId)
                    {
                        selfIdx = i;
                        break;
                    }
                }

                if (selfIdx >= 0)
                {
                    Vector2 bossPos;
                    var hasBoss = false;
                    if (world.HasPrimaryBoss)
                    {
                        bossPos = world.PrimaryBoss.PosXZ;
                        hasBoss = true;
                    }
                    else
                    {
                        bossPos = Vector2.Zero;
                        var actors = world.Actors;
                        for (var i = 0; i < actors.Length; i++)
                        {
                            if (actors[i].DataId == OidBoss && !actors[i].IsDead)
                            {
                                bossPos = actors[i].PosXZ;
                                hasBoss = true;
                                break;
                            }
                        }
                    }

                    if (hasBoss)
                    {
                        ref readonly var selfEntry = ref _spreads[selfIdx];
                        var endSec = selfEntry.EndSec > world.NowSec ? selfEntry.EndSec : world.NowSec + 0.5f;
                        sink.SubmitHazard(HazardSpec.Circle(
                            bossPos, 40f, selfEntry.StartSec, endSec,
                            HazardCertainty.DeterministicStatic, selfId, AidIonStorm ^ 0x4000u, dangerWeight: 3f, actionId: AidIonStorm));
                    }
                    return;
                }

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var s = ref _spreads[i];
                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;

                    var endSec = s.EndSec > world.NowSec ? s.EndSec : world.NowSec + 0.5f;
                    var id = AidIonStorm ^ unchecked((uint)s.TargetId);
                    sink.SubmitHazard(HazardSpec.Circle(
                        target.PosXZ, 20f, s.StartSec, endSec,
                        HazardCertainty.AllyOwnedDynamic, s.TargetId, id, dangerWeight: 2f, actionId: AidIonStorm));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_spreads, index + 1, _spreads, index, remaining);
                _spreads[--_count] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // 8. Phuabo (OID 0x2741, BA Support Fate phase 1)
    // Source: Stormblood/Foray/Hydatos/Tristitia.cs
    // -------------------------------------------------------------------------
    private sealed class PhuaboModule : EncounterModule
    {
        private const uint OidPhuabo = 0x2741u;
        private const uint OidTristitia = 0x2740u;
        private const uint AidSpineLash1 = 14924u;

        public PhuaboModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidPhuabo, OidTristitia], priority: 10, reasonCode: "focus_support_fate"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidSpineLash1, HazardShape.Cone, 9f, 45f * DegToRad, originSource: AoeOriginSource.CastLocation));
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            var areAddsDestroyed = true;
            var isBossTargetable = false;
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var a = ref actors[i];
                if (a.DataId == OidPhuabo && !a.IsDead)
                    areAddsDestroyed = false;
                else if (a.DataId == OidTristitia && a.IsTargetable && !a.IsDead)
                    isBossTargetable = true;
            }
            return areAddsDestroyed || isBossTargetable;
        }
    }

    // -------------------------------------------------------------------------
    // 9. Tristitia (OID 0x2740, BA Support Fate phase 2)
    // Source: Stormblood/Foray/Hydatos/Tristitia.cs
    // -------------------------------------------------------------------------
    private sealed class TristitiaModule : EncounterModule
    {
        private const uint OidPhuabo = 0x2741u;
        private const uint OidTristitia = 0x2740u;
        private const uint AidWatergaIII = 14922u;
        private const uint AidSpineLash2 = 14921u;
        private const uint AidDualcast = 15909u;
        private const uint AidMeteor = 15911u;
        private const uint AidAerogaIV1 = 15912u;
        private const uint AidAerogaIV2 = 15913u;
        private const uint AidTornadoII1 = 15914u;
        private const uint AidTornadoII2 = 15915u;
        private const uint SidShockSpikes = 199u;
        private const uint SidCriticalStrikes = 1797u;

        public TristitiaModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidTristitia, OidPhuabo], priority: 10, reasonCode: "focus_support_fate"));
            ActivatePersistentComponent(new DispelStatusComponent(this, SidShockSpikes, "dispel_shock_spikes"));
            ActivatePersistentComponent(new DispelStatusComponent(this, SidCriticalStrikes, "dispel_critical_strikes"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidWatergaIII, HazardShape.Circle, 8f, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidSpineLash2, HazardShape.Cone, 11f, 45f * DegToRad, originSource: AoeOriginSource.CastLocation));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidMeteor, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new TornadoIIAerogaIVDualCastComponent(this));
        }

        /// <summary>Handles single or Dualcast-chained Tornado II (5-40y donut) and Aeroga IV (10y circle). Emits only the active head AoE.</summary>
        private sealed class TornadoIIAerogaIVDualCastComponent : EncounterComponent
        {
            private const int MaxQueued = 4;

            private struct QueuedAoe
            {
                public bool IsDonut;
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float EndSec;
                public uint Id;
            }

            private readonly QueuedAoe[] _queue = new QueuedAoe[MaxQueued];
            private int _count;
            private bool _dualCast;
            private uint _seq = 1u;

            public TornadoIIAerogaIVDualCastComponent(EncounterModule module)
                : base(module)
            {
            }

            public override void Reset()
            {
                Array.Clear(_queue, 0, _count);
                _count = 0;
                _dualCast = false;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDualcast);
                sink.RegisterOwnedActionId(AidAerogaIV1);
                sink.RegisterOwnedActionId(AidAerogaIV2);
                sink.RegisterOwnedActionId(AidTornadoII1);
                sink.RegisterOwnedActionId(AidTornadoII2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                switch (cast.ActionId)
                {
                    case AidDualcast:
                        _dualCast = true;
                        break;
                    case AidTornadoII1:
                    {
                        var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                        Enqueue(true, caster.EntityId, origin, endSec);
                        if (_dualCast)
                        {
                            Enqueue(false, caster.EntityId, origin, endSec + 3.1f);
                            _dualCast = false;
                        }
                        break;
                    }
                    case AidAerogaIV1:
                    {
                        var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f;
                        Enqueue(false, caster.EntityId, origin, endSec);
                        if (_dualCast)
                        {
                            Enqueue(true, caster.EntityId, origin, endSec + 3.1f);
                            _dualCast = false;
                        }
                        break;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;

                switch (cast.ActionId)
                {
                    case AidTornadoII1:
                    case AidTornadoII2:
                    case AidAerogaIV1:
                    case AidAerogaIV2:
                        DequeueFirst();
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count > 0 && world.NowSec > _queue[0].EndSec + 2.0f)
                    DequeueFirst();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                ref readonly var head = ref _queue[0];
                var startSec = MathF.Max(world.NowSec, head.EndSec - 0.35f);
                var weight = _count > 1 ? 2f : 1f;
                var spec = head.IsDonut
                    ? HazardSpec.Donut(head.OriginXZ, 5f, 40f, startSec, head.EndSec, ownerEntityId: head.CasterId, id: head.Id, dangerWeight: weight, actionId: AidTornadoII1)
                    : HazardSpec.Circle(head.OriginXZ, 10f, startSec, head.EndSec, ownerEntityId: head.CasterId, id: head.Id, dangerWeight: weight, actionId: AidAerogaIV1);
                sink.SubmitHazard(in spec);
            }

            private void Enqueue(bool isDonut, ulong casterId, Vector2 originXZ, float endSec)
            {
                if (_count >= MaxQueued)
                    return;

                _queue[_count++] = new QueuedAoe
                {
                    IsDonut = isDonut,
                    CasterId = casterId,
                    OriginXZ = originXZ,
                    EndSec = endSec,
                    Id = (isDonut ? AidTornadoII1 : AidAerogaIV1) ^ (_seq++ * 2654435761u)
                };
            }

            private void DequeueFirst()
            {
                if (_count <= 0)
                    return;

                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_queue, 1, _queue, 0, remaining);
                _queue[--_count] = default;
            }
        }
    }
}
