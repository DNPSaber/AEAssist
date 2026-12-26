using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.V1sildihnsubterrane;

/// <summary>
/// Generated from BossModReborn CFC 868 for duty 'v1sildihnsubterrane' (Territory 1069).
/// Completed with full zero-allocation custom-logic parity against BMR Endwalker/Variant/V1SildihnSubterrane.
/// </summary>
public sealed class V1sildihnsubterraneEncounterScript : MultiBossEncounterScript
{
    public const string Key = "v1sildihnsubterrane";
    public const uint MapTerritoryId = 1069u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public V1sildihnsubterraneEncounterScript()
    {
        RegisterBoss(new V10DrakesModule(), [0x3CD8u]);
        RegisterBoss(new V11GeryonModule(), [0x398Bu]);
        RegisterBoss(new V12SilkieModule(), [0x39EFu]);
        RegisterBoss(new V13GladiatorModule(), [0x399Fu]);
        RegisterBoss(new V14ZelessGahModule(), [0x39A9u]);
        RegisterBoss(new V15ThorneKnightModule(), [0x3917u]);
    }

    private static void EmitSquareRingHazards(
        IMechanicSink sink,
        Vector2 center,
        float outerHalf,
        float innerHalf,
        float startSec,
        float endSec,
        uint baseId)
    {
        var stripHalf = (outerHalf - innerHalf) * 0.5f;
        if (stripHalf <= 0.01f)
            return;
        var mid = (outerHalf + innerHalf) * 0.5f;
        var north = HazardSpec.Rect(new Vector2(center.X, center.Y - mid), MathF.PI * 0.5f, outerHalf, stripHalf, startSec, endSec, backLengthYalms: outerHalf, id: baseId);
        var south = HazardSpec.Rect(new Vector2(center.X, center.Y + mid), MathF.PI * 0.5f, outerHalf, stripHalf, startSec, endSec, backLengthYalms: outerHalf, id: baseId + 1u);
        var west = HazardSpec.Rect(new Vector2(center.X - mid, center.Y), 0f, innerHalf, stripHalf, startSec, endSec, backLengthYalms: innerHalf, id: baseId + 2u);
        var east = HazardSpec.Rect(new Vector2(center.X + mid, center.Y), 0f, innerHalf, stripHalf, startSec, endSec, backLengthYalms: innerHalf, id: baseId + 3u);
        sink.SubmitHazard(in north);
        sink.SubmitHazard(in south);
        sink.SubmitHazard(in west);
        sink.SubmitHazard(in east);
    }

    private static void EmitRectRingHazards(
        IMechanicSink sink,
        Vector2 center,
        float outerHalfW,
        float outerHalfL,
        float innerHalfW,
        float innerHalfL,
        float startSec,
        float endSec,
        uint baseId)
    {
        var stripW = (outerHalfW - innerHalfW) * 0.5f;
        var stripL = (outerHalfL - innerHalfL) * 0.5f;
        if (stripL > 0.01f)
        {
            var midZ = (outerHalfL + innerHalfL) * 0.5f;
            var north = HazardSpec.Rect(new Vector2(center.X, center.Y - midZ), MathF.PI * 0.5f, outerHalfW, stripL, startSec, endSec, backLengthYalms: outerHalfW, id: baseId);
            var south = HazardSpec.Rect(new Vector2(center.X, center.Y + midZ), MathF.PI * 0.5f, outerHalfW, stripL, startSec, endSec, backLengthYalms: outerHalfW, id: baseId + 1u);
            sink.SubmitHazard(in north);
            sink.SubmitHazard(in south);
        }
        if (stripW > 0.01f)
        {
            var midX = (outerHalfW + innerHalfW) * 0.5f;
            var west = HazardSpec.Rect(new Vector2(center.X - midX, center.Y), 0f, innerHalfL, stripW, startSec, endSec, backLengthYalms: innerHalfL, id: baseId + 2u);
            var east = HazardSpec.Rect(new Vector2(center.X + midX, center.Y), 0f, innerHalfL, stripW, startSec, endSec, backLengthYalms: innerHalfL, id: baseId + 3u);
            sink.SubmitHazard(in west);
            sink.SubmitHazard(in east);
        }
    }

    private static bool PointInRect(Vector2 point, Vector2 origin, Vector2 dir, float lenFront, float lenBack, float halfWidth)
    {
        var rel = point - origin;
        var orthoL = new Vector2(dir.Y, -dir.X);
        var dotDir = Vector2.Dot(rel, dir);
        var dotNormal = Vector2.Dot(rel, orthoL);
        return dotDir >= -lenBack && dotDir <= lenFront && MathF.Abs(dotNormal) <= halfWidth;
    }

    private static float RoundAngleDeg(float rad, float stepDeg)
    {
        var deg = rad * (180f / MathF.PI);
        var rounded = MathF.Round(deg / stepDeg) * stepDeg;
        return rounded * (MathF.PI / 180f);
    }

