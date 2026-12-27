namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private abstract class DawntrailSequence(HuntEncounterModule module, params uint[] actions) : HuntSequence(module, actions)
    {
        protected const float QuarterTurn = MathF.PI / 2;

        protected void Observe(in EncounterActor caster, in ActorCastInfo cast, float nowSec, float duration,
            HazardShape shape, float size, float width = 0f)
        {
            if (Count == 0 || SourceId != caster.EntityId || Wave(0).Shape != shape)
            {
                var end = Begin(caster, cast, nowSec, duration);
                Add(cast.ActionId, shape, caster.PosXZ, end, size, width, cast.RotationRad);
            }
            else
                Resync(caster, cast, nowSec, duration);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (Count > 0 && caster.EntityId == SourceId && Wave(0).ActionId == cast.ActionId)
                Advance(nowSec);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnEventCast(caster, cast, nowSec);
    }

    private sealed class Spinshock(HuntEncounterModule module)
        : DawntrailSequence(module, 39095, 39096, 39097, 39098, 39099, 39100, 39101, 39102, 39103)
    {
        private int _spins;
        private uint _cross;

        public override void Reset()
        {
            base.Reset();
            _spins = 0;
            _cross = 0;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId != 0x416E)
                return;
            if (status.StatusId == 3979 && _spins == 0)
                _spins = Math.Min((int)status.ExtraParam, 6);
            else if (status.StatusId is 3977 or 3978)
                _cross = status.StatusId == 3977 ? 39102u : 39103u;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case >= 39095 and <= 39098:
                    Begin(caster, cast, nowSec, 2);
                    _spins = (int)cast.ActionId - 39092;
                    break;
                case 39099 or 39100:
                    var at = Begin(caster, cast, nowSec, 5);
                    var turn = cast.ActionId == 39100 ? QuarterTurn : -QuarterTurn;
                    for (var i = 0; i < Math.Max(1, _spins); i++)
                        Add(i == 0 ? cast.ActionId : 39101, HazardShape.Cone, caster.PosXZ,
                            at + i * 2.7f, 50, QuarterTurn / 2, cast.RotationRad + i * turn);
                    if (_cross != 0 && _spins > 0)
                        Add(_cross, HazardShape.Cross, caster.PosXZ, at + 6.5f + 2 * _spins, 50, 5,
                            cast.RotationRad + (_cross == 39103 ? QuarterTurn / 2 : 0f));
                    _spins = 0;
                    _cross = 0;
                    break;
                case 39101:
                    Observe(caster, cast, nowSec, 0.7f, HazardShape.Cone, 50, QuarterTurn / 2);
                    break;
                case 39102 or 39103:
                    Observe(caster, cast, nowSec, 1.7f, HazardShape.Cross, 50, 5);
                    break;
            }
        }
    }

    private sealed class WordOfTheWood(HuntEncounterModule module) : DawntrailSequence(module,
        39493, 39494, 39495, 39496, 39785, 39786, 39787, 39788, 42164, 42165, 42166, 42167, 42168, 42169, 42170, 42171)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is < 39493 or > 39495)
                return;
            ReadOnlySpan<int> turns = cast.ActionId switch
            {
                39493 => [0, -1, 0, 2],
                39494 => [1, 1, 3, 2],
                _ => [2, 3, 2, 2]
            };
            var first = cast.ActionId switch { 39493 => 39785u, 39494 => 42164u, _ => 42168u };
            var at = Begin(caster, cast, nowSec, 3) + 9.3f;
            for (var i = 0; i < turns.Length; i++)
                Add(first + (uint)i, HazardShape.Cone, caster.PosXZ, at + i * 2, 30, QuarterTurn,
                    cast.RotationRad + turns[i] * QuarterTurn);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (SourceId == caster.EntityId && cast.ActionId is >= 39785 and <= 39788 or >= 42164 and <= 42171)
                Advance(nowSec);
        }
    }

    private sealed class MarchingSamba(HuntEncounterModule module) : DawntrailSequence(module, 39863, 39864, 39797, 39755, 39756)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 39797:
                    var at = Begin(caster, cast, nowSec, 5);
                    Add(39755, HazardShape.Circle, caster.PosXZ, at + 1.7f, 12);
                    Add(39756, HazardShape.Cone, caster.PosXZ, at + 5.7f, 40, QuarterTurn, cast.RotationRad);
                    break;
                case 39863 or 39755:
                    Observe(caster, cast, nowSec, cast.ActionId == 39863 ? 4 : 1.5f, HazardShape.Circle, 12);
                    break;
                case 39864 or 39756:
                    Observe(caster, cast, nowSec, cast.ActionId == 39864 ? 4 : 1, HazardShape.Cone, 40, QuarterTurn);
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            base.Emit(world, sink);
            if (Count == 0)
                return;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor, TargetXZ = Wave(0).OriginXZ, DeadbandYalms = 14,
                Weight = 2, StartSec = world.NowSec, EndSec = Wave(0).EndSec
            });
        }
    }
}
