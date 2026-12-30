using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M03nbrutebomber;

/// <summary>
/// AAC Light-heavyweight M3 - Brute Bomber (CFC 989, Territory 1229).
/// </summary>
public sealed class M03nbrutebomberEncounterScript : EcsEncounterModule
{
    public const string Key = "m03nbrutebomber";
    public const uint MapTerritoryId = 1229u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M03nbrutebomberEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M03NBruteBomber/M3NBruteBomber.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f));
        b.Oid(0x42C2u, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37846u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BarbarousBarrage(this));
        ActivatePersistentComponent(new LariatCombo(this));
        ActivatePersistentComponent(new InfernalSpin(this));
        // Verified against CN Lumina (ta=false -> SourceActor) and live FFLogs diff=100 reports.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 37813u, HazardShape.Cone, 40f, 2.356f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 37838u, HazardShape.Donut, 16f, 8f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 7f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 37839u, HazardShape.Donut, 24f, 16f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 9f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 38541u, HazardShape.Circle, 6f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 39638u, HazardShape.Rect, 50f, 17f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 6.1f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 39639u, HazardShape.Rect, 50f, 17f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 6.1f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 37929u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 161u));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 37845u, iconId: 259u));
    }

    private sealed class BarbarousBarrage(EncounterModule module) : EncounterComponent(module)
    {
        private static readonly Vector2[] Towers = [new(106f, 94f), new(106f, 106f), new(94f, 106f), new(94f, 94f)];
        private const float Radius = 4f;
        private float _resolveAt;
        private float _yieldAt;
        private int _selected = -1;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(37810u);
            sink.RegisterOwnedActionId(37811u);
            sink.RegisterOwnedActionId(37812u);
        }

        public override void Reset()
        {
            _resolveAt = _yieldAt = 0f;
            _selected = -1;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is < 1 or > 8)
                return;
            if (mapEffect.State is 0x00080004u or 0x00040004u)
                Reset();
            else if (_resolveAt == 0f && mapEffect.State == (mapEffect.Index <= 4 ? 0x00020004u : 0x00020001u))
                _resolveAt = mapEffect.ObservedAtSec + 10.1f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 37811u or 37812u)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_resolveAt == 0f)
                return;
            if (world.NowSec > _resolveAt + 0.5f)
            {
                Reset();
                return;
            }

            var occupied = 0;
            foreach (ref readonly var member in world.Party)
            {
                if (!member.IsAlive || member.EntityId == world.Player.EntityId)
                    continue;
                var tower = TowerAt(member.PosXZ);
                if (tower >= 0)
                    occupied |= 1 << tower;
            }

            var player = world.Player.PosXZ;
            var current = TowerAt(player);
            var reach = MathF.Max(0f, _resolveAt - world.NowSec - 0.5f) * 6f;
            if (current >= 0 && ((occupied & (1 << current)) == 0 || _selected < 0 ||
                Vector2.DistanceSquared(player, Launch(_selected)) > reach * reach))
                _selected = current;

            // Ignore allies passing through a reserved tower.
            if (_selected >= 0 && (occupied & (1 << _selected)) == 0)
            {
                _yieldAt = 0f;
                return;
            }
            if (_selected >= 0 && _yieldAt == 0f)
                _yieldAt = world.NowSec + 0.6f;
            if (world.NowSec < _yieldAt)
                return;

            _selected = current;
            var best = reach * reach;
            for (var i = 0; i < Towers.Length; ++i)
            {
                if ((occupied & (1 << i)) != 0)
                    continue;
                var distance = Vector2.DistanceSquared(player, Launch(i));
                if (distance < best)
                {
                    _selected = i;
                    best = distance;
                }
            }
            _yieldAt = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_selected < 0 || world.Player.IsDead)
                return;

            var self = PartyBitMask.FromSlot(Math.Max(0, world.PlayerSlot));
            var end = MathF.Max(_resolveAt, world.NowSec + 0.1f);
            var slots = default(SlotCandidateBuffer8);
            // Keep the local reservation in slot zero even when the party is incomplete.
            for (byte i = 0; i < Towers.Length; ++i)
            {
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = i,
                    AnchorXZ = Launch((_selected + i) % Towers.Length),
                    CoreRadiusYalms = 0.4f,
                    IsVitalSlot = true,
                    ForbiddenPartyMask = i == 0 ? PartyBitMask.All8 & ~self : self
                };
            }
            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = 37810u,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = 4,
                Slots = slots,
                ResolveAtSec = end,
                AllowedPartyMask = PartyBitMask.All8
            });

            if (TowerAt(world.Player.PosXZ) != _selected)
                return;
            var origin = Towers[_selected];
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = origin,
                IsRadial = true,
                DistanceYalms = 22f,
                ImmuneCanNegate = true,
                TargetPartyMask = self,
                StartSec = world.NowSec,
                EndSec = end,
                ScopeShape = HazardSpec.Circle(origin, Radius, MathF.Max(world.NowSec, end - 0.35f), end, actionId: 37811u)
            });
        }

        private static int TowerAt(Vector2 position)
        {
            for (var i = 0; i < Towers.Length; ++i)
                if (Vector2.DistanceSquared(Towers[i], position) <= Radius * Radius)
                    return i;
            return -1;
        }

        private static Vector2 Launch(int i) =>
            Towers[i] + Vector2.Normalize(new Vector2(100f, 100f) - Towers[i]) * 2.3f;
    }

    private sealed class InfernalSpin(EncounterModule module) : EncounterComponent(module)
    {
        private const float Step = MathF.PI / 4f;
        private Vector2 _origin;
        private HazardSpec _rain;
        private float? _firstFacing;
        private float _facing, _increment, _end, _markerUntil;
        private ulong _helper;
        private uint _action;
        private int _remaining;
        private bool _predicted;

        private uint FollowUp => _action is 39768u or 39769u ? 39769u : 39771u;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(37837u);
            for (var id = 37840u; id <= 37842u; ++id)
                sink.RegisterOwnedActionId(id);
            for (var id = 39746u; id <= 39748u; ++id)
                sink.RegisterOwnedActionId(id);
            for (var id = 39768u; id <= 39771u; ++id)
                sink.RegisterOwnedActionId(id);
            sink.RegisterOwnedHeadmarkerId(167u);
            sink.RegisterOwnedHeadmarkerId(168u);
        }

        public override void Reset()
        {
            _rain = default;
            ResetSpin();
        }

        private void ResetSpin()
        {
            _remaining = 0;
            _firstFacing = null;
            _helper = _action = 0;
            _increment = _markerUntil = 0f;
            _predicted = false;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is not (167u or 168u))
                return;
            _increment = iconId == 167u ? -Step : Step;
            _markerUntil = nowSec + 2f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id == 37837u)
            {
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _rain = HazardSpec.Circle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 8f, end - 0.35f, end,
                    ownerEntityId: caster.EntityId, id: id, actionId: id);
                return;
            }
            var visual = id is 37840u or 37841u or 39746u or 39747u;
            if (visual)
            {
                if (nowSec >= _markerUntil)
                    _increment = id is 37840u or 39746u ? -Step : Step;
                if (_remaining == 8 && _helper != 0)
                    return;
                id = id <= 37841u ? 39768u : 39770u;
            }
            if (id is 39768u or 39770u)
            {
                _firstFacing = cast.RotationRad;
                _remaining = 8;
            }
            else if (id is 39769u or 39771u)
            {
                if (_remaining == 0)
                    _remaining = 1;
                else if (_increment == 0f)
                {
                    var delta = MechanicsMath.NormalizeSignedAngle(cast.RotationRad - _facing);
                    if (MathF.Abs(MathF.Abs(delta) - Step) < 0.1f)
                        _increment = MathF.CopySign(Step, delta);
                }
                if (!_predicted && _remaining > 1)
                    --_remaining;
            }
            else
                return;

            _predicted = false;
            _action = id;
            _helper = visual ? 0 : caster.EntityId;
            _origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facing = cast.RotationRad;
            _end = cast.EndSec > nowSec ? cast.EndSec : nowSec + (_remaining == 8 ? 5f : 0.5f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            // The center cast can disappear before its damage lands.
            if (cast.ActionId == 37837u)
                _rain = default;
            else
                Resolve(cast.ActionId, nowSec);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => Resolve(cast.ActionId, nowSec);

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 37837u)
                _rain = default;
            if (cast.ActionId == _action || (_helper == 0 && cast.ActionId is 37840u or 37841u or 39746u or 39747u))
                ResetSpin();
        }

        private void Resolve(uint id, float nowSec)
        {
            // The effect and cast finish can report the same short cast.
            if (_remaining == 0 || id != _action || nowSec < _end - 0.5f)
                return;
            if (--_remaining == 0)
            {
                ResetSpin();
                return;
            }
            _action = FollowUp;
            _predicted = true;
            _facing = MechanicsMath.NormalizeSignedAngle(_facing + _increment);
            _end = nowSec + 1f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_rain.ActionId != 0 && world.NowSec > _rain.EndSec + 0.35f)
                _rain = default;
            if (_remaining == 0)
            {
                if (_markerUntil > 0f && world.NowSec > _markerUntil)
                    ResetSpin();
                return;
            }
            if (world.NowSec > _end + 0.5f)
                ResetSpin();
            else if (!_predicted && world.NowSec > _end + 0.25f)
                Resolve(_action, _end);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_rain.ActionId != 0)
                sink.SubmitHazard(_rain with
                {
                    StartSec = MathF.Max(world.NowSec, _rain.StartSec),
                    EndSec = MathF.Max(_rain.EndSec, world.NowSec + 0.1f)
                });
            if (_predicted && _increment == 0f)
                return;
            var count = Math.Min(_remaining, _increment == 0f ? 1 : 3);
            for (var i = 0; i < count; ++i)
            {
                var facing = MechanicsMath.NormalizeSignedAngle(_facing + i * _increment);
                var end = _end + i;
                var action = i == 0 ? _action : FollowUp;
                var hit = HazardSpec.Cone(_origin, facing, 40f, MathF.PI / 6f,
                    MathF.Max(world.NowSec, end - 0.35f), MathF.Max(end, world.NowSec + 0.1f),
                    ownerEntityId: _helper, id: action | ((uint)(8 - _remaining + i) << 16), actionId: action);
                if (i == 0)
                    sink.SubmitHazard(in hit);
                else
                    sink.SubmitFutureHazard(in hit);
            }

            if (_firstFacing is not { } first || _increment == 0f || world.Player.IsDead)
                return;

            // Cross the swept sector after the second hit. The chord stays clear of the next two cones.
            var angle = first + (_remaining >= 7 ? -1.5f : 0.5f) * _increment;
            var outer = _action >= 39770u && (_remaining == 8 || _remaining <= 4 || (_remaining == 7 && _rain.ActionId != 0));
            var deadline = _end + (_remaining is 7 or 6 ? 1f : 0f);
            if (outer && _rain.EndSec > world.NowSec)
                deadline = _rain.EndSec;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = _origin + MechanicsMath.DirectionFromFacing(angle) * (outer ? 10.5f : 5.75f),
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                DeadbandYalms = outer ? 0.65f : 1f,
                StartSec = world.NowSec,
                EndSec = MathF.Max(deadline, world.NowSec + 0.1f),
                IsMandatory = true
            });
        }
    }

    private sealed class LariatCombo(EncounterModule module) : EncounterComponent(module)
    {
        private const float ReturnDelay = 4.34f;
        private HazardSpec _first;
        private HazardSpec _second;

        public override void Reset() => _first = _second = default;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var id = 39644u; id <= 39655u; ++id)
                sink.RegisterOwnedActionId(id);
            sink.RegisterOwnedActionId(39808u);
            sink.RegisterOwnedActionId(39670u);
            sink.RegisterOwnedActionId(39671u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is < 39644u or > 39655u)
                return;
            var first = id is <= 39647u or 39652u or 39653u;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + (first ? 6.06f : 3.07f);
            if (id <= 39647u)
            {
                // The boss and helper can start in either order. Only the helper owns the actual rectangle.
                if (_first.OwnerEntityId == 0)
                    _first = Strike(id <= 39645u ? 39652u : 39653u, end);
                _second = Strike(id is 39644u or 39647u ? 39654u : 39655u, _first.EndSec + ReturnDelay);
            }
            else if (id <= 39651u)
            {
                _first = default;
                if (_second.OwnerEntityId == 0)
                    _second = Strike(id is 39648u or 39651u ? 39654u : 39655u, end);
            }
            else if (first)
            {
                _first = Strike(id, end, cast, caster.EntityId);
                if (_second.ActionId != 0)
                    _second = _second with { EndSec = end + ReturnDelay };
            }
            else
            {
                _first = default;
                _second = Strike(id, end, cast, caster.EntityId);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => Resolve(cast.ActionId);

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => Resolve(cast.ActionId);

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            // The outbound visual ends before the first hit.
            if (cast.ActionId is >= 39652u and <= 39655u)
                Reset();
        }

        private void Resolve(uint id)
        {
            if (id is 39652u or 39653u)
                _first = default;
            else if (id is 39654u or 39655u)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (world.NowSec > _first.EndSec + 0.5f)
                _first = default;
            if (world.NowSec > _second.EndSec + 0.5f)
                _second = default;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_first.ActionId != 0)
            {
                sink.SubmitHazard(Snapshot(in _first, world.NowSec));
                if (_second.ActionId != 0)
                    sink.SubmitFutureHazard(Snapshot(in _second, world.NowSec));
            }
            else if (_second.ActionId != 0)
                sink.SubmitHazard(Snapshot(in _second, world.NowSec));
        }

        private static HazardSpec Strike(uint id, float end, ActorCastInfo cast = default, ulong owner = 0)
        {
            var first = id is 39652u or 39653u;
            var x = id is 39653u or 39654u ? 112f : 88f;
            var origin = cast.HasLocation ? cast.LocationXZ : new Vector2(x, first ? 65f : 135f);
            var facing = cast.HasLocation ? cast.RotationRad : first ? 0f : MathF.PI;
            return HazardSpec.Rect(origin, facing, first ? 70f : 50f, 17f, end - 0.35f, end,
                id: id, ownerEntityId: owner, actionId: id);
        }

        private static HazardSpec Snapshot(in HazardSpec hit, float now) => hit with
        {
            StartSec = MathF.Max(now, hit.EndSec - 0.35f),
            EndSec = MathF.Max(hit.EndSec, now + 0.1f)
        };
    }
}
