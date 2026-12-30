using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03thordan;

/// <summary>The Singularity Reactor (normal).</summary>
public sealed class T03thordanEncounterScript : EcsEncounterModule
{
    public const string Key = "t03thordan";
    public const uint MapTerritoryId = 437u;
    private const float ResultGrace = 0.6f;

    private static float CastEnd(float end, float now, float duration) =>
        float.IsFinite(end) && end > now ? end : now + duration;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03thordanEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 24f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Trial/T03Thordan/T03Thordan.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 24f));
        b.Oid(0x1073u, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 4205u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 4198u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent migrations verified against CN Lumina (Territory 437 / CFC 90).
        // 4228..4231 (Heavenly Heel/Skyward Leap fire puddles): cast=3.0s, ct=2, ta=true -> CastLocation.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4231u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4230u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4229u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4228u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        // 4225 (unnamed proximity AoE, omen=27): cast=6.0s, ct=5, ta=false -> SourceActor; retains conservative 38y radius.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4225u, HazardShape.Circle, 38f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.0f));
        // 4222 (Spiral Thrust): cast=3.0s, ct=4, er=52 (+hitbox), xa=12 (hw=6), ta=false -> SourceActor.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4222u, HazardShape.Rect, 54.2f, 6f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        // Heavy Impact (4218..4221): cast=3.0s, ct=3, ta=false -> SourceActor; can stop mid-sequence and restart.
        const float halfAngle = 3f * MathF.PI / 4f;
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4218u, HazardShape.Cone, 6.5f, halfAngle, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4219u, HazardShape.DonutSector, 12f, 6.5f, halfAngle, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4220u, HazardShape.DonutSector, 18f, 12f, halfAngle, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4221u, HazardShape.DonutSector, 27f, 18f, halfAngle, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        // 4213 (Dimensional Collapse): cast=6.0s, ct=2, ta=true -> CastLocation; retains BMR 10y radius.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4213u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
        // 4197 (Comet): cast=3.0s, ct=2, er=6, ta=true -> CastLocation.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4197u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        // 4193/4192 (Ascalon's Mercy): cast=3.0s, ct=3, ta=false -> SourceActor.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4193u, HazardShape.Cone, 34.5f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4192u, HazardShape.Cone, 34.8f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1082u, 0x1083u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1074u, 0x1075u, 0x1076u, 0x1077u, 0x1078u, 0x1079u, 0x107Au, 0x107Bu, 0x107Cu, 0x107Du, 0x107Eu, 0x107Fu], priority: 10));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 21u, 5f, durationSec: 4.1f, clearActionId: 4195u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6.5f, entityDataId: 2004777u, dropActionId: 0u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 29u, 6f, durationSec: 2.8f, clearActionId: 4234u));
        ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains,
            actionId: 4232u, relativeBreakDeltaYalms: 13f, useRelativeBreakDistance: true));
        ActivatePersistentComponent(new ShiningBlade(this, 4213u));
        ActivatePersistentComponent(new ShiningBlade(this, 4214u));
        ActivatePersistentComponent(new BrightFlare(this));
        ActivatePersistentComponent(new SpiralPierce(this));
        ActivatePersistentComponent(new FaithTowers(this));
        ActivatePersistentComponent(new Gaze(this, 4201u, invertLookAt: false));
        ActivatePersistentComponent(new CleaveComponent(this, 4190u, HazardShape.Cone, 11.8f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x1073u], originAtTarget: false));
    }

    private sealed class ShiningBlade(EncounterModule module, uint knightDataId) : EncounterComponent(module)
    {
        private const float Interval = 2.1f;
        private const float Turn = 5f * MathF.PI / 8f;
        private ulong _knight;
        private int _step;
        private Vector2 _origin;
        private float _heading;
        private float _hitAt;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(4199u);
            sink.RegisterOwnedActionId(4120u);
            sink.RegisterOwnedActionId(4121u);
            sink.RegisterOwnedActionId(4210u);
        }

        public override void Reset() => (_knight, _step, _hitAt) = (0, 0, 0f);

        public override void OnActorNpcYell(in EncounterActor actor, ushort id, float nowSec)
        {
            if (id is 2547 or 2548 && _step == 0) _hitAt = nowSec + 5f;
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (_step == 0 && actor.DataId == knightDataId && _hitAt > nowSec)
                Start(in actor, _hitAt);
        }

        private void Start(in EncounterActor actor, float hitAt)
        {
            _knight = actor.EntityId;
            _step = 1;
            _origin = actor.PosXZ;
            _heading = actor.FacingRad;
            _hitAt = hitAt;
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.EntityId == _knight) Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            // Only the summon or its yells arm the charge. Later phases reuse the entrance.
            if (cast.ActionId == 4199u && _step == 0)
                _hitAt = nowSec + 7.1f;
            if (cast.ActionId == 4120u && caster.DataId == knightDataId && _step <= 1 && _hitAt > nowSec)
                Start(in caster, nowSec + 4.1f);
            if (_knight == 0 || caster.EntityId != _knight) return;
            if (cast.ActionId == 4121u)
                Reset();
            else if (cast.ActionId == 4210u && MathF.Abs(nowSec - _hitAt) <= ResultGrace)
                Advance(nowSec);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_step is not (1 or 2) || world.NowSec < _hitAt || world.NowSec >= _hitAt + Interval) return;
            // A missed effect can be confirmed by the knight reaching the predicted landing.
            if (world.TryFindActor(_knight, out var actor) && !actor.IsDead &&
                Vector2.DistanceSquared(actor.PosXZ, Landing(_origin, Aim(_heading))) < 1f)
                Advance(_hitAt);
        }

        private void Advance(float hitAt)
        {
            if (++_step > 3) { Reset(); return; }
            _origin = Landing(_origin, Aim(_heading));
            _heading += Turn;
            _hitAt = hitAt + Interval;
        }

        // The knight stops short of the helper on the arena rim.
        private static Vector2 Aim(float heading) => 22f * MechanicsMath.DirectionFromFacing(heading);
        private static Vector2 Landing(Vector2 from, Vector2 aim) => aim - 2.7f * Vector2.Normalize(aim - from);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_knight == 0 || _step == 0 || world.NowSec > _hitAt + ResultGrace) return;
            var from = _origin;
            if (_step > 1 && world.TryFindActor(_knight, out var actor) && Vector2.DistanceSquared(from, actor.PosXZ) < 1f)
                from = actor.PosXZ;

            for (var step = _step; step <= 3; step++)
            {
                var aim = Aim(_heading + (step - _step) * Turn);
                var end = MathF.Max(world.NowSec + 0.1f, _hitAt + (step - _step) * Interval);
                var line = HazardSpec.Rect(from, MechanicsMath.FacingBetween(from, aim), Vector2.Distance(from, aim),
                    3f, MathF.Max(world.NowSec, end - 0.35f), end, id: (uint)_knight ^ ((uint)step << 24), actionId: 4210u);
                if (step == _step) sink.SubmitHazard(in line);
                else sink.SubmitFutureHazard(in line);
                from = Landing(from, aim);
            }
        }
    }

    private sealed class BrightFlare(EncounterModule module) : EncounterComponent(module)
    {
        private readonly (ulong Id, Vector2 Position, float HitAt)[] _spheres = new (ulong, Vector2, float)[16];

        private int _count;

        public override void Reset() => _count = 0;
        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(4211u);

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == 4225u) Track(in actor, nowSec, resolved: false);
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == 4225u) Track(in actor, nowSec, resolved: true);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 4211u) Track(in caster, nowSec, resolved: true);
        }

        // Resolved spheres linger in the arena. Keep their IDs until the pull resets.
        private void Track(in EncounterActor actor, float nowSec, bool resolved)
        {
            if (actor.EntityId == 0) return;
            var i = 0;
            while (i < _count && _spheres[i].Id != actor.EntityId) i++;
            if (i == _spheres.Length) return;
            if (i == _count) _count++;
            else if (!resolved) return;
            _spheres[i] = (actor.EntityId, actor.PosXZ, resolved ? 0f : nowSec + 4.8f);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var sphere = ref _spheres[i];
                if (sphere.HitAt == 0f || world.NowSec > sphere.HitAt + ResultGrace) continue;
                var end = MathF.Max(world.NowSec + 0.1f, sphere.HitAt);
                sink.SubmitHazard(HazardSpec.Circle(sphere.Position, 6f, MathF.Max(world.NowSec, end - 0.35f), end,
                    id: (uint)sphere.Id, actionId: 4211u));
            }
        }
    }

    private sealed class SpiralPierce(EncounterModule module) : EncounterComponent(module)
    {
        private ulong _source;
        private ulong _target;
        private float _end;

        public override void Reset() => _source = 0;
        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(4223u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 4223u)
                (_source, _target, _end) = (caster.EntityId, cast.TargetEntityId, CastEnd(cast.EndSec, nowSec, 4f));
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 4223u && caster.EntityId == _source) Reset();
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnCastFinished(in caster, in cast, nowSec);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnCastFinished(in caster, in cast, nowSec);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_source == 0 || _target == world.Player.EntityId || world.NowSec >= _end + ResultGrace
                || !world.TryFindActor(_source, out var source) || source.IsDead
                || !world.TryFindActor(_target, out var target) || target.IsDead) return;
            var delta = target.PosXZ - source.PosXZ;
            if (delta.LengthSquared() < 0.01f) return;
            var end = _end > world.NowSec ? _end : world.NowSec + 0.1f;
            sink.SubmitHazard(HazardSpec.Rect(source.PosXZ, MechanicsMath.FacingFromDirection(delta), delta.Length(),
                6f, MathF.Max(world.NowSec, end - 0.35f), end, certainty: HazardCertainty.AllyOwnedDynamic,
                ownerEntityId: _target, id: (uint)_source, actionId: 4223u));
        }
    }

    private sealed class FaithTowers : EncounterComponent
    {
        private const uint Faith = 4215u;
        private readonly TowerSpec[] _casts = new TowerSpec[3];
        private readonly (ulong Source, ulong Target, float Until)[] _chains = new (ulong, ulong, float)[4];
        private readonly Towers _open;
        private float _assignAt;
        private float _resolveAt;

        public FaithTowers(EncounterModule module) : base(module) => _open = new Towers(module, Faith, 2f);

        public override void Reset()
        {
            Array.Clear(_casts);
            Array.Clear(_chains);
            _open.ClearTowers();
            _assignAt = _resolveAt = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => _open.RegisterOwnedIds(sink);

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 9u) return;
            for (var i = 0; i < _chains.Length; i++)
            {
                if (_chains[i].Until > nowSec && _chains[i].Source != source.EntityId) continue;
                _chains[i] = (source.EntityId, tether.TargetEntityId, nowSec + 15f);
                return;
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != 9u) return;
            for (var i = 0; i < _chains.Length; i++)
            {
                var pair = _chains[i];
                if (pair.Source != source.EntityId && pair.Target != source.EntityId) continue;
                if (tether.TargetEntityId == 0 || tether.TargetEntityId == pair.Source || tether.TargetEntityId == pair.Target)
                    _chains[i] = default;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Faith) return;
            var end = CastEnd(cast.EndSec, nowSec, 8f);
            for (var i = 0; i < _casts.Length; i++)
            {
                if (_casts[i].SourceEntityId != 0 && _casts[i].SourceEntityId != caster.EntityId
                    && _casts[i].ResolveAtSec + ResultGrace > nowSec) continue;
                _casts[i] = new TowerSpec
                {
                    SourceEntityId = caster.EntityId, PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    RadiusYalms = 2f, MinSoakers = 1, MaxSoakers = 1, ResolveAtSec = end
                };
                // Chain markers follow the tower casts by a few frames.
                if (_resolveAt <= nowSec)
                    _assignAt = nowSec + 0.15f;
                _resolveAt = MathF.Max(_resolveAt, end);
                return;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Faith) return;
            _resolveAt = 0f;
            for (var i = 0; i < _casts.Length; i++)
            {
                if (_casts[i].SourceEntityId == caster.EntityId)
                    _casts[i] = default;
                _resolveAt = MathF.Max(_resolveAt, _casts[i].ResolveAtSec);
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnCastFinished(in caster, in cast, nowSec);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnCastFinished(in caster, in cast, nowSec);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (world.NowSec < _assignAt || world.NowSec >= _resolveAt + ResultGrace) return;
            var self = world.Player.EntityId;
            foreach (var pair in _chains)
            {
                if (pair.Until <= world.NowSec || (pair.Source != self && pair.Target != self)) continue;
                if (!world.TryFindActor(pair.Source == self ? pair.Target : pair.Source, out var partner) || !partner.IsDead)
                    return;
            }
            if (world.HasStatus(self, 769u)) return;

            _open.ClearTowers();
            foreach (var tower in _casts)
            {
                var remaining = tower.ResolveAtSec - world.NowSec;
                if (tower.SourceEntityId == 0 || remaining <= -ResultGrace) continue;
                var distance = Vector2.Distance(world.Player.PosXZ, tower.PosXZ);
                if (distance <= tower.RadiusYalms)
                {
                    // Hold an occupied tower until the result, without extending the travel budget.
                    _open.ClearTowers();
                    _open.AddTower(remaining > 0f ? tower : tower with { ResolveAtSec = world.NowSec + 0.1f });
                    break;
                }
                if (distance > tower.RadiusYalms + 6f * (remaining - 0.35f)) continue;
                if (!Occupied(in world, in tower))
                    _open.AddTower(in tower);
            }
            _open.Emit(in world, sink);
        }

        private static bool Occupied(in EncounterWorldView world, in TowerSpec tower)
        {
            foreach (ref readonly var member in world.Party)
                if (member.IsAlive && member.EntityId != world.Player.EntityId &&
                    Vector2.DistanceSquared(member.PosXZ, tower.PosXZ) <= tower.RadiusYalms * tower.RadiusYalms)
                    return true;
            return false;
        }
    }
}
