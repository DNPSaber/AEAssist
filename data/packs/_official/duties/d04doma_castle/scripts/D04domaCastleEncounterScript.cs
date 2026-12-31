using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D04domaCastle;

/// <summary>
/// Generated from BossModReborn CFC 241 for duty 'd04doma_castle' (Territory 1144).
/// </summary>
public sealed class D04domaCastleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d04doma_castle";
    public const uint MapTerritoryId = 1144u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D04domaCastleEncounterScript()
    {
        RegisterBoss(new D041MagitekRearguardModule(), [0x1BCCu]);
        RegisterBoss(new D042MagitekHexadroneModule(), [0x1BD0u]);
        RegisterBoss(new D043HypertunedGrynewahtModule(), [0x1BD4u]);
    }

    private sealed class D041MagitekRearguardModule : EncounterModule
    {
        public D041MagitekRearguardModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(124.64f, 17.54f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D04DomaCastle/D041MagitekRearguard.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8351u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 0.9f, entityDataId: 7118u, dropActionId: 0u));
            ActivatePersistentComponent(new CleaveComponent(this, 8349u, HazardShape.Rect, 43.5f, 3f, activeOnlyDuringCast: false, enemyOids: [0x1BCCu]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8353u, HazardShape.Rect, 45.9f, 1f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
        }
    }

    private sealed class D042MagitekHexadroneModule : EncounterModule
    {
        public D042MagitekHexadroneModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-240f, 130.5f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D04DomaCastle/D042MagitekHexadrone.cs
            ActivatePersistentComponent(new ChainMineComponent(this, gateActionId: 0u));
            ActivatePersistentComponent(new TowerComponent(this, 8357u, defaultRadiusYalms: 6f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 8355u, 6f, durationSec: 5.1f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8354u, HazardShape.Circle, 8.24f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
        }
    }

    private sealed class D043HypertunedGrynewahtModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-240f, -198f);

        public D043HypertunedGrynewahtModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D04DomaCastle/D043HypertunedGrynewaht.cs
            ActivatePersistentComponent(new ChainMineComponent(this, gateActionId: 8367u));
            ActivatePersistentComponent(new ChainsawComponent(this));
            ActivatePersistentComponent(new GunsawComponent(this));
            ActivatePersistentComponent(new ThermobaricChargeBaitComponent(this, ArenaCenter));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 99u, 6f, durationSec: 4f, clearActionId: 8365u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8369u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8367u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10f));
        }
    }

    /// <summary>Tracks tether-60 Chain Mine laser rects (40x4 + 10y back), optionally gated during heavy Thermobaric overlap.</summary>
    private sealed class ChainMineComponent(EncounterModule module, uint gateActionId) : EncounterComponent(module)
    {
        private const uint TetherId = 60u;
        private struct MineLine
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly MineLine[] _lines = new MineLine[8];
        private int _count;
        private int _gateCasts;

        public override void Reset()
        {
            _count = 0;
            _gateCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherId);
            sink.RegisterOwnedActionId(9287u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (gateActionId != 0u && cast.ActionId == gateActionId)
                _gateCasts++;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (gateActionId != 0u && cast.ActionId == gateActionId && _gateCasts > 0)
                _gateCasts--;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherId && _count < _lines.Length)
                _lines[_count++] = new MineLine { OriginXZ = source.PosXZ, FacingRad = source.FacingRad, EndSec = nowSec + 5.6f };
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherId)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(_lines[i].OriginXZ, source.PosXZ) < 1f)
                {
                    _lines[i] = _lines[--_count];
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (gateActionId != 0u && _gateCasts > 1)
                return;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                sink.SubmitHazard(HazardSpec.Rect(l.OriginXZ, l.FacingRad, 40f, 2f, MathF.Max(world.NowSec, l.EndSec - 0.35f), l.EndSec, backLengthYalms: 10f, id: 9287u + (uint)i));
            }
        }
    }

    /// <summary>Keeps Chainsaw rect (4.6x2) active across all 5 hits.</summary>
    private sealed class ChainsawComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint FirstActionId = 8360u;
        private const uint RestActionId = 8361u;
        private bool _active;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _endSec;
        private int _hits;

        public override void Reset()
        {
            _active = false;
            _hits = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(FirstActionId);
            sink.RegisterOwnedActionId(RestActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != FirstActionId)
                return;
            _active = true;
            _hits = 0;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facingRad = cast.RotationRad;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (FirstActionId or RestActionId))
                return;
            if (++_hits >= 5)
            {
                _active = false;
                _hits = 0;
            }
            else
            {
                _endSec = nowSec + 1.5f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 2f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var endSec = _endSec;
            if (_active && endSec > world.NowSec)
                sink.SubmitHazard(HazardSpec.Rect(_originXZ, _facingRad, 4.6f, 1f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: FirstActionId, actionId: FirstActionId));
        }
    }

    /// <summary>Tracks Gunsaw 4-hit line bait (60.9x2) after GunsawFirst.</summary>
    private sealed class GunsawComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint FirstActionId = 8362u;
        private const uint RestActionId = 8363u;
        private bool _active;
        private ulong _casterId;
        private ulong _targetId;
        private float _endSec;
        private int _hits;

        public override void Reset()
        {
            _active = false;
            _hits = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(FirstActionId);
            sink.RegisterOwnedActionId(RestActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == FirstActionId)
            {
                _active = true;
                _casterId = caster.EntityId;
                _targetId = cast.TargetEntityId;
                _hits = 0;
                _endSec = nowSec + 4f;
            }
            else if (cast.ActionId == RestActionId && _active)
            {
                if (++_hits >= 4)
                {
                    _active = false;
                    _hits = 0;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !world.TryFindActor(_casterId, out var caster) || !world.TryFindActor(_targetId, out var target))
                return;
            var delta = target.PosXZ - caster.PosXZ;
            if (delta.LengthSquared() < 0.01f)
                return;
            sink.SubmitHazard(HazardSpec.Rect(caster.PosXZ, MechanicsMath.FacingFromDirection(delta), 60.9f, 1f, world.NowSec, _endSec, id: FirstActionId, dangerWeight: 1.5f, actionId: FirstActionId));
        }
    }

    /// <summary>Guides Prey-marked player (status 1253) to bait Thermobaric Charge outside 23y from center.</summary>
    private sealed class ThermobaricChargeBaitComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
    {
        private const uint PreyStatusId = 1253u;
        private ulong _targetId;
        private float _endSec;

        public override void Reset() => _targetId = 0UL;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(8366u);

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == PreyStatusId)
            {
                _targetId = actor.EntityId;
                _endSec = nowSec + MathF.Max(1f, status.RemainingSec);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == PreyStatusId && actor.EntityId == _targetId)
                _targetId = 0UL;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_targetId != 0UL && world.NowSec > _endSec + 0.5f)
                _targetId = 0UL;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_targetId == 0UL || _targetId != world.Player.EntityId)
                return;
            sink.SubmitHazard(HazardSpec.Circle(center, 23f, world.NowSec, _endSec, id: 8366u, dangerWeight: 2f));
        }
    }
}
