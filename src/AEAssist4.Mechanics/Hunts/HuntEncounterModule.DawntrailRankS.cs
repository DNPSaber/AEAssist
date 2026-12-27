namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private sealed class SoullessStream(HuntEncounterModule module)
        : DawntrailSequence(module, 39507, 39508, 39509, 39510, 39800, 39513, 39802, 39514, 39801, 39803)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case >= 39507 and <= 39510:
                    var at = Begin(caster, cast, nowSec, 5);
                    Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, at, 40, QuarterTurn, cast.RotationRad);
                    if (cast.ActionId is 39508 or 39509)
                        Add(cast.ActionId == 39508 ? 39513u : 39800u, HazardShape.Circle, caster.PosXZ, at + 2.5f, 15);
                    else
                        Add(cast.ActionId == 39507 ? 39801u : 39514u, HazardShape.Donut, caster.PosXZ, at + 2.5f, 40, 6);
                    break;
                case 39800 or 39513 or 39802:
                    Observe(caster, cast, nowSec, 1, HazardShape.Circle, 15);
                    break;
                case 39514 or 39801 or 39803:
                    Observe(caster, cast, nowSec, 1, HazardShape.Donut, 40, 6);
                    break;
            }
        }
    }

    private sealed class BreathSequence(HuntEncounterModule module)
        : DawntrailSequence(module, 39003, 39004, 39005, 39009, 39010, 39011)
    {
        private readonly (uint Id, float Facing)[] _heads = new (uint, float)[6];
        private int _length;

        public override void Reset()
        {
            base.Reset();
            _length = 0;
        }

        public override void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
        {
            if (actor.DataId != 0x416D)
                return;
            if (yellId is 16904 or 16905)
            {
                Start(actor.EntityId);
                _length = 0;
            }
            if (yellId is < 16874 or > 16903 || _length == _heads.Length)
                return;
            var head = yellId switch
            {
                16874 or 16881 or 16882 or 16885 or 16888 or 16889 or 16896 or 16897 or 16900 or 16903 => 0,
                16875 or 16878 or 16879 or 16886 or 16887 or 16890 or 16893 or 16894 or 16901 or 16902 => -1,
                _ => 1
            };
            var id = head switch { 0 => 39009u, -1 => 39010u, _ => 39011u };
            _heads[_length++] = (id, actor.FacingRad + head * MathF.Tau / 3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is < 39003 or > 39005)
                return;
            var at = Begin(caster, cast, nowSec, 5);
            var first = _length > 0 && _heads[0].Id == cast.ActionId + 6 ? _heads[0].Facing : cast.RotationRad;
            Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, at, 40, MathF.PI / 3, first);
            for (var i = 1; i < _length; i++)
                Add(_heads[i].Id, HazardShape.Cone, caster.PosXZ, at + 2.3f * i, 40, MathF.PI / 3, _heads[i].Facing);
            _length = 0;
        }
    }

    private sealed class SapSpiller(HuntEncounterModule module) : DawntrailSequence(module, 37376, 37377, 37378, 37379,
        37397, 37370, 37371, 42172, 42173, 42174, 37394, 37395, 37396)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is < 37376 or > 37379)
                return;
            ReadOnlySpan<int> turns = cast.ActionId switch
            {
                37376 => [1, 3, 2], 37377 => [2, 1, 0], 37378 => [-1, 0, 2], _ => [1, 3, 0]
            };
            var at = Begin(caster, cast, nowSec, 3) + 14.6f;
            for (var i = 0; i < turns.Length; i++)
                Add(37397, HazardShape.Cone, caster.PosXZ, at + i * 2.2f, 40, MathF.PI / 3,
                    cast.RotationRad + turns[i] * QuarterTurn);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (caster.EntityId == SourceId && cast.ActionId is 37370 or 37371 or >= 42172 and <= 42174 or >= 37394 and <= 37396)
                Advance(nowSec);
        }
    }

    private sealed class Twinscorch(HuntEncounterModule module)
        : DawntrailSequence(module, 39289, 39290, 39291, 39292, 39601, 39602, 39528, 39529, 39557, 39558, 39293, 39294)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case >= 39289 and <= 39292 or 39601 or 39602:
                    var at = Begin(caster, cast, nowSec, cast.ActionId >= 39601 ? 4 : 5);
                    var left = cast.ActionId is 39289 or 39290 or 39601;
                    Add(left ? 39557u : 39558u, HazardShape.Cone, caster.PosXZ, at, 40, QuarterTurn, cast.RotationRad);
                    Add(left ? 39529u : 39528u, HazardShape.Cone, caster.PosXZ, at + 2.3f, 40, QuarterTurn, cast.RotationRad + MathF.PI);
                    if (cast.ActionId is 39289 or 39291)
                        Add(39294, HazardShape.Donut, caster.PosXZ, at + 4.5f, 40, 10);
                    if (cast.ActionId is 39290 or 39292)
                        Add(39293, HazardShape.Circle, caster.PosXZ, at + 4.5f, 15);
                    break;
                case 39528 or 39529:
                    Observe(caster, cast, nowSec, 1, HazardShape.Cone, 40, QuarterTurn);
                    break;
                case 39293:
                    Observe(caster, cast, nowSec, 1, HazardShape.Circle, 15);
                    break;
                case 39294:
                    Observe(caster, cast, nowSec, 1, HazardShape.Donut, 40, 10);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (caster.EntityId == SourceId && cast.ActionId is 39528 or 39529 or 39557 or 39558 or 39293 or 39294)
                Advance(nowSec);
        }
    }

    private sealed class WeatherChannel(HuntEncounterModule module)
        : DawntrailSequence(module, 38520, 38521, 38522, 38523, 38524, 38525, 38526, 38527, 38528, 38529, 38530, 38531,
            39125, 39126, 39127, 39128)
    {
        private readonly uint[] _forecast = new uint[3];

        public override void Reset()
        {
            base.Reset();
            Array.Clear(_forecast);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 38520 and <= 38523)
            {
                Begin(caster, cast, nowSec, 7);
                (_forecast[0], _forecast[1], _forecast[2]) = cast.ActionId switch
                {
                    38520 => (38525u, 38527u, 38531u),
                    38521 => (38527u, 38529u, 38525u),
                    38522 => (38531u, 38527u, 38529u),
                    _ => (38529u, 38525u, 38527u)
                };
            }
            else if (cast.ActionId is >= 39125 and <= 39128)
            {
                var (from, to) = cast.ActionId switch
                {
                    39125 => (38531u, 38525u), 39126 => (38525u, 38527u),
                    39127 => (38527u, 38529u), _ => (38529u, 38531u)
                };
                for (var i = 0; i < _forecast.Length; i++)
                    if (_forecast[i] == from)
                    {
                        _forecast[i] = to;
                        break;
                    }
            }
            else if (cast.ActionId is 38524 or 38526 or 38528 or 38530)
            {
                var at = Begin(caster, cast, nowSec, 5);
                _forecast[0] = cast.ActionId;
                for (var i = 0; i < _forecast.Length; i++)
                {
                    var action = _forecast[i];
                    var time = at + (i == 0 ? 0 : i * 3 + 0.1f);
                    switch (action)
                    {
                        case 38524 or 38525:
                            Add(action, HazardShape.Donut, caster.PosXZ, time, 40, 5);
                            break;
                        case 38526 or 38527:
                            Add(action, HazardShape.Circle, caster.PosXZ, time, 10);
                            break;
                        case 38528 or 38529:
                            Add(action, HazardShape.Rect, caster.PosXZ, time, 40, 20, cast.RotationRad);
                            break;
                        case 38530 or 38531:
                            Add(action, HazardShape.Cross, caster.PosXZ, time, 40, 2.5f, cast.RotationRad);
                            break;
                    }
                }
                Array.Clear(_forecast);
            }
        }
    }
}
