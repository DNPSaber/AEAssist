using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P6nhegemone;

/// <summary>Hegemone, Abyssos: The Sixth Circle.</summary>
public sealed class P6nhegemoneEncounterScript : EcsEncounterModule
{
    public const string Key = "p6nhegemone";
    public const uint MapTerritoryId = 1083u;
    private static readonly Vector2 Center = new(100f, 100f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P6nhegemoneEncounterScript()
        : base(ArenaBoundsSpec.Rect(Center, 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P6NHegemone/P6NHegemone.cs
        b.BaseArena(ArenaBoundsSpec.Rect(Center, 20f, 20f));
        b.Oid(0x3A35u, 10, isBoss: true);
        b.Action(30811u, 11);
        b.Action(30814u, 14);
        b.Icon(343u, 343);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30798u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StropheIxou(this));
        ActivatePersistentComponent(new Polyominoid(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 30809u, HazardShape.Cone, 40f, MathF.PI / 4f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 30810u, HazardShape.Cone, 40f, MathF.PI / 4f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 5f));
        var darkAshes = new SpreadFromCastComponent(this, 30815u, 6f, suppressHeadmarkerId: 101u, defaultDurationSec: 8f);
        ActivatePersistentComponent(new Transmission(this, darkAshes));
        ActivatePersistentComponent(darkAshes);
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 30813u, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 30812u, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5f));
    }

    private sealed class Transmission(EncounterModule module, SpreadFromCastComponent darkAshes) : EncounterComponent(module)
    {
        private const uint Glossomorph = 3314u;
        private const uint OutOfControl = 3316u;
        private const uint ReekHavoc = 31213u;
        private const float HalfAngle = MathF.PI / 12f;
        private readonly (ulong Source, ActorCastInfo Cast)[] _sprays = new (ulong, ActorCastInfo)[8];
        private int _count;
        private float _ashesAt;

        public override void Reset()
        {
            _count = 0;
            _ashesAt = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(30799u);
            sink.RegisterOwnedActionId(ReekHavoc);
            sink.RegisterOwnedHeadmarkerId(354u);
            sink.RegisterOwnedTetherId(208u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == darkAshes.ActionId)
                _ashesAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + darkAshes.DefaultDurationSec;
            if (cast.ActionId != ReekHavoc)
                return;
            Remove(caster.EntityId);
            if (_count < _sprays.Length)
            {
                _sprays[_count++] = (caster.EntityId, cast with
                {
                    LocationXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.4f
                });
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == ReekHavoc)
                Remove(caster.EntityId);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnEventCast(in caster, in cast, nowSec);

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnEventCast(in caster, in cast, nowSec);

        private void Remove(ulong source)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_sprays[i].Source != source)
                    continue;
                _sprays[i] = _sprays[--_count];
                break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _sprays[i].Cast.EndSec + 0.5f)
                    _sprays[i] = _sprays[--_count];
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var player = world.Player;
            var locked = world.HasStatus(player.EntityId, OutOfControl);
            var positioning = world.TryGetStatus(player.EntityId, Glossomorph, out var infection)
                && infection.RemainingSec is > 0f and <= 6f && player.IsAlive && !locked;
            var expires = world.NowSec + infection.RemainingSec;
            var spreadBeforeLock = positioning && darkAshes.SpreadCount > 0 && _ashesAt - expires is >= 0f and <= 5f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var spray = ref _sprays[i];
                if (locked && Matches(spray.Cast, player))
                    continue;
                EmitCone(sink, spray.Source, spray.Cast.LocationXZ, spray.Cast.RotationRad, world.NowSec, spray.Cast.EndSec);
            }

            foreach (ref readonly var ally in world.Party)
            {
                if (!ally.IsAlive || ally.EntityId == player.EntityId)
                    continue;

                // Resolve overlapping hazards at the stun. The solver reserves its own escape margin.
                if (spreadBeforeLock)
                {
                    sink.SubmitHazard(HazardSpec.Circle(ally.PosXZ, darkAshes.RadiusYalms + 0.5f,
                        MathF.Max(world.NowSec, expires - 0.35f), expires, ownerEntityId: ally.EntityId,
                        id: 0x40000000u ^ darkAshes.ActionId ^ (uint)ally.EntityId, actionId: darkAshes.ActionId)
                        with { SuppressSpatialPreemptionJitter = true });
                }

                float hit;
                if (world.TryGetStatus(ally.EntityId, OutOfControl, out var stun) && stun.RemainingSec > 0.35f)
                    hit = world.NowSec + stun.RemainingSec - 0.15f;
                else if (world.TryGetStatus(ally.EntityId, Glossomorph, out var other) && other.RemainingSec is > 0f and <= 3f)
                    hit = positioning && MathF.Abs(other.RemainingSec - infection.RemainingSec) < 0.5f
                        ? expires : world.NowSec + other.RemainingSec + 4.9f;
                else
                    continue;
                var casting = false;
                for (var i = 0; i < _count; i++)
                    casting |= Matches(_sprays[i].Cast, ally);
                if (!casting)
                    EmitCone(sink, ally.EntityId, ally.PosXZ, ally.FacingRad, world.NowSec, hit);
            }

            if (!positioning)
                return;
            // Leave the side open so Choros Ixou can dictate which edge is safe.
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StayOutside,
                TargetXZ = Center,
                RadiusYalms = 18f,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                StartSec = world.NowSec,
                EndSec = MathF.Max(world.NowSec, expires - 0.65f),
                IsMandatory = true
            });

            if (infection.RemainingSec > 1f)
                return;
            var inward = new ForbiddenFacingArc
            {
                CenterAngleRad = MechanicsMath.FacingBetween(player.PosXZ, Center),
                HalfAngleRad = 2f * MathF.PI / 3f,
                ActivateAtSec = expires - 0.2f,
                ExpireAtSec = expires + 0.15f
            };
            sink.SubmitForbiddenFacingArc(in inward);
            foreach (ref readonly var ally in world.Party)
            {
                if (!ally.IsAlive || ally.EntityId == player.EntityId)
                    continue;
                sink.SubmitForbiddenFacingArc(inward with
                {
                    CenterAngleRad = MechanicsMath.FacingBetween(player.PosXZ, ally.PosXZ),
                    HalfAngleRad = HalfAngle + MathF.PI / 90f
                });
            }
        }

        private static bool Matches(in ActorCastInfo cast, in EncounterActor actor) =>
            Vector2.DistanceSquared(cast.LocationXZ, actor.PosXZ) < 0.25f &&
            MathF.Abs(MechanicsMath.AngleDelta(cast.RotationRad, actor.FacingRad)) < 0.1f;

        private static void EmitCone(IMechanicSink sink, ulong source, Vector2 origin, float facing, float now, float hit)
        {
            var end = MathF.Max(now + 0.1f, hit);
            sink.SubmitHazard(HazardSpec.Cone(origin, facing, 60f, HalfAngle, MathF.Max(now, end - 0.35f), end,
                id: ReekHavoc ^ (uint)source, ownerEntityId: source, actionId: ReekHavoc));
        }
    }

    private sealed class Polyominoid(EncounterModule module) : EncounterComponent(module)
    {
        // Each quadrant uses two adjacent bits in each of two rows of the 4x4 board.
        private const int QuadrantMask = 0x33;
        private readonly ulong[] _targets = new ulong[4];
        private int _cells;
        private int _castCells;
        private int _resolved;
        private float _activation;
        private bool _sigma;

        public override void Reset()
        {
            Array.Clear(_targets);
            _cells = 0;
            _castCells = 0;
            _resolved = 0;
            _activation = 0f;
            _sigma = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(30797u);
            for (uint id = 30803u; id <= 30808u; id++)
                sink.RegisterOwnedActionId(id);
            sink.RegisterOwnedTetherId(207u);
        }

        private static int Quadrant(Vector2 point) => (point.X > Center.X ? 1 : 0) + (point.Y > Center.Y ? 2 : 0);
        private static int Offset(int quadrant) => (quadrant & 1) * 2 + (quadrant >> 1) * 8;

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is < 1 or > 4 || _castCells != 0)
                return;
            var pattern = mapEffect.State switch
            {
                0x00020001u or 0x00100001u => 0x21,
                0x00400020u or 0x00800020u => 0x12,
                0x02000100u or 0x04000100u => QuadrantMask,
                _ => 0
            };
            // The marker disappears before the damage cast starts.
            if (pattern == 0)
                return;
            var quadrant = mapEffect.Index - 1;
            var shift = Offset(quadrant);
            _cells = (_cells & ~(QuadrantMask << shift)) | (pattern << shift);
            if (mapEffect.State is 0x00100001u or 0x00800020u or 0x04000100u)
            {
                _resolved |= 1 << quadrant;
                _activation = mapEffect.ObservedAtSec + 1.95f;
            }
            else
            {
                _activation = mapEffect.ObservedAtSec + (_sigma ? 10f : 8.1f);
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 207u || _castCells != 0)
                return;
            _sigma = true;
            _activation = nowSec + 10f;
            _targets[Quadrant(source.PosXZ)] = tether.TargetEntityId;
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == 207u || (tether.TetherId == 0u && source.DataId == 0x3AD9u))
                _targets[Quadrant(source.PosXZ)] = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 30803u or 30806u:
                    Reset();
                    _sigma = cast.ActionId == 30806u;
                    break;
                case 30809u or 30810u when _cells != 0 && _castCells == 0:
                    // Choros Ixou resolves just before the tiles in combined patterns.
                    _activation = MathF.Max(_activation, (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.6f);
                    break;
                case 30805u:
                    // The cast location is the midpoint of the leading edge, not the tile center.
                    var center = cast.HasLocation ? cast.LocationXZ + 5f * MechanicsMath.DirectionFromFacing(cast.RotationRad) : caster.PosXZ;
                    var col = (int)MathF.Round((center.X - 85f) / 10f);
                    var row = (int)MathF.Round((center.Y - 85f) / 10f);
                    if ((uint)col >= 4 || (uint)row >= 4)
                        break;
                    // Keep predictions through partial cast batches unless a cast contradicts them.
                    _castCells |= 1 << (row * 4 + col);
                    if ((_castCells & ~_cells) != 0)
                        _cells = 0;
                    _activation = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f;
                    break;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 30803u or 30805u or 30806u)
                Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 30805u)
                Reset();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnEventCast(in caster, in cast, nowSec);

        public override void Update(in EncounterWorldView world)
        {
            if (_activation > 0f && world.NowSec > _activation + 0.75f)
                Reset();
            if (!_sigma || _castCells != 0 || _cells == 0)
                return;

            // Commit each exchange once. Final map states take precedence over tethers.
            for (var q = 0; q < _targets.Length; q++)
            {
                if (_targets[q] == 0 || !world.TryFindActor(_targets[q], out var target))
                    continue;
                var other = Quadrant(target.PosXZ);
                var pair = (1 << q) | (1 << other);
                if ((_resolved & pair) != 0 || q == other)
                    continue;
                var a = Offset(q);
                var b = Offset(other);
                var first = (_cells >> a) & QuadrantMask;
                var second = (_cells >> b) & QuadrantMask;
                if (first == 0 || second == 0)
                    continue;
                _cells ^= ((first ^ second) << a) | ((first ^ second) << b);
                _resolved |= pair;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var cells = _cells | _castCells;
            if (cells == 0)
                return;
            var end = MathF.Max(world.NowSec + 0.1f, _activation);
            for (var i = 0; i < 16; i++)
            {
                if ((cells & (1 << i)) == 0)
                    continue;
                var center = new Vector2(85f + 10f * (i % 4), 85f + 10f * (i / 4));
                sink.SubmitHazard(HazardSpec.Rect(center, 0f, 5f, 5f, MathF.Max(world.NowSec, end - 0.35f), end,
                    backLengthYalms: 5f, id: 30805u | ((uint)i << 16), actionId: 30805u));
            }
        }
    }

    private sealed class StropheIxou(EncounterModule module) : EncounterComponent(module)
    {
        private const int Waves = 8;
        private const float Interval = 1.57f;
        private const float Step = MathF.PI / 4f;
        private float _iconAt;
        private float _increment;
        private float _facing;
        private float _nextHit;
        private int _remaining;
        private bool _missed;

        public override void Reset()
        {
            _remaining = 0;
            _missed = false;
            _increment = 0f;
            _iconAt = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(167u);
            sink.RegisterOwnedHeadmarkerId(168u);
            sink.RegisterOwnedActionId(31249u);
            sink.RegisterOwnedActionId(31250u);
            sink.RegisterOwnedActionId(31251u);
            for (uint id = 31252u; id <= 31255u; id++)
                sink.RegisterOwnedActionId(id);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is not (167u or 168u))
                return;
            _iconAt = nowSec;
            _increment = iconId == 168u ? Step : -Step;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (31252u or 31253u))
                return;
            if (cast.ActionId == 31253u && _remaining == Waves)
                return;
            if (nowSec - _iconAt > 1f)
                _increment = 0f;
            // The two casts face opposite ways. Their instant effects both report the front facing.
            _facing = MechanicsMath.NormalizeSignedAngle(cast.RotationRad + (cast.ActionId == 31253u ? MathF.PI : 0f));
            _nextHit = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            _remaining = Waves;
            _missed = false;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 31249u or 31250u or 31252u or 31253u)
                Reset();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 31252u or 31253u)
                OnEventCast(in caster, in cast, nowSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var first = cast.ActionId is 31252u or 31253u;
            if (_remaining == 0 || (!first && cast.ActionId is not (31254u or 31255u)))
                return;
            // Both helpers and all their targets belong to one wave.
            CatchUp(nowSec);
            if (_remaining == 0 || first != (_remaining == Waves) || (!first && nowSec < _nextHit - 0.35f))
                return;
            if (!first && _increment == 0f)
            {
                // Without an icon, wait for a measured turn of the expected size.
                var delta = MechanicsMath.AngleDelta(_facing, cast.RotationRad);
                if (MathF.Abs(MathF.Abs(delta) - (Waves - _remaining) * Step) > 0.1f)
                    return;
                _increment = MathF.CopySign(Step, delta);
                _facing = cast.RotationRad;
            }
            _missed = false;
            Advance(nowSec);
        }

        private void Advance(float hit)
        {
            if (--_remaining == 0)
            {
                Reset();
                return;
            }
            _facing = MechanicsMath.NormalizeSignedAngle(_facing + _increment);
            _nextHit = hit + Interval;
        }

        public override void Update(in EncounterWorldView world) => CatchUp(world.NowSec);

        private void CatchUp(float now)
        {
            if (_remaining == 0 || now <= _nextHit + 0.35f)
                return;
            if (_missed || now > _nextHit + Interval + 0.35f)
            {
                Reset();
                return;
            }
            _missed = true;
            Advance(_nextHit);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_increment == 0f && _remaining != Waves)
                return;
            var count = Math.Min(_remaining, _increment == 0f ? 1 : 3);
            for (var step = 0; step < count; step++)
            {
                var wave = Waves - _remaining + step;
                var end = MathF.Max(world.NowSec + 0.1f, _nextHit + step * Interval);
                for (var side = 0; side < 2; side++)
                {
                    var action = (wave == 0 ? 31252u : 31254u) + (uint)side;
                    var facing = MechanicsMath.NormalizeSignedAngle(_facing + step * _increment + side * MathF.PI);
                    var cone = HazardSpec.Cone(Center, facing, 40f, Step / 2f, MathF.Max(world.NowSec, end - 0.35f), end,
                        id: action | ((uint)wave << 16), actionId: action);
                    if (step <= 1)
                        sink.SubmitHazard(in cone);
                    if (step > 0)
                        sink.SubmitFutureHazard(in cone);
                }
            }
        }
    }
}