    // -------------------------------------------------------------------------
    // V10 Drakes (0x3CD8..0x3CDC)
    // -------------------------------------------------------------------------
    private sealed class V10DrakesModule : EcsEncounterModule
    {
        public V10DrakesModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(272.09f, 55.15f), 17.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(272.09f, 55.15f), 17.5f));
            b.SimpleAoe(30678u, HazardShape.Cone, 8f, 1.0471976f, origin: AoeOriginSource.CastLocation);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new DrakesPriorityComponent(this));
        }
    }

    /// <summary>
    /// Enforces kill order: Father (0x3CD8) -> Mother (0x3CD9) -> Brother (0x3CDA) -> Sister (0x3CDB) -> Drakeling (0x3CDC).
    /// Also tracks death completion across all five drakes matching BMR V10DrakesStates Raw.Update.
    /// </summary>
    private sealed class DrakesPriorityComponent : EncounterComponent
    {
        private static readonly uint[] OrderOids = [0x3CD8u, 0x3CD9u, 0x3CDAu, 0x3CDBu, 0x3CDCu];

        public DrakesPriorityComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var orderIdx = 0; orderIdx < OrderOids.Length; orderIdx++)
            {
                var oid = OrderOids[orderIdx];
                var foundAlive = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != oid || actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                        continue;

                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "drake_order"
                    });
                    foundAlive = true;
                    break;
                }
                if (foundAlive)
                    return;
            }
        }
    }

    // -------------------------------------------------------------------------
    // V11 Geryon (0x398B)
    // -------------------------------------------------------------------------
    private sealed class V11GeryonModule : EcsEncounterModule
    {
        public V11GeryonModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(183f, 177f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(183f, 177f), 19.5f, 19.5f));
            b.SimpleAoe(29905u, HazardShape.Cone, 60f, 1.5707964f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(29900u, HazardShape.Rect, 20f, 7f, origin: AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(29901u, HazardShape.Rect, 20f, 7f, origin: AoeOriginSource.SourceActor, isCharge: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 29903u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 29906u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 29896u, severity: 3, hintCode: "raidwide");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            var explosions = new GeryonExplosionComponent(this);
            ActivatePersistentComponent(new GeryonArenaChangesComponent(this));
            ActivatePersistentComponent(explosions);
            ActivatePersistentComponent(new GeryonRunawayRunoffComponent(this, explosions));
            ActivatePersistentComponent(new GeryonSuddenlySewageComponent(this));
            ActivatePersistentComponent(new GeryonRollingBoulderComponent(this));
            ActivatePersistentComponent(new GeryonIntakeComponent(this, explosions));
            ActivatePersistentComponent(new GeryonShockwaveComponent(this));
            ActivatePersistentComponent(new GeryonGigantomillComponent(this));
            ActivatePersistentComponent(new GeryonColossalSlamComponent(this, explosions));
            ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 2013168u, dropActionId: 29910u));
        }
    }

    private sealed class GeryonArenaChangesComponent : EncounterComponent
    {
        private const ushort ModIdRoomSelect = 10;
        private const short ModPrioRoomSelect = 10;
        private const ushort ModIdArenaShrink = 20;
        private const short ModPrioArenaShrink = 20;
        private const ushort ModIdCutouts = 30;
        private const short ModPrioCutouts = 30;
        private const int MaxCutouts = 4;
        private readonly Vector2[] _pendingWarningPos = new Vector2[MaxCutouts];
        private int _pendingCount;
        private readonly ArenaCutout[] _activeCutouts = new ArenaCutout[MaxCutouts];
        private int _activeCutoutCount;
        private bool _boundsInitialized;
        private bool _outerRingActive;
        private float _outerRingEndSec;
        private float _warningEndSec;
        private Vector2 _baseCenter = new(183f, 177f);

        public GeryonArenaChangesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _pendingCount = 0;
            _activeCutoutCount = 0;
            _boundsInitialized = false;
            _outerRingActive = false;
            _outerRingEndSec = 0f;
            _warningEndSec = 0f;
            _baseCenter = new Vector2(183f, 177f);
            if (Module is V11GeryonModule ecs)
            {
                ecs.ClearArenaModifierSynced(ModIdCutouts);
                ecs.ClearArenaModifierSynced(ModIdArenaShrink);
                ecs.ClearArenaModifierSynced(ModIdRoomSelect);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_boundsInitialized && world.HasPrimaryBoss)
            {
                _boundsInitialized = true;
                var x = world.PrimaryBoss.PosXZ.X;
                if (x < -150f)
                {
                    _baseCenter = new Vector2(-213f, 101f);
                    if (Module is V11GeryonModule ecs)
                    {
                        var bounds = ArenaBoundsSpec.Rect(_baseCenter, 24.5f, 24.5f);
                        ecs.SetArenaModifierSynced(ModIdRoomSelect, ModPrioRoomSelect, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                }
                else if (x > 100f)
                {
                    _baseCenter = new Vector2(183f, 177f);
                    if (Module is V11GeryonModule ecs)
                        ecs.ClearArenaModifierSynced(ModIdRoomSelect);
                }
                else
                {
                    _baseCenter = Vector2.Zero;
                    if (Module is V11GeryonModule ecs)
                    {
                        var bounds = ArenaBoundsSpec.Rect(_baseCenter, 19.5f, 19.5f);
                        ecs.SetArenaModifierSynced(ModIdRoomSelect, ModPrioRoomSelect, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                }
            }

            if (_outerRingActive && world.NowSec > _outerRingEndSec + 0.5f)
                _outerRingActive = false;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29903u && Module.CurrentBounds.HalfWidthOrRadius > 21f)
            {
                _outerRingActive = true;
                _outerRingEndSec = nowSec + 4f;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            var idx = mapEffect.Index;
            var state = mapEffect.State;
            if (idx == 0x13 && state == 0x00080004u)
            {
                if (Module is V11GeryonModule ecs)
                {
                    var bounds = ArenaBoundsSpec.Rect(_baseCenter, 20f, 20f);
                    ecs.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in bounds);
                }
                _outerRingActive = false;
                return;
            }

            if (state == 0x00800040u && TryGetQuadrantCenter(idx, out var pos))
            {
                if (_pendingCount < MaxCutouts)
                    _pendingWarningPos[_pendingCount++] = pos;
                _warningEndSec = mapEffect.ObservedAtSec + 3f;
                return;
            }

            if (state == 0x08000400u && _pendingCount > 0 && idx is >= 0x05 and <= 0x08)
            {
                _activeCutoutCount = _pendingCount;
                for (var i = 0; i < _pendingCount; i++)
                    _activeCutouts[i] = ArenaCutout.Rect(_pendingWarningPos[i], 10f, 10f);
                _pendingCount = 0;
                if (Module is V11GeryonModule ecs)
                {
                    var bounds = ArenaBoundsSpec.CustomMultiDiff(
                        _baseCenter,
                        19.5f,
                        19.5f,
                        _activeCutouts.AsSpan(0, _activeCutoutCount));
                    ecs.SetArenaModifierSynced(ModIdCutouts, ModPrioCutouts, ArenaModifierOp.ReplaceOuter, in bounds);
                }
                return;
            }

            if (state == 0x00080004u && idx is >= 0x05 and <= 0x08)
            {
                _activeCutoutCount = 0;
                _baseCenter = new Vector2(183f, 177f);
                if (Module is V11GeryonModule ecs)
                {
                    ecs.ClearArenaModifierSynced(ModIdCutouts);
                    ecs.ClearArenaModifierSynced(ModIdArenaShrink);
                    ecs.ClearArenaModifierSynced(ModIdRoomSelect);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_outerRingActive)
                EmitSquareRingHazards(sink, _baseCenter, 24.5f, 20f, world.NowSec, _outerRingEndSec, 299031u);

            for (var i = 0; i < _pendingCount; i++)
            {
                var spec = HazardSpec.Rect(
                    _pendingWarningPos[i],
                    0f,
                    10f,
                    10f,
                    world.NowSec,
                    _warningEndSec,
                    backLengthYalms: 10f,
                    id: 299035u + (uint)i, actionId: 29903u);
                sink.SubmitHazard(in spec);
            }
        }

        private static bool TryGetQuadrantCenter(byte index, out Vector2 pos)
        {
            switch (index)
            {
                case 0x05: pos = new Vector2(173f, 167f); return true;
                case 0x06: pos = new Vector2(193f, 167f); return true;
                case 0x07: pos = new Vector2(173f, 187f); return true;
                case 0x08: pos = new Vector2(193f, 187f); return true;
                default: pos = default; return false;
            }
        }
    }

    private sealed class GeryonExplosionComponent : EncounterComponent
    {
        private const int MaxKegs = 8;
        private struct KegEntry
        {
            public Vector2 OriginXZ;
            public bool IsDonut;
            public float ActivationSec;
        }

        private readonly KegEntry[] _kegs = new KegEntry[MaxKegs];
        private int _count;
        private bool _draw = true;
        private bool _intake;
        private bool _boulders;

        public GeryonExplosionComponent(EncounterModule module) : base(module) { }

        public int Count => _count;

        public bool TryGetFirstDonut(out Vector2 pos)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_kegs[i].IsDonut)
                {
                    pos = _kegs[i].OriginXZ;
                    return true;
                }
            }
            pos = default;
            return false;
        }

        public int GetDonutPositions(Span<Vector2> buffer)
        {
            var found = 0;
            for (var i = 0; i < _count && found < buffer.Length; i++)
            {
                if (_kegs[i].IsDonut)
                    buffer[found++] = _kegs[i].OriginXZ;
            }
            return found;
        }

        public override void Reset()
        {
            _count = 0;
            _draw = true;
            _intake = false;
            _boulders = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(29908u);
            sink.RegisterOwnedActionId(29909u);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            bool isDonut;
            if (actor.DataId == 0x398Cu) // PowderKegRed
                isDonut = false;
            else if (actor.DataId == 0x39C9u) // PowderKegBlue
                isDonut = true;
            else
                return;

            if (_count >= MaxKegs)
                return;

            var delay = _intake ? 11.3f : (_boulders ? 12.3f : 14.3f);
            _kegs[_count++] = new KegEntry
            {
                OriginXZ = actor.PosXZ,
                IsDonut = isDonut,
                ActivationSec = nowSec + delay
            };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_draw || _count == 0)
                return;

            var id = cast.ActionId;
            var delay = id switch
            {
                29904u or 29900u or 29901u => 5.4f,
                29905u => 5.6f,
                29898u or 29897u => -1.5f,
                29896u => 6.7f,
                29911u => 4.5f,
                _ => 0f
            };
            if (delay == 0f)
                return;

            _draw = true;
            var endBase = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            var act = endBase + delay;
            for (var i = 0; i < _count; i++)
                _kegs[i].ActivationSec = act;

            var distance = id switch
            {
                29900u => -9f,
                29901u => 9f,
                _ => 0f
            };
            if (distance != 0f)
            {
                var dir = MechanicsMath.DirectionFromFacing(RoundAngleDeg(cast.RotationRad, 90f));
                var orthoL = new Vector2(dir.Y, -dir.X);
                for (var i = 0; i < _count; i++)
                {
                    var origin = _kegs[i].OriginXZ;
                    if (PointInRect(origin, caster.PosXZ, dir, 40f, 0f, 7f))
                    {
                        var rounded = new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y));
                        _kegs[i].OriginXZ = rounded + orthoL * distance;
                        break;
                    }
                }
            }

            if (id == 29896u) // ColossalLaunch flips keg types
            {
                for (var i = 0; i < _count; i++)
                    _kegs[i].IsDonut = !_kegs[i].IsDonut;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 29908u or 29909u)
            {
                _count = 0;
                _draw = false;
                _intake = false;
                _boulders = false;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x09 && mapEffect.State is 0x00200010u or 0x00020001u)
            {
                _draw = true;
                _intake = true;
            }
            else if (mapEffect.Index == 0x0A && mapEffect.State is 0x00020001u or 0x00200010u or 0x02000100u or 0x00800040u)
            {
                _draw = true;
                _boulders = true;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_draw)
                return;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var k = ref _kegs[i];
                var spec = k.IsDonut
                    ? HazardSpec.Donut(k.OriginXZ, 3f, 17f, world.NowSec, k.ActivationSec, id: 29909u + (uint)i, actionId: 29909u)
                    : HazardSpec.Circle(k.OriginXZ, 15f, world.NowSec, k.ActivationSec, id: 29908u + (uint)i, actionId: 29908u);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class GeryonColossalSlamComponent : EncounterComponent
    {
        private readonly GeryonExplosionComponent _explosions;
        private bool _active;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _endSec;

        public GeryonColossalSlamComponent(EncounterModule module, GeryonExplosionComponent explosions)
            : base(module)
        {
            _explosions = explosions;
        }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(29904u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 29904u)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facingRad = cast.RotationRad;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29904u)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _explosions.Count == 5)
                return;
            var spec = HazardSpec.Cone(_originXZ, _facingRad, 60f, 0.5235988f, world.NowSec, _endSec, id: 29904u, actionId: 29904u);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class GeryonRunawayRunoffComponent : EncounterComponent
    {
        private readonly GeryonExplosionComponent _explosions;
        private bool _active;
        private Vector2 _originXZ;
        private float _endSec;

        public GeryonRunawayRunoffComponent(EncounterModule module, GeryonExplosionComponent explosions)
            : base(module)
        {
            _explosions = explosions;
        }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(29911u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 29911u)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 9f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29911u)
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
                DistanceYalms = 18f,
                StartSec = MathF.Max(world.NowSec, _endSec - 4f),
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            if (!world.HasKnockbackImmunity(world.Player.EntityId) && _explosions.TryGetFirstDonut(out var donutPos))
            {
                var dir = MechanicsMath.NormalizeOrDefault(donutPos - _originXZ, new Vector2(0f, -1f));
                var aimPreKb = donutPos - dir * 18f;
                var center = Module.CurrentBounds.CenterXZ;
                var half = MathF.Max(2f, Module.CurrentBounds.HalfWidthOrRadius - 1.5f);
                aimPreKb = new Vector2(
                    Math.Clamp(aimPreKb.X, center.X - half, center.X + half),
                    Math.Clamp(aimPreKb.Y, center.Y - half, center.Y + half));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = aimPreKb,
                    RadiusYalms = 4f,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = false
                });
            }
        }
    }

    private sealed class GeryonSuddenlySewageComponent : EncounterComponent
    {
        private const int MaxAoes = 4;
        private struct SewageEntry
        {
            public Vector2 OriginXZ;
            public float EndSec;
        }

        private readonly SewageEntry[] _aoes = new SewageEntry[MaxAoes];
        private int _count;
        private int _castCount;

        public GeryonSuddenlySewageComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _castCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(29912u);

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State != 0x00020001u || _count >= MaxAoes)
                return;

            Vector2 pos;
            switch (mapEffect.Index)
            {
                case 0x05: pos = new Vector2(173f, 167f); break;
                case 0x06: pos = new Vector2(193f, 167f); break;
                case 0x07: pos = new Vector2(173f, 187f); break;
                case 0x08: pos = new Vector2(193f, 187f); break;
                default: return;
            }

            _aoes[_count++] = new SewageEntry
            {
                OriginXZ = new Vector2(pos.X, pos.Y - 10f),
                EndSec = mapEffect.ObservedAtSec + 8f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 29912u)
                return;
            if ((++_castCount & 1) == 0 && _count > 0)
            {
                var remove = Math.Min(2, _count);
                var remain = _count - remove;
                for (var i = 0; i < remain; i++)
                    _aoes[i] = _aoes[i + remove];
                _count = remain;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var shown = Math.Min(2, _count);
            for (var i = 0; i < shown; i++)
            {
                var spec = HazardSpec.Rect(_aoes[i].OriginXZ, 0f, 20f, 10f, world.NowSec, _aoes[i].EndSec, id: 29912u + (uint)i, actionId: 29912u);
                sink.SubmitHazard(in spec);
            }

            if (_count == 4)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = Module.CurrentBounds.CenterXZ,
                    RadiusYalms = 6f,
                    Weight = 2f,
                    StartSec = world.NowSec,
                    EndSec = _aoes[0].EndSec + 2f,
                    IsMandatory = false
                });
            }
        }
    }

    private sealed class GeryonRollingBoulderComponent : EncounterComponent
    {
        private const int MaxLines = 2;
        private struct BoulderLine
        {
            public Vector2 NextPosXZ;
            public float StepX;
            public float NextHitSec;
            public int ExplosionsLeft;
        }

        private readonly BoulderLine[] _lines = new BoulderLine[MaxLines];
        private int _count;

        public GeryonRollingBoulderComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(29914u);

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x0A)
                return;

            float z1;
            float z2;
            switch (mapEffect.State)
            {
                case 0x00020001u: z1 = -15f; z2 = 5f; break;
                case 0x00200010u: z1 = -15f; z2 = 15f; break;
                case 0x02000100u: z1 = -5f; z2 = 5f; break;
                case 0x00800040u: z1 = -5f; z2 = 15f; break;
                default: return;
            }

            var act = mapEffect.ObservedAtSec + 16.2f;
            _lines[0] = new BoulderLine { NextPosXZ = new Vector2(15f, z1 - 5f), StepX = -10f, NextHitSec = act, ExplosionsLeft = 4 };
            _lines[1] = new BoulderLine { NextPosXZ = new Vector2(-15f, z2 - 5f), StepX = 10f, NextHitSec = act, ExplosionsLeft = 4 };
            _count = 2;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 29914u)
                return;

            var pos = new Vector2(caster.PosXZ.X, caster.PosXZ.Y - 5f);
            for (var i = _count - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) > 1.5f)
                    continue;
                _lines[i].ExplosionsLeft--;
                if (_lines[i].ExplosionsLeft <= 0)
                {
                    if (i < _count - 1)
                        _lines[i] = _lines[_count - 1];
                    _count--;
                }
                else
                {
                    _lines[i].NextPosXZ = new Vector2(pos.X + _lines[i].StepX, pos.Y);
                    _lines[i].NextHitSec = nowSec + 0.3f;
                }
                return;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                var steps = Math.Min(4, l.ExplosionsLeft);
                for (var s = 0; s < steps; s++)
                {
                    var p = new Vector2(l.NextPosXZ.X + l.StepX * s, l.NextPosXZ.Y);
                    var hitAt = l.NextHitSec + s * 0.3f;
                    var spec = HazardSpec.Rect(p, 0f, 10f, 5f, world.NowSec, hitAt, id: 29914u + (uint)(i * 8 + s), actionId: 29914u);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class GeryonIntakeComponent : EncounterComponent
    {
        private readonly GeryonExplosionComponent _explosions;
        private bool _active;
        private float _originX;
        private float _endSec;

        public GeryonIntakeComponent(EncounterModule module, GeryonExplosionComponent explosions)
            : base(module)
        {
            _explosions = explosions;
        }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(29913u);

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x09)
                return;

            if (mapEffect.State == 0x00200010u)
                _originX = 20f;
            else if (mapEffect.State == 0x00020001u)
                _originX = -20f;
            else
                return;

            _endSec = mapEffect.ObservedAtSec + 14.2f;
            _active = true;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29913u)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _explosions.Count == 0)
                return;

            var pullDirRad = _originX > 0f ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = new Vector2(_originX, world.Player.PosXZ.Y),
                DirectionRad = pullDirRad,
                DistanceYalms = 25f,
                StartSec = MathF.Max(world.NowSec, _endSec - 5f),
                EndSec = _endSec,
                IsRadial = false,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            if (!world.HasKnockbackImmunity(world.Player.EntityId))
            {
                Span<Vector2> donuts = stackalloc Vector2[2];
                var dCount = _explosions.GetDonutPositions(donuts);
                if (dCount > 0)
                {
                    var best = donuts[0];
                    var bestDistSq = Vector2.DistanceSquared(world.Player.PosXZ, best);
                    for (var i = 1; i < dCount; i++)
                    {
                        var ds = Vector2.DistanceSquared(world.Player.PosXZ, donuts[i]);
                        if (ds < bestDistSq)
                        {
                            bestDistSq = ds;
                            best = donuts[i];
                        }
                    }
                    var safeX = _originX > 0f ? best.X - 15f : best.X + 15f;
                    var aim = new Vector2(Math.Clamp(safeX, -18f, 18f), best.Y);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = aim,
                        RadiusYalms = 5f,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = _endSec,
                        IsMandatory = false
                    });
                }
            }
        }
    }

    private sealed class GeryonShockwaveComponent : EncounterComponent
    {
        private bool _active;
        private float _endSec;

        public GeryonShockwaveComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(29902u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 29902u)
                return;
            _active = true;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29902u)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var center = Module.CurrentBounds.CenterXZ;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = center,
                DirectionRad = 0f,
                DistanceYalms = 15f,
                StartSec = world.NowSec,
                EndSec = _endSec,
                IsRadial = false,
                IsSplitLeftRight = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            if (!world.HasKnockbackImmunity(world.Player.EntityId))
            {
                uint hazardSeq = 299020u;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != 2013168u || actor.EventState == 7)
                        continue;
                    var guard = HazardSpec.Rect(
                        actor.PosXZ,
                        MathF.PI * 0.5f,
                        15f,
                        10f,
                        world.NowSec,
                        _endSec,
                        backLengthYalms: 15f,
                        id: hazardSeq++,
                        dangerWeight: 0.8f, actionId: 29902u);
                    sink.SubmitHazard(in guard);
                }
            }
        }
    }

    private sealed class GeryonGigantomillComponent : EncounterComponent
    {
        private const float StepRad = 22.5f * (MathF.PI / 180f);
        private const float IntervalSec = 1.7f;
        private bool _active;
        private Vector2 _originXZ;
        private float _currentFacingRad;
        private float _incrementRad;
        private float _nextHitSec;
        private int _remaining;

        public GeryonGigantomillComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _remaining = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(29897u);
            sink.RegisterOwnedActionId(29898u);
            sink.RegisterOwnedActionId(29899u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            float inc;
            if (cast.ActionId == 29898u)
                inc = -StepRad;
            else if (cast.ActionId == 29897u)
                inc = StepRad;
            else
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _currentFacingRad = cast.RotationRad;
            _incrementRad = inc;
            _nextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            _remaining = 5;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active)
                return;
            if (cast.ActionId is 29897u or 29898u or 29899u)
            {
                _remaining--;
                if (_remaining <= 0)
                {
                    _active = false;
                }
                else
                {
                    _currentFacingRad = MechanicsMath.NormalizeSignedAngle(_currentFacingRad + _incrementRad);
                    _nextHitSec = nowSec + IntervalSec;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var shown = Math.Min(2, _remaining);
            for (var i = 0; i < shown; i++)
            {
                var rot = MechanicsMath.NormalizeSignedAngle(_currentFacingRad + _incrementRad * i);
                var hitAt = _nextHitSec + IntervalSec * i;
                var spec = HazardSpec.Cross(_originXZ, rot, 72f, 5f, world.NowSec, hitAt, id: 29897u + (uint)i, dangerWeight: i == 0 ? 1.5f : 0.7f, actionId: 29897u);
                sink.SubmitHazard(in spec);
            }
        }
    }

    // -------------------------------------------------------------------------
    // V12 Silkie (0x39EF)
    // -------------------------------------------------------------------------
    private sealed class V12SilkieModule : EcsEncounterModule
    {
        public V12SilkieModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-335f, -155f), 29.5f, 29.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-335f, -155f), 29.5f, 29.5f));
            b.SimpleAoe(30513u, HazardShape.Cone, 60f, 1.9634954f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30516u, HazardShape.Cone, 60f, 1.9634954f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30511u, HazardShape.Cone, 60f, 0.7853982f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30512u, HazardShape.Cone, 60f, 0.7853982f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30514u, HazardShape.Cone, 60f, 0.7853982f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30515u, HazardShape.Cone, 60f, 0.7853982f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30522u, HazardShape.Rect, 20f, 5f, origin: AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(30520u, HazardShape.Cross, 60f, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30523u, HazardShape.Cross, 60f, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30527u, HazardShape.Cross, 60f, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30521u, HazardShape.Donut, 60f, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30524u, HazardShape.Donut, 60f, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30528u, HazardShape.Donut, 60f, 5f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 30508u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 30532u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 30507u, severity: 4, hintCode: "tankbuster");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SilkieArenaChangeComponent(this));
            ActivatePersistentComponent(new SilkieEasternEwersComponent(this));
            ActivatePersistentComponent(new ExaflareComponent(this, 30540u, 30656u, 4f, 10f, 2.2f, totalExplosions: 5));
            ActivatePersistentComponent(new SilkieSilkenPuffComponent(this));
            ActivatePersistentComponent(new SilkieWashOutComponent(this));
            ActivatePersistentComponent(new SilkieDustBlusterComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2003504u, dropActionId: 30531u));
        }
    }

    private sealed class SilkieArenaChangeComponent : EncounterComponent
    {
        private const ushort ModIdArenaShrink = 10;
        private const short ModPrioArenaShrink = 20;
        private static readonly Vector2 Center = new(-335f, -155f);
        private bool _warningActive;
        private float _warningEndSec;

        public SilkieArenaChangeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _warningActive = false;
            _warningEndSec = 0f;
            if (Module is V12SilkieModule ecs)
                ecs.ClearArenaModifierSynced(ModIdArenaShrink);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 30508u && Module.CurrentBounds.HalfWidthOrRadius > 20.5f)
            {
                _warningActive = true;
                _warningEndSec = nowSec + 1.8f;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x04 && mapEffect.State == 0x00020001u)
            {
                if (Module is V12SilkieModule ecs)
                {
                    var bounds = ArenaBoundsSpec.Rect(Center, 20f, 20f);
                    ecs.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in bounds);
                }
                _warningActive = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_warningActive)
                EmitSquareRingHazards(sink, Center, 29.5f, 20f, world.NowSec, _warningEndSec, 305081u);
        }
    }

    private sealed class SilkieEasternEwersComponent : EncounterComponent
    {
        private const int MaxLines = 16;
        private const float StepZ = 3.38788f;
        private const float StopZ = -135f;
        private const float IntervalSec = 0.8f;

        private struct EwerLine
        {
            public Vector2 NextPosXZ;
            public float NextHitSec;
            public int ExplosionsLeft;
        }

        private readonly EwerLine[] _lines = new EwerLine[MaxLines];
        private int _count;

        public SilkieEasternEwersComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(30536u);
            sink.RegisterOwnedActionId(30537u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 30536u || _count >= MaxLines)
                return;
            _lines[_count++] = new EwerLine
            {
                NextPosXZ = caster.PosXZ,
                NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f,
                ExplosionsLeft = 14
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 30537u)
                return;
            var pos = caster.PosXZ;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) > 1.5f)
                    continue;
                _lines[i].ExplosionsLeft--;
                if (_lines[i].ExplosionsLeft <= 0)
                {
                    RemoveAt(i);
                }
                else
                {
                    var nextZ = pos.Y + StepZ;
                    if (nextZ > StopZ)
                        nextZ = StopZ;
                    _lines[i].NextPosXZ = new Vector2(pos.X, nextZ);
                    _lines[i].NextHitSec = nowSec + IntervalSec;
                }
                return;
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != 0x39F1u)
                return;
            var pos = actor.PosXZ;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) <= 1.5f)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                var steps = Math.Min(4, l.ExplosionsLeft);
                for (var s = 0; s < steps; s++)
                {
                    var z = l.NextPosXZ.Y + StepZ * s;
                    if (z > StopZ)
                        z = StopZ;
                    var spec = HazardSpec.Circle(
                        new Vector2(l.NextPosXZ.X, z),
                        4f,
                        world.NowSec,
                        l.NextHitSec + IntervalSec * s,
                        id: 30537u + (uint)(i * 8 + s),
                        dangerWeight: s == 0 ? 1.5f : 0.8f,
                        isTrailingWave: true);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private void RemoveAt(int index)
        {
            if (index < _count - 1)
                _lines[index] = _lines[_count - 1];
            _count--;
        }
    }

    private sealed class SilkieSilkenPuffComponent : EncounterComponent
    {
        private const int MaxPuffs = 16;
        private readonly ulong[] _puffIds = new ulong[MaxPuffs];
        private int _puffCount;
        private bool _hasCotton;

        public SilkieSilkenPuffComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _puffCount = 0;
            _hasCotton = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            var found = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == 0x1EB76Eu) // Cotton
                {
                    found = true;
                    break;
                }
            }
            _hasCotton = found;
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId != 0x11D1 || actor.DataId != 0x39F0u)
                return;

            if (!_hasCotton)
            {
                _puffCount = 0;
                return;
            }

            for (var i = 0; i < _puffCount; i++)
            {
                if (_puffIds[i] == actor.EntityId)
                    return;
            }
            if (_puffCount < MaxPuffs)
                _puffIds[_puffCount++] = actor.EntityId;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _puffCount; i++)
            {
                if (!world.TryFindActor(_puffIds[i], out var puff) || puff.IsDead)
                    continue;
                var dir = MechanicsMath.DirectionFromFacing(puff.FacingRad);
                var imminent = HazardSpec.Circle(puff.PosXZ, 3f, world.NowSec, world.NowSec + 0.5f, id: 305380u + (uint)i, dangerWeight: 2f);
                var shortCap = new HazardSpec
                {
                    Id = 305390u + (uint)i,
                    Shape = HazardShape.Capsule,
                    OriginXZ = puff.PosXZ,
                    SecondaryXZ = puff.PosXZ + dir * 5f,
                    Param1 = 3f,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 1.1f,
                    DangerWeight = 1.2f
                };
                var farCap = new HazardSpec
                {
                    Id = 305400u + (uint)i,
                    Shape = HazardShape.Capsule,
                    OriginXZ = puff.PosXZ,
                    SecondaryXZ = puff.PosXZ + dir * 50f,
                    Param1 = 3f,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = world.NowSec + 1.1f,
                    EndSec = world.NowSec + 4f,
                    DangerWeight = 0.5f
                };
                sink.SubmitHazard(in imminent);
                sink.SubmitHazard(in shortCap);
                sink.SubmitHazard(in farCap);
            }
        }
    }

    private sealed class SilkieDustBlusterComponent : EncounterComponent
    {
        private bool _active;
        private Vector2 _originXZ;
        private float _endSec;

        public SilkieDustBlusterComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(30532u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 30532u)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 30532u)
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
                DistanceYalms = 16f,
                StartSec = world.NowSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            if (world.HasKnockbackImmunity(world.Player.EntityId))
                return;

            uint coneSeq = 305320u;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != 2003504u || actor.EventState == 7)
                    continue;
                var delta = actor.PosXZ - _originXZ;
                var dist = delta.Length();
                if (dist <= 0.1f)
                    continue;
                var halfAngle = MathF.Asin(Math.Clamp(5f / dist, 0.05f, 1f));
                var cone = HazardSpec.Cone(_originXZ, MechanicsMath.FacingFromDirection(delta), 100f, halfAngle, world.NowSec, _endSec, id: coneSeq++, dangerWeight: 0.9f, actionId: 30532u);
                sink.SubmitHazard(in cone);
            }
        }
    }

    private sealed class SilkieWashOutComponent : EncounterComponent
    {
        private bool _active;
        private float _facingRad;
        private Vector2 _originXZ;
        private float _endSec;

        public SilkieWashOutComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(30534u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 30534u)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facingRad = cast.RotationRad;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 30534u)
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
                DirectionRad = _facingRad,
                DistanceYalms = 35f,
                StartSec = world.NowSec,
                EndSec = _endSec,
                IsRadial = false,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            if (world.HasKnockbackImmunity(world.Player.EntityId))
                return;

            uint rectSeq = 305340u;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != 2003504u || actor.EventState == 7)
                    continue;
                var guard = HazardSpec.Rect(actor.PosXZ, _facingRad, 40f, 5f, world.NowSec, _endSec, backLengthYalms: 40f, id: rectSeq++, dangerWeight: 0.9f, actionId: 30534u);
                sink.SubmitHazard(in guard);
            }
        }
    }

    // -------------------------------------------------------------------------
    // V13 Gladiator (0x399F)
    // -------------------------------------------------------------------------
    private sealed class V13GladiatorModule : EcsEncounterModule
    {
        public V13GladiatorModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-35f, -271f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-35f, -271f), 19.5f, 19.5f));
            b.SimpleAoe(30288u, HazardShape.Circle, 20f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30290u, HazardShape.Rect, 60f, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30282u, HazardShape.Rect, 60f, 4f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30278u, HazardShape.Rect, 40f, 2.5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30285u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(30281u, HazardShape.Circle, 10f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 30295u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 30284u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 30294u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new GladiatorSilverFlameComponent(this));
            ActivatePersistentComponent(new GladiatorShatteringSteelComponent(this));
            ActivatePersistentComponent(new GladiatorRushOfMightComponent(this));
            ActivatePersistentComponent(new GladiatorRingOfMightComponent(this, 30271u, 30274u, 8f, 3f));
            ActivatePersistentComponent(new GladiatorRingOfMightComponent(this, 30272u, 30275u, 13f, 4f));
            ActivatePersistentComponent(new GladiatorRingOfMightComponent(this, 30273u, 30276u, 18f, 5f));
            ActivatePersistentComponent(new GladiatorBitingWindUpdraftComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 15084u, dropActionId: 31222u));
        }
    }

    private sealed class GladiatorSilverFlameComponent : EncounterComponent
    {
        private const int MaxSequences = 8;
        private const float StepRad = 10f * (MathF.PI / 180f);
        private const float IntervalSec = 2f;

        private struct Seq
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float IncrementRad;
            public float NextHitSec;
            public int Remaining;
        }

        private readonly Seq[] _seqs = new Seq[MaxSequences];
        private int _count;

        public GladiatorSilverFlameComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(30291u);
            sink.RegisterOwnedActionId(30292u);
            sink.RegisterOwnedActionId(30293u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            float inc;
            if (cast.ActionId == 30291u)
                inc = -StepRad;
            else if (cast.ActionId == 30292u)
                inc = StepRad;
            else
                return;

            if (_count >= MaxSequences)
                return;

            _seqs[_count++] = new Seq
            {
                CasterId = caster.EntityId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                IncrementRad = inc,
                NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f,
                Remaining = 5
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (30291u or 30292u or 30293u))
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_seqs[i].CasterId != caster.EntityId)
                    continue;
                _seqs[i].Remaining--;
                if (_seqs[i].Remaining <= 0)
                {
                    if (i < _count - 1)
                        _seqs[i] = _seqs[_count - 1];
                    _count--;
                }
                else
                {
                    _seqs[i].FacingRad = MechanicsMath.NormalizeSignedAngle(_seqs[i].FacingRad + _seqs[i].IncrementRad);
                    _seqs[i].NextHitSec = nowSec + IntervalSec;
                }
                return;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _seqs[i];
                var shown = Math.Min(3, s.Remaining);
                for (var step = 0; step < shown; step++)
                {
                    var rot = MechanicsMath.NormalizeSignedAngle(s.FacingRad + s.IncrementRad * step);
                    var hitAt = s.NextHitSec + IntervalSec * step;
                    var spec = HazardSpec.Rect(
                        s.OriginXZ,
                        rot,
                        60f,
                        5f,
                        world.NowSec,
                        hitAt,
                        id: 30291u + (uint)(i * 8 + step),
                        dangerWeight: step == 0 ? 1.5f : 0.7f);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class GladiatorShatteringSteelComponent : EncounterComponent
    {
        private bool _active;
        private bool _hasUpdraft;
        private ulong _casterId;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public GladiatorShatteringSteelComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _hasUpdraft = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(30283u);

        public override void Update(in EncounterWorldView world)
        {
            var found = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == 0x39A2u) // WhirlwindUpdraft
                {
                    found = true;
                    break;
                }
            }
            _hasUpdraft = found;

            if (_active && world.NowSec > _endSec + 0.2f)
                _active = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 30283u || !_hasUpdraft)
                return;
            _active = true;
            _casterId = caster.EntityId;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 12f;
            _startSec = MathF.Max(nowSec, _endSec - 0.35f);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 30283u)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var blockers = default(LineOfSightBlockerBuffer16);
            byte blockerCount = 0;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != 0x39A3u || actor.AnimState2 == 1) // AntiqueBoulder intact
                    continue;
                blockers[blockerCount++] = new LineOfSightBlocker(actor.PosXZ, actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 1.8f);
                break;
            }

            var spec = new LineOfSightShelterSpec
            {
                Id = 30283u,
                Mode = LineOfSightMode.Radial,
                OriginXZ = _originXZ,
                MaxRangeYalms = 60f,
                StartSec = _startSec,
                EndSec = _endSec,
                SafeInsideHitbox = false,
                BlockersImpassable = true,
                DangerWeight = 6f,
                OwnerEntityId = _casterId,
                TargetPartyMask = PartyBitMask.All8,
                Blockers = blockers,
                BlockerCount = blockerCount
            };
            sink.SubmitLineOfSightShelter(in spec);
        }
    }

    private sealed class GladiatorRushOfMightComponent : EncounterComponent
    {
        private struct RushEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly RushEntry[] _entries = new RushEntry[2];
        private int _count;
        private bool _rackAndRuinActive;

        public GladiatorRushOfMightComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _rackAndRuinActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(30269u);
            sink.RegisterOwnedActionId(30270u);
        }

        public override void Update(in EncounterWorldView world)
        {
            var found = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].IsCasting && world.Actors[i].CastActionId == 30278u)
                {
                    found = true;
                    break;
                }
            }
            _rackAndRuinActive = found;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (30269u or 30270u) || _count >= 2)
                return;

            _entries[_count++] = new RushEntry
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10.5f
            };
            if (_count == 2 && _entries[0].EndSec > _entries[1].EndSec)
                (_entries[0], _entries[1]) = (_entries[1], _entries[0]);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count > 0 && cast.ActionId is 30269u or 30270u)
            {
                if (_count == 2)
                    _entries[0] = _entries[1];
                _count--;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var max = _rackAndRuinActive ? 1 : _count;
            var firstRisky = _entries[0].EndSec - 5f <= world.NowSec;
            for (var i = 0; i < max; i++)
            {
                ref readonly var e = ref _entries[i];
                var weight = i == 0 ? (firstRisky ? 1.5f : 0.4f) : 0.8f;
                var spec = HazardSpec.Cone(e.OriginXZ, e.FacingRad, 60f, MathF.PI * 0.5f, world.NowSec, e.EndSec, id: 30269u + (uint)i, dangerWeight: weight, actionId: 30269u);
                sink.SubmitHazard(in spec);
            }

            if (_count == 2 && firstRisky)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _entries[0].OriginXZ,
                    RadiusYalms = 2f,
                    Weight = 1.5f,
                    StartSec = world.NowSec,
                    EndSec = _entries[0].EndSec + 2f,
                    IsMandatory = false
                });
            }
        }
    }

    private sealed class GladiatorRingOfMightComponent : EncounterComponent
    {
        private readonly uint _outActionId;
        private readonly uint _inActionId;
        private readonly float _innerRadius;
        private readonly float _riskyLeadSec;
        private int _step = -1;
        private Vector2 _originXZ;
        private float _endSec;
        private bool _sunderedActive;

        public GladiatorRingOfMightComponent(
            EncounterModule module,
            uint outActionId,
            uint inActionId,
            float innerRadius,
            float riskyLeadSec)
            : base(module)
        {
            _outActionId = outActionId;
            _inActionId = inActionId;
            _innerRadius = innerRadius;
            _riskyLeadSec = riskyLeadSec;
        }

        public override void Reset()
        {
            _step = -1;
            _sunderedActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(_outActionId);
            sink.RegisterOwnedActionId(_inActionId);
        }

        public override void Update(in EncounterWorldView world)
        {
            var found = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].IsCasting && world.Actors[i].CastActionId == 30281u)
                {
                    found = true;
                    break;
                }
            }
            _sunderedActive = found;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _outActionId)
                return;
            _step = 0;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_step == 0 && cast.ActionId == _outActionId)
            {
                _step = 1;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = nowSec + 2f;
            }
            else if (_step == 1 && cast.ActionId == _inActionId)
            {
                _step = -1;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_step < 0 || _sunderedActive)
                return;

            if (_step == 0)
            {
                var risky = _endSec - world.NowSec <= _riskyLeadSec;
                var spec = HazardSpec.Circle(_originXZ, _innerRadius, world.NowSec, _endSec, id: _outActionId, dangerWeight: risky ? 1.5f : 0.4f, actionId: _outActionId);
                sink.SubmitHazard(in spec);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _originXZ,
                    RadiusYalms = _innerRadius + 2f,
                    Weight = 1.5f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = false
                });
            }
            else
            {
                var spec = HazardSpec.Donut(_originXZ, _innerRadius, 30f, world.NowSec, _endSec, id: _inActionId, dangerWeight: 1.5f, actionId: _inActionId);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class GladiatorBitingWindUpdraftComponent : EncounterComponent
    {
        private bool _active;
        private Vector2 _originXZ;
        private float _activationSec = float.MaxValue;

        public GladiatorBitingWindUpdraftComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _activationSec = float.MaxValue;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_active && cast.ActionId == 30283u)
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 12f) - 5f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 30285u)
            {
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _active = true;
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == 0x39A2u) // WhirlwindUpdraft
            {
                _active = false;
                _activationSec = float.MaxValue;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            if (world.NowSec > _activationSec)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _originXZ,
                    RadiusYalms = 5f,
                    Weight = 8f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 5f,
                    IsMandatory = true
                });
            }
            else
            {
                var hazard = HazardSpec.Circle(_originXZ, 6f, world.NowSec, world.NowSec + 2f, id: 302851u, dangerWeight: 1f, actionId: 30285u);
                sink.SubmitHazard(in hazard);

                if (_activationSec < float.MaxValue * 0.5f)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = _originXZ,
                        RadiusYalms = 12f,
                        Weight = 2f,
                        StartSec = world.NowSec,
                        EndSec = _activationSec,
                        IsMandatory = false
                    });
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // V14 Zeless Gah (0x39A9)
    // -------------------------------------------------------------------------
    private sealed class V14ZelessGahModule : EcsEncounterModule
    {
        public V14ZelessGahModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(289f, -105f), 24.5f, 29.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(289f, -105f), 24.5f, 29.5f));
            b.SimpleAoe(29851u, HazardShape.Cone, 50f, 0.2617994f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(29853u, HazardShape.Cone, 50f, 0.2617994f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(29856u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 29870u, severity: 3, hintCode: "raidwide");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ZelessArenaChangeComponent(this));
            ActivatePersistentComponent(new ZelessBallOfFireComponent(this));
            ActivatePersistentComponent(new ZelessArcaneFontComponent(this));
            ActivatePersistentComponent(new ZelessTrespassersPyreComponent(this));
            ActivatePersistentComponent(new ZelessInfernGaleComponent(this));
            ActivatePersistentComponent(new ZelessInfernWellComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 50f, 0.7853982f, actionId: 29868u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        }
    }

    private sealed class ZelessArenaChangeComponent : EncounterComponent
    {
        private const ushort ModIdArenaShrink = 10;
        private const short ModPrioArenaShrink = 20;
        private static readonly Vector2 Center = new(289f, -105f);
        private bool _warningActive;
        private float _warningEndSec;

        public ZelessArenaChangeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _warningActive = false;
            _warningEndSec = 0f;
            if (Module is V14ZelessGahModule ecs)
                ecs.ClearArenaModifierSynced(ModIdArenaShrink);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29870u && Module.CurrentBounds.HalfWidthOrRadius > 20f)
            {
                _warningActive = true;
                _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.8f;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x14 && mapEffect.State == 0x00080004u)
            {
                if (Module is V14ZelessGahModule ecs)
                {
                    var bounds = ArenaBoundsSpec.Rect(Center, 15f, 20f);
                    ecs.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in bounds);
                }
                _warningActive = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_warningActive)
                EmitRectRingHazards(sink, Center, 25f, 30f, 15f, 20f, world.NowSec, _warningEndSec, 298701u);
        }
    }

    private sealed class ZelessBallOfFireComponent : EncounterComponent
    {
        private const int MaxAoes = 8;
        private const int MaxCached = 8;

        private struct AoeEntry
        {
            public Vector2 OriginXZ;
            public float EndSec;
        }

        private readonly AoeEntry[] _aoes = new AoeEntry[MaxAoes];
        private int _aoeCount;
        private readonly ulong[] _cachedPortals = new ulong[MaxCached];
        private int _cachedCount;
        private int _burnCasts;
        private bool _hasPortal;
        private bool _hasCardinalPortalNearLast;

        public ZelessBallOfFireComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _aoeCount = 0;
            _cachedCount = 0;
            _burnCasts = 0;
            _hasPortal = false;
            _hasCardinalPortalNearLast = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(29839u);

        public override void Update(in EncounterWorldView world)
        {
            var portalFound = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == 0x1EB761u)
                {
                    portalFound = true;
                    break;
                }
            }
            _hasPortal = portalFound;

            if (_cachedCount == 0)
                return;

            var act = world.NowSec + 12.5f;
            for (var i = _cachedCount - 1; i >= 0; i--)
            {
                if (!world.TryFindActor(_cachedPortals[i], out var portal))
                {
                    RemoveCachedAt(i);
                    continue;
                }
                var pos = portal.PosXZ;
                for (var j = 0; j < _aoeCount; j++)
                {
                    if (Vector2.DistanceSquared(_aoes[j].OriginXZ, pos) < 105f)
                    {
                        var newX = MathF.Abs(MathF.Round(_aoes[j].OriginXZ.X) - 284f) < 0.5f ? 294f : 284f;
                        _aoes[j].OriginXZ = new Vector2(newX, pos.Y);
                        _aoes[j].EndSec = act;
                        RemoveCachedAt(i);
                        break;
                    }
                }
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == 0x39AFu) // BallOfFire
            {
                if (_hasCardinalPortalNearLast)
                {
                    _hasCardinalPortalNearLast = false;
                    return;
                }
                if (_aoeCount < MaxAoes)
                {
                    _aoes[_aoeCount++] = new AoeEntry
                    {
                        OriginXZ = actor.PosXZ,
                        EndSec = nowSec + (_hasPortal ? 15.8f : 10.2f)
                    };
                }
                return;
            }

            if (actor.DataId == 0x1EB761u) // Portal
            {
                _hasPortal = true;
                var rotDeg = (int)MathF.Round(actor.FacingRad * (180f / MathF.PI) / 90f) * 90;
                var pos = actor.PosXZ;
                if (rotDeg != 0 && rotDeg != 180 && rotDeg != -180)
                {
                    var act = nowSec + 12.5f;
                    var found = false;
                    for (var i = 0; i < _aoeCount; i++)
                    {
                        _aoes[i].EndSec = act;
                        if (Vector2.DistanceSquared(_aoes[i].OriginXZ, pos) < 105f)
                        {
                            var newX = MathF.Abs(MathF.Round(_aoes[i].OriginXZ.X) - 284f) < 0.5f ? 294f : 284f;
                            _aoes[i].OriginXZ = new Vector2(newX, pos.Y);
                            found = true;
                        }
                    }
                    if (!found && _cachedCount < MaxCached)
                        _cachedPortals[_cachedCount++] = actor.EntityId;
                }
                else
                {
                    _hasCardinalPortalNearLast = true;
                    for (var i = _aoeCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_aoes[i].OriginXZ, pos) < 105f)
                        {
                            RemoveAoeAt(i);
                            return;
                        }
                    }
                }
            }
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            if (actor.DataId != 0x1EB761u)
                return;
            var state = ((uint)param1 << 16) | param2;
            float offsetRad;
            if (state == 0x00400080u)
                offsetRad = -MathF.PI * 0.5f;
            else if (state == 0x01000200u)
                offsetRad = MathF.PI * 0.5f;
            else
                return;

            var act = nowSec + 12.5f;
            for (var i = 0; i < _aoeCount; i++)
                _aoes[i].EndSec = act;

            if (_aoeCount < MaxAoes)
            {
                var dir = MechanicsMath.DirectionFromFacing(RoundAngleDeg(actor.FacingRad, 90f) + offsetRad);
                _aoes[_aoeCount++] = new AoeEntry
                {
                    OriginXZ = actor.PosXZ + dir * 10f,
                    EndSec = act
                };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var delay = cast.ActionId switch
            {
                29858u => 16.5f,
                29863u => 18.7f,
                _ => 0f
            };
            if (delay == 0f)
                return;
            var act = nowSec + delay;
            for (var i = 0; i < _aoeCount; i++)
                _aoes[i].EndSec = act;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29839u)
            {
                if ((++_burnCasts & 3) == 0)
                    _aoeCount = 0;
            }
            else if (cast.ActionId == 29861u)
            {
                _cachedCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _aoeCount; i++)
            {
                var spec = HazardSpec.Circle(_aoes[i].OriginXZ, 12f, world.NowSec, _aoes[i].EndSec, id: 29839u + (uint)i, actionId: 29839u);
                sink.SubmitHazard(in spec);
            }
        }

        private void RemoveAoeAt(int index)
        {
            if (index < _aoeCount - 1)
                _aoes[index] = _aoes[_aoeCount - 1];
            _aoeCount--;
        }

        private void RemoveCachedAt(int index)
        {
            if (index < _cachedCount - 1)
                _cachedPortals[index] = _cachedPortals[_cachedCount - 1];
            _cachedCount--;
        }
    }

    private sealed class ZelessArcaneFontComponent : EncounterComponent
    {
        private const int MaxAoes = 8;
        private const int MaxCached = 8;
        private const int MaxFireballs = 8;

        private struct FontEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
            public bool Teleported;
        }

        private readonly FontEntry[] _aoes = new FontEntry[MaxAoes];
        private int _aoeCount;
        private readonly ulong[] _cachedPortals = new ulong[MaxCached];
        private int _cachedCount;
        private readonly ulong[] _fireballs = new ulong[MaxFireballs];
        private int _fireballCount;
        private int _numCasts;
        private bool _hasPortal;

        public ZelessArcaneFontComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _aoeCount = 0;
            _cachedCount = 0;
            _fireballCount = 0;
            _numCasts = 0;
            _hasPortal = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(29861u);

        public override void Update(in EncounterWorldView world)
        {
            var portalFound = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == 0x1EB761u)
                {
                    portalFound = true;
                    break;
                }
            }
            _hasPortal = portalFound;

            if (_cachedCount == 0)
                return;

            if (_fireballCount != 0)
            {
                _cachedCount = 0;
                return;
            }
            if (_aoeCount == 0)
                return;

            var act = world.NowSec + 12.5f;
            var dir0 = MechanicsMath.DirectionFromFacing(RoundAngleDeg(_aoes[0].FacingRad, 90f));
            for (var i = _cachedCount - 1; i >= 0; i--)
            {
                if (!world.TryFindActor(_cachedPortals[i], out var portal))
                {
                    RemoveCachedAt(i);
                    continue;
                }
                var portalOrigin = portal.PosXZ - dir0 * 50f;
                for (var j = 0; j < _aoeCount; j++)
                {
                    if (_aoes[j].Teleported)
                        continue;
                    _aoes[j].EndSec = act;
                    var origin = _aoes[j].OriginXZ;
                    var vecSq = Vector2.DistanceSquared(origin, portalOrigin);
                    if ((vecSq > 99f && vecSq < 105f) || vecSq < 1f)
                    {
                        var offsetZ = vecSq < 10f ? 10f : -10f;
                        _aoes[j].OriginXZ = new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y) + offsetZ);
                        _aoes[j].Teleported = true;
                        RemoveCachedAt(i);
                        break;
                    }
                }
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == 0x39B1u) // ArcaneFont
            {
                if (_aoeCount >= MaxAoes)
                    return;
                var dir = MechanicsMath.DirectionFromFacing(RoundAngleDeg(actor.FacingRad, 90f));
                _aoes[_aoeCount++] = new FontEntry
                {
                    OriginXZ = actor.PosXZ - dir * 50f,
                    FacingRad = actor.FacingRad,
                    EndSec = nowSec + (_hasPortal ? 12.8f : 10.1f),
                    Teleported = false
                };
                return;
            }

            if (actor.DataId == 0x39AFu) // BallOfFire
            {
                if (_fireballCount < MaxFireballs)
                    _fireballs[_fireballCount++] = actor.EntityId;
                return;
            }

            if (actor.DataId == 0x1EB761u) // Portal
            {
                _hasPortal = true;
                var found = false;
                if (_aoeCount > 0)
                {
                    if (_fireballCount != 0)
                    {
                        _cachedCount = 0;
                        return;
                    }
                    var dir0 = MechanicsMath.DirectionFromFacing(RoundAngleDeg(_aoes[0].FacingRad, 90f));
                    var portalOrigin = actor.PosXZ - dir0 * 50f;
                    var act = nowSec + 12.5f;
                    for (var i = 0; i < _aoeCount; i++)
                    {
                        if (_aoes[i].Teleported)
                            continue;
                        _aoes[i].EndSec = act;
                        var origin = _aoes[i].OriginXZ;
                        var vecSq = Vector2.DistanceSquared(origin, portalOrigin);
                        if ((vecSq > 99f && vecSq < 105f) || vecSq < 1f)
                        {
                            var offsetZ = vecSq < 10f ? 10f : -10f;
                            _aoes[i].OriginXZ = new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y) + offsetZ);
                            _aoes[i].Teleported = true;
                            found = true;
                        }
                    }
                }
                if (!found && _cachedCount < MaxCached)
                    _cachedPortals[_cachedCount++] = actor.EntityId;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29839u)
            {
                for (var i = _fireballCount - 1; i >= 0; i--)
                {
                    if (_fireballs[i] == caster.EntityId)
                    {
                        if (i < _fireballCount - 1)
                            _fireballs[i] = _fireballs[_fireballCount - 1];
                        _fireballCount--;
                        break;
                    }
                }
                _cachedCount = 0;
            }
            else if (cast.ActionId == 29861u)
            {
                if (++_numCasts >= _aoeCount)
                {
                    _numCasts = 0;
                    _aoeCount = 0;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 100f, 5f, world.NowSec, a.EndSec, id: 29861u + (uint)i, actionId: 29861u);
                sink.SubmitHazard(in spec);
            }
        }

        private void RemoveCachedAt(int index)
        {
            if (index < _cachedCount - 1)
                _cachedPortals[index] = _cachedPortals[_cachedCount - 1];
            _cachedCount--;
        }
    }

    private sealed class ZelessTrespassersPyreComponent : EncounterComponent
    {
        private const int MaxLasers = 8;
        private struct LaserEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly LaserEntry[] _lasers = new LaserEntry[MaxLasers];
        private int _count;

        public ZelessTrespassersPyreComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == 2397u && status.ExtraParam == 0x1C1 && _count < MaxLasers)
            {
                _lasers[_count++] = new LaserEntry
                {
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    EndSec = nowSec + 7.7f
                };
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == 2397u && status.ExtraParam == 0x1F3)
                _count = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lasers[i];
                var spec = HazardSpec.Rect(l.OriginXZ, l.FacingRad, 100f, 1f, world.NowSec, l.EndSec, id: 29848u + (uint)i, actionId: 29848u);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class ZelessInfernGaleComponent : EncounterComponent
    {
        private bool _active;
        private Vector2 _originXZ;
        private float _endSec;

        public ZelessInfernGaleComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(29859u);

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == 2397u && status.ExtraParam == 0x1CA)
            {
                _active = true;
                _originXZ = actor.PosXZ;
                _endSec = nowSec + 5.6f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29859u)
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
                DistanceYalms = 20f,
                StartSec = world.NowSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private sealed class ZelessInfernWellComponent : EncounterComponent
    {
        private bool _pullActive;
        private bool _aoeActive;
        private Vector2 _originXZ;
        private float _pullEndSec;
        private float _aoeEndSec;

        public ZelessInfernWellComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _pullActive = false;
            _aoeActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(29864u);
            sink.RegisterOwnedActionId(29866u);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == 2397u && status.ExtraParam == 0x1CB)
            {
                _originXZ = actor.PosXZ;
                _pullActive = true;
                _aoeActive = true;
                _pullEndSec = nowSec + 7.6f;
                _aoeEndSec = nowSec + 9.1f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29864u)
                _pullActive = false;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 29866u)
                _aoeActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_aoeActive)
            {
                var spec = HazardSpec.Circle(_originXZ, 8f, world.NowSec, _aoeEndSec, id: 29866u, actionId: 29866u);
                sink.SubmitHazard(in spec);
            }

            if (_pullActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = -15f,
                    StartSec = world.NowSec,
                    EndSec = _pullEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                if (!world.HasKnockbackImmunity(world.Player.EntityId))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StayOutside,
                        TargetXZ = _originXZ,
                        RadiusYalms = 23f,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = _pullEndSec,
                        IsMandatory = false
                    });
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // V15 Thorne Knight (0x3917)
    // -------------------------------------------------------------------------
    private sealed class V15ThorneKnightModule : EcsEncounterModule
    {
        public V15ThorneKnightModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(289f, -230f), 17.5f, 17.5f, rotationRad: MathF.PI * 0.25f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(289f, -230f), 17.5f, 17.5f, rotationRad: MathF.PI * 0.25f));
            b.SimpleAoe(28908u, HazardShape.Cone, 50f, 1.5707964f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(28922u, HazardShape.Cone, 50f, 0.7853982f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(28929u, HazardShape.Cone, 50f, 0.7853982f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(28925u, HazardShape.Cross, 50f, 3f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(28923u, HazardShape.Circle, 10f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(28921u, HazardShape.Rect, 50f, 8f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(28928u, HazardShape.Rect, 50f, 8f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 28907u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28906u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ThorneSpringToLifeComponent(this));
        }
    }

    private sealed class ThorneSpringToLifeComponent : EncounterComponent
    {
        private const int MaxRects = 12;
        private struct RectEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
            public byte GroupTag; // 0 = puppet MagicCannon, 1 = artillery AmaljaaArtillery
        }

        private readonly RectEntry[] _rects = new RectEntry[MaxRects];
        private int _count;
        private int _puppetCasts;
        private int _artilleryCasts;

        public ThorneSpringToLifeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _puppetCasts = 0;
            _artilleryCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(28919u);
            sink.RegisterOwnedActionId(28920u);
            sink.RegisterOwnedActionId(28966u);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State != 0x00020001u)
                return;

            Vector2 p0;
            Vector2 p1;
            Vector2 p2;
            float angle;
            switch (mapEffect.Index)
            {
                case 0x00:
                    p0 = new Vector2(263f, -235f);
                    p1 = new Vector2(280f, -252f);
                    p2 = new Vector2(271.5f, -243.5f);
                    angle = MathF.PI * 0.25f;
                    break;
                case 0x01:
                    p0 = new Vector2(294f, -256f);
                    p1 = new Vector2(311f, -239f);
                    p2 = new Vector2(302.5f, -247.5f);
                    angle = -MathF.PI * 0.25f;
                    break;
                case 0x02:
                    p0 = new Vector2(275.5f, -212f);
                    p1 = new Vector2(284f, -203.5f);
                    p2 = new Vector2(267f, -220.5f);
                    angle = 3f * MathF.PI * 0.25f;
                    break;
                case 0x03:
                    p0 = new Vector2(315f, -225f);
                    p1 = new Vector2(306.5f, -216.5f);
                    p2 = new Vector2(298f, -208f);
                    angle = -3f * MathF.PI * 0.25f;
                    break;
                default:
                    return;
            }

            var act = mapEffect.ObservedAtSec + 3.7f;
            AddRect(p0, angle, act, 1);
            AddRect(p1, angle, act, 1);
            AddRect(p2, angle, act, 1);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 28966u: // ActivatePuppetVisual
                    AddRect(caster.PosXZ, cast.RotationRad, nowSec + 2.9f, 0);
                    break;
                case 28919u: // MagicCannon
                    if (++_puppetCasts >= 3)
                    {
                        RemoveFirstThree(0);
                        _puppetCasts = 0;
                    }
                    break;
                case 28920u: // AmaljaaArtillery
                    if (++_artilleryCasts >= 3)
                    {
                        RemoveFirstThree(1);
                        _artilleryCasts = 0;
                    }
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var r = ref _rects[i];
                var spec = HazardSpec.Rect(r.OriginXZ, r.FacingRad, 45f, 3f, world.NowSec, r.EndSec, id: 28919u + (uint)i, actionId: 28919u);
                sink.SubmitHazard(in spec);
            }
        }

        private void AddRect(Vector2 origin, float facingRad, float endSec, byte groupTag)
        {
            if (_count >= MaxRects)
                return;
            _rects[_count++] = new RectEntry
            {
                OriginXZ = origin,
                FacingRad = facingRad,
                EndSec = endSec,
                GroupTag = groupTag
            };
        }

        private void RemoveFirstThree(byte groupTag)
        {
            var removed = 0;
            var write = 0;
            for (var read = 0; read < _count; read++)
            {
                if (removed < 3 && _rects[read].GroupTag == groupTag)
                {
                    removed++;
                    continue;
                }
                _rects[write++] = _rects[read];
            }
            _count = write;
        }
    }
}
