namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private sealed class Wingblade(HuntEncounterModule module)
        : DawntrailSequence(module, 37164, 37165, 37166, 37167, 37170, 37171, 37172)
    {
        private readonly bool[] _left = new bool[3];
        private int _length;

        public override void Reset()
        {
            base.Reset();
            _length = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 37164 and <= 37167)
            {
                if (cast.ActionId <= 37165)
                    _length = 0;
                if (_length < _left.Length)
                    _left[_length++] = (cast.ActionId & 1) != 0;
                var end = Begin(caster, cast, nowSec, 3);
                Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, end, 25, QuarterTurn, cast.RotationRad);
            }
            else if (cast.ActionId == 37170)
            {
                var at = Begin(caster, cast, nowSec, 5) + 0.4f;
                for (var i = 0; i < _length; i++)
                    Add(_left[i] ? 37172u : 37171u, HazardShape.Cone, caster.PosXZ, at + i * 2, 25, QuarterTurn,
                        cast.RotationRad + (_left[i] ? QuarterTurn : -QuarterTurn));
                _length = 0;
            }
        }
    }

    private sealed class CodeExecution(HuntEncounterModule module)
        : DawntrailSequence(module, 38454, 38455, 38456, 38457, 38458, 38459, 38460, 38461, 38462, 38463)
    {
        private readonly uint[] _code = new uint[3];
        private int _length;

        public override void Reset()
        {
            base.Reset();
            _length = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 38454 and <= 38456)
            {
                Begin(caster, cast, nowSec, 2);
                if (_length == _code.Length)
                    _length = 0;
                _code[_length++] = cast.ActionId + 7;
                return;
            }
            if (cast.ActionId is < 38457 or > 38460)
                return;
            var at = Begin(caster, cast, nowSec, 5);
            var reverse = cast.ActionId >= 38459;
            for (var i = 0; i < Math.Max(1, _length); i++)
            {
                var id = i == 0 ? cast.ActionId : _code[reverse ? _length - 1 - i : i];
                var time = at + i * 2.6f;
                switch (id)
                {
                    case 38457 or 38459 or 38461:
                        Add(id, HazardShape.Circle, caster.PosXZ, time, 10);
                        break;
                    case 38458 or 38462:
                        Add(id, HazardShape.Donut, caster.PosXZ, time, 40, 10);
                        break;
                    default:
                        Add(id, HazardShape.Cross, caster.PosXZ, time, 40, 5, cast.RotationRad + QuarterTurn / 2);
                        break;
                }
            }
            _length = 0;
        }
    }

    private sealed class DoReMisery(HuntEncounterModule module)
        : DawntrailSequence(module, 39758, 39751, 39749, 39750, 39752, 39753)
    {
        private string _song = "";

        public override void Reset()
        {
            base.Reset();
            _song = "";
        }

        public override void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
        {
            if (actor.DataId != 0x457F)
                return;
            _song = yellId switch
            {
                17815 => "c", 17719 => "cd", 17720 => "dcf", 17721 => "cdf", 17722 => "fdc",
                17723 => "dfc", 17724 => "fcd", 17725 => "cfd", 17734 => "cfc", 17793 => "ddc", _ => _song
            };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 39758 or 39751 or 39749:
                    var duration = cast.ActionId switch { 39758 => 5, 39751 => 6.2f, _ => 7.5f };
                    var at = Begin(caster, cast, nowSec, duration) + 1.2f;
                    foreach (var note in _song)
                    {
                        if (note == 'c')
                            Add(39750, HazardShape.Circle, caster.PosXZ, at, 12);
                        else if (note == 'd')
                            Add(39752, HazardShape.Donut, caster.PosXZ, at, 40, 10);
                        else
                            Add(39753, HazardShape.Cone, caster.PosXZ, at, 40, 1.5f * QuarterTurn, cast.RotationRad);
                        at += 3.2f;
                    }
                    _song = "";
                    break;
                case 39750:
                    Observe(caster, cast, nowSec, 1, HazardShape.Circle, 12);
                    break;
                case 39752:
                    Observe(caster, cast, nowSec, 1, HazardShape.Donut, 40, 10);
                    break;
                case 39753:
                    Observe(caster, cast, nowSec, 1, HazardShape.Cone, 40, QuarterTurn * 1.5f);
                    break;
            }
        }
    }

    private sealed class WhirlingOmen(HuntEncounterModule module) : DawntrailSequence(module,
        38626, 38627, 38628, 38629, 38630, 38631, 38632, 38633, 38634, 38635, 38636, 38637, 38638, 38639, 38640, 38641)
    {
        private string _turns = "";
        private int _next;

        public override void Reset()
        {
            base.Reset();
            _turns = "";
            _next = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 38626 and <= 38631)
            {
                Begin(caster, cast, nowSec, 5);
                _turns = cast.ActionId switch
                {
                    38626 => "L", 38627 => "R", 38628 => "LR", 38629 => "LL", 38630 => "RL", _ => "RR"
                };
                _next = 0;
            }
            else if (cast.ActionId is >= 38632 and <= 38635 && _next < _turns.Length)
            {
                var at = Begin(caster, cast, nowSec, 5);
                var left = _turns[_next++] == 'L';
                var turn = left ? QuarterTurn : -QuarterTurn;
                var front = left ? 38638u : 38640u;
                var back = left ? 38641u : 38639u;
                var (id, offset) = cast.ActionId switch
                {
                    38632 => (38636u, 0f), 38633 => (38637u, MathF.PI),
                    38634 => (front, turn), _ => (back, turn + MathF.PI)
                };
                var reverse = cast.ActionId is 38632 or 38634;
                const float halfAngle = MathF.PI * 75 / 180;
                Add(id, HazardShape.Cone, caster.PosXZ, at + 1.4f, 40, halfAngle, cast.RotationRad + offset);
                Add(reverse ? back : front, HazardShape.Cone, caster.PosXZ, at + 3.8f, 40, halfAngle,
                    cast.RotationRad + turn + (reverse ? MathF.PI : 0f));
            }
            else if (cast.ActionId is >= 38636 and <= 38641)
                Observe(caster, cast, nowSec, 0.8f, HazardShape.Cone, 40, MathF.PI * 75 / 180);
        }
    }
}
