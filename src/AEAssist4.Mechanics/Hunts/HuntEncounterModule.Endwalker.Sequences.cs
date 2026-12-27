namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private sealed class Slammer(HuntEncounterModule module) : EndwalkerForecast(module,
        27493, 27494, 27495, 27496, 27497, 27498, 27521, 27522, 27499, 27500)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 27495 or 27496 or 27499 or 27500)
            {
                if (Count != 0)
                    Resync(in caster, in cast, nowSec, 1);
                else
                    Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, Begin(in caster, in cast, nowSec, 1), 30, MathF.PI / 2, cast.RotationRad);
                return;
            }
            if (cast.ActionId is not (27493 or 27494 or 27497 or 27498 or 27521 or 27522))
                return;
            var pair = cast.ActionId is 27493 or 27494;
            var at = Begin(in caster, in cast, nowSec, pair ? 5 : 9);
            var step = pair ? MathF.PI : cast.ActionId is 27497 or 27498 ? MathF.PI / 2 : -MathF.PI / 2;
            var left = cast.ActionId is 27493 or 27497 or 27521;
            for (var i = 0; i < (pair ? 2 : 8); i++)
            {
                var nextLeft = left == (i % 2 == 0);
                var id = i == 0 ? cast.ActionId : pair ? (nextLeft ? 27495u : 27496u) : (nextLeft ? 27499u : 27500u);
                Add(id, HazardShape.Cone, caster.PosXZ, at + i * 3.6f, 30, MathF.PI / 2, cast.RotationRad + i * step);
            }
        }
    }

    private sealed class MagitekCompressor(HuntEncounterModule module) : EndwalkerForecast(module, 27470, 27471, 27472, 27473, 27474)
    {
        private float _step;

        public override void Reset()
        {
            base.Reset();
            _step = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 27470 or 27471)
                _step = cast.ActionId == 27470 ? -MathF.PI / 6 : MathF.PI / 6;
            else
                base.OnEventCast(in caster, in cast, nowSec);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 27473 or 27474)
            {
                var duration = cast.ActionId == 27473 ? 2f : 0.5f;
                if (Count != 0)
                    Resync(in caster, in cast, nowSec, duration);
                else
                    Add(cast.ActionId, HazardShape.Cross, caster.PosXZ, Begin(in caster, in cast, nowSec, duration), 50, 3.5f, cast.RotationRad);
                return;
            }
            if (cast.ActionId != 27472)
                return;
            var at = Begin(in caster, in cast, nowSec, 6);
            for (var i = 0; i < (_step == 0 ? 1 : 10); i++)
            {
                var id = i switch { 0 => 27472u, 5 => 27473u, _ => 27474u };
                Add(id, HazardShape.Cross, caster.PosXZ, at, 50, 3.5f, cast.RotationRad + Math.Min(i, 10 - i) * _step);
                at += i == 4 ? 3.6f : 2.1f;
            }
            _step = 0;
        }
    }

    private sealed class QuintupleSneeze(HuntEncounterModule module) : EndwalkerForecast(module, 27307, 27308, 27692, 27309, 27310, 27693)
    {
        private readonly float[] _relative = new float[5];
        private int _length;
        private float _first;

        public override void Reset()
        {
            base.Reset();
            _length = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 27307:
                    Begin(in caster, in cast, nowSec, 4);
                    _length = 1;
                    _first = cast.RotationRad;
                    break;
                case 27308 or 27692:
                    if (_length is > 0 and < 5)
                        _relative[_length++] = cast.RotationRad - _first;
                    break;
                case 27309:
                    var at = Begin(in caster, in cast, nowSec, 5);
                    for (var i = 0; i < Math.Max(1, _length); i++)
                        Add(i == 0 ? 27309u : i % 2 == 1 ? 27310u : 27693u, HazardShape.Cone, caster.PosXZ, at + 2.2f * i,
                            40, MathF.PI / 3, cast.RotationRad + _relative[i]);
                    _length = 0;
                    break;
                case 27310 or 27693:
                    if (Count != 0)
                        Resync(in caster, in cast, nowSec, 0.5f);
                    else
                        Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, Begin(in caster, in cast, nowSec, 0.5f), 40, MathF.PI / 3, cast.RotationRad);
                    break;
            }
        }
    }

    private sealed class EmptyRefrain(HuntEncounterModule module) : EndwalkerForecast(module, 27331, 27332, 27335, 27337)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (27331 or 27332 or 27335 or 27337))
                return;
            var first = cast.ActionId is 27331 or 27332;
            var circle = cast.ActionId is 27331 or 27335;
            var at = Begin(in caster, in cast, nowSec, first ? (circle ? 12 : 13.5f) : 1);
            Add(cast.ActionId, circle ? HazardShape.Circle : HazardShape.Donut, caster.PosXZ, at, circle ? 10 : 40, circle ? 0 : 6);
            if (first)
                Add(circle ? 27337u : 27335u, circle ? HazardShape.Donut : HazardShape.Circle, caster.PosXZ,
                    at + 1f, circle ? 40 : 10, circle ? 6 : 0);
        }
    }

    private sealed class SphatikaStance(HuntEncounterModule module) : EndwalkerForecast(module,
        27620, 27621, 27622, 27623, 27624, 27625, 27626, 27627, 27628, 27629, 27630, 27631, 27632, 27633, 27714, 27715)
    {
        private int _bearings;

        public override void Reset()
        {
            base.Reset();
            _bearings = 0;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId == 0x3670 && status.StatusId is >= 2835 and <= 2838)
                _bearings |= 1 << (int)(status.StatusId - 2835);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId == 0x3670 && status.StatusId is >= 2835 and <= 2838)
                _bearings &= ~(1 << (int)(status.StatusId - 2835));
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 27624 or 27625)
            {
                var at = Begin(in caster, in cast, nowSec, 5);
                var inverted = cast.ActionId == 27625;
                for (var i = 0; i < 4; i++)
                {
                    if ((_bearings & (1 << i)) == 0)
                        continue;
                    var offset = i switch { 1 => MathF.PI, 2 => MathF.PI / 2, 3 => -MathF.PI / 2, _ => 0f };
                    var direction = cast.RotationRad + offset + (inverted ? MathF.PI : 0);
                    // These are one-second follow-up casts. Resync each forecast on the actual cast.
                    Add((inverted ? 27630u : 27626u) + (uint)i, HazardShape.Cone, caster.PosXZ, ++at, 40, MathF.PI / 2, direction);
                    Add(inverted ? 27714u : 27715u, HazardShape.Cone, caster.PosXZ, ++at, 40, MathF.PI / 2, direction + MathF.PI);
                }
            }
            else if (cast.ActionId is >= 27626 and <= 27633 or 27714 or 27715)
            {
                if (Count > 0)
                    Resync(in caster, in cast, nowSec, 1);
                else
                    Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, Begin(in caster, in cast, nowSec, 1), 40, MathF.PI / 2, cast.RotationRad);
            }
        }
    }

    private sealed class ChitinousTrace(HuntEncounterModule module) : EncounterComponent(module)
    {
        private readonly bool[] _isDonut = new bool[16];
        private int _count;
        private bool _reversed;
        private uint _action;
        private ulong _owner;
        private float _end;
        private float _resolvedAt;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (uint id = 26874; id <= 26881; ++id)
                sink.RegisterOwnedActionId(id);
            sink.RegisterOwnedActionId(26915);
            sink.RegisterOwnedActionId(26916);
            sink.RegisterOwnedActionId(26167);
            sink.RegisterOwnedActionId(26168);
        }

        public override void Reset()
        {
            _count = 0;
            _action = 0;
            _owner = 0;
            _resolvedAt = -1f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 26874 or 26875)
                Reset();
            if (cast.ActionId is 26876 or 26877)
            {
                _owner = caster.EntityId;
                if (_count < _isDonut.Length)
                    _isDonut[_count++] = cast.ActionId == 26877;
            }
            if (cast.ActionId is not (26878 or 26879 or 26915 or 26916))
                return;
            _owner = caster.EntityId;
            _reversed = cast.ActionId is 26915 or 26916;
            if (_reversed)
                Array.Reverse(_isDonut, 0, _count);
            _action = cast.ActionId;
            _end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (caster.EntityId != _owner || cast.ActionId != _action || nowSec - _resolvedAt < 0.15f)
                return;
            _resolvedAt = nowSec;
            if (_count <= 1)
            {
                Reset();
                return;
            }
            Array.Copy(_isDonut, 1, _isDonut, 0, --_count);
            _action = (_reversed ? 26167u : 26880u) + (_isDonut[0] ? 1u : 0u);
            _end = nowSec + 6f;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (caster.EntityId == _owner && cast.ActionId == _action && nowSec < _end - 0.15f)
                Reset();
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.EntityId == _owner)
                Reset();
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => OnActorDestroyed(in actor, nowSec);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_action == 0 || !world.TryFindActor(_owner, out var boss))
                return;
            if (world.NowSec > _end + 0.25f)
            {
                Reset();
                return;
            }
            // Instant repeats have no cast time. Keep the current shape until the matching hit.
            var start = _action is 26878 or 26879 or 26915 or 26916 ? MathF.Max(world.NowSec, _end - 0.35f) : world.NowSec;
            var end = MathF.Max(world.NowSec, _end);
            sink.SubmitHazard(_action is 26879 or 26916 or 26168 or 26881
                ? HazardSpec.Donut(boss.PosXZ, 8, 40, start, end, id: _action, actionId: _action)
                : HazardSpec.Circle(boss.PosXZ, 8, start, end, id: _action, actionId: _action));
        }
    }
}
