using System.Numerics;

namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private abstract class MarkWaves(HuntEncounterModule module, params uint[] actions) : HuntSequence(module, actions)
    {
        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (Count > 0 && caster.EntityId == SourceId && cast.ActionId == Wave(0).ActionId)
                Advance(nowSec);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnEventCast(caster, cast, nowSec);
    }

    private sealed class OppositeCleave(HuntEncounterModule module, uint left, uint right, uint afterLeft,
        uint afterRight, float length, float delay) : MarkWaves(module, left, right, afterLeft, afterRight)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != left && cast.ActionId != right) return;
            var end = Begin(caster, cast, nowSec, 5);
            Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, end, length, MathF.PI / 2, cast.RotationRad);
            Add(cast.ActionId == left ? afterLeft : afterRight, HazardShape.Cone, caster.PosXZ, end + delay,
                length, MathF.PI / 2, cast.RotationRad + MathF.PI);
        }
    }

    private sealed class Windburst(HuntEncounterModule module) : MarkWaves(module, 17495, 17497, 17498, 18042)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (17495 or 17497 or 17498)) return;
            var end = Begin(caster, cast, nowSec, 4);
            var pos = caster.PosXZ;
            var facing = cast.RotationRad;
            switch (cast.ActionId)
            {
                case 17495: Add(17495, HazardShape.Rect, pos, end, 15, 5, facing); break;
                case 17497:
                    Add(17497, HazardShape.Circle, cast.HasLocation ? cast.LocationXZ : pos, end, 6);
                    facing = caster.FacingRad;
                    break;
                case 17498: Add(17498, HazardShape.Donut, pos, end, 20, 10); break;
            }
            Add(18042, HazardShape.Rect, pos, end + 3.1f, 40, 5, facing);
            Wave(1) = Wave(1) with { Param3 = 40 };
        }

        public override void Update(in EncounterWorldView world)
        {
            base.Update(world);
            if (Count > 0 && Wave(0).ActionId == 18042 && world.TryFindActor(SourceId, out var source))
                Wave(0) = Wave(0) with { OriginXZ = source.PosXZ, FacingRad = source.FacingRad };
        }
    }

    private sealed class GoblinSlash(HuntEncounterModule module) : MarkWaves(module, 17489)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 17492 || !cast.HasLocation || Vector2.DistanceSquared(caster.PosXZ, cast.LocationXZ) > 0.04f)
                return;
            var end = Begin(caster, cast, nowSec, 3);
            Add(17489, HazardShape.Circle, cast.LocationXZ, end + 2.6f, 8);
        }
    }

    private sealed class DelayedStrike(HuntEncounterModule module, uint trigger, uint resolve, float radius, float delay,
        float castSeconds, (float Inner, float Outer)? openingDonut = null)
        : MarkWaves(module, trigger, resolve)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != trigger) return;
            var end = Begin(caster, cast, nowSec, castSeconds);
            if (openingDonut is { } ring)
                Add(trigger, HazardShape.Donut, caster.PosXZ, end, ring.Outer, ring.Inner);
            Add(resolve, HazardShape.Circle, caster.PosXZ, end + delay, radius);
        }
    }

    private sealed class SugaarSwipes(HuntEncounterModule module) : MarkWaves(module, 18100, 18101, 18098, 18099)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 18098 or 18099)
            {
                Resync(caster, cast, nowSec, 0.5f);
                if (Count == 0)
                    Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, Begin(caster, cast, nowSec, 0.5f),
                        cast.ActionId == 18098 ? 13 : 18, MathF.PI / 3, cast.RotationRad);
                return;
            }
            if (cast.ActionId is not (18100 or 18101)) return;
            var end = Begin(caster, cast, nowSec, 5);
            var tail = cast.ActionId == 18101;
            for (var i = 0; i < 3; ++i)
                Add(tail ? 18099u : 18098u, HazardShape.Cone, caster.PosXZ, end + 1.1f + 2.7f * i,
                    tail ? 18 : 13, MathF.PI / 3, cast.RotationRad + (tail ? MathF.PI : 0) + i * (tail ? -1 : 1) * MathF.Tau / 3);
        }
    }

    private sealed class TartareanDualcast(HuntEncounterModule module) : MarkWaves(module, 18077, 17843, 17999, 18074, 18075)
    {
        private float _armedUntil;

        public override void Reset()
        {
            base.Reset();
            _armedUntil = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 18077)
            {
                Begin(caster, cast, nowSec, 3);
                _armedUntil = nowSec + 20;
                return;
            }
            if (cast.ActionId is not (17843 or 17999)) return;
            var dual = _armedUntil > nowSec && SourceId == caster.EntityId;
            _armedUntil = 0;
            var end = Begin(caster, cast, nowSec, 5);
            var center = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            if (cast.ActionId == 17843)
            {
                Add(17843, HazardShape.Circle, center, end, 20);
                if (dual) Add(18074, HazardShape.Donut, center, end + 5.1f, 40, 8);
            }
            else
            {
                Add(17999, HazardShape.Donut, center, end, 40, 8);
                if (dual) Add(18075, HazardShape.Circle, center, end + 5.1f, 20);
            }
        }
    }

    private sealed class ScorpionSting(HuntEncounterModule module) : MarkWaves(module, 16961)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (16962 or 16963)) return;
            var end = Begin(caster, cast, nowSec, 4);
            Add(16961, HazardShape.Cone, caster.PosXZ, end + 2.3f, 18, MathF.PI / 4, cast.RotationRad + MathF.PI);
        }

        public override void Update(in EncounterWorldView world)
        {
            base.Update(world);
            if (Count > 0 && world.TryFindActor(SourceId, out var source))
                Wave(0) = Wave(0) with { OriginXZ = source.PosXZ, FacingRad = source.FacingRad + MathF.PI };
        }
    }

    private sealed class BlizzardChain(HuntEncounterModule module) : MarkWaves(module, 17628, 17629, 18080)
    {
        private float _firstAngle;
        private float _secondAt;

        public override void Reset()
        {
            base.Reset();
            _secondAt = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 17628)
            {
                var end = Begin(caster, cast, nowSec, 5);
                _firstAngle = cast.RotationRad;
                _secondAt = end + 1.3f;
                Add(17628, HazardShape.Cone, caster.PosXZ, end, 40, MathF.PI / 8, _firstAngle);
                return;
            }

            if (cast.ActionId is not (17629 or 18080)) return;
            if (_secondAt > 0 && nowSec <= _secondAt + 0.5f && SourceId == caster.EntityId)
            {
                var end = Begin(caster, cast, nowSec, 0.5f);
                var step = MathF.CopySign(MathF.PI / 4, MechanicsMath.NormalizeSignedAngle(cast.RotationRad - _firstAngle));
                for (var i = 0; i < 7; ++i)
                    Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, end + i * 1.3f, 40, MathF.PI / 8, cast.RotationRad + i * step);
            }
            else if (Count > 0)
                Resync(caster, cast, nowSec, 0.5f);
            else
            {
                var end = Begin(caster, cast, nowSec, 0.5f);
                Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, end, 40, MathF.PI / 8, cast.RotationRad);
            }
            _secondAt = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            base.Emit(world, sink);
            if (_secondAt <= world.NowSec || !world.TryFindActor(SourceId, out var actor)) return;
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var wave = HazardSpec.Cone(actor.PosXZ, _firstAngle + sign * MathF.PI / 4, 40, MathF.PI / 8,
                    _secondAt - 0.35f, _secondAt, id: sign < 0 ? 17629u : 18080u, actionId: sign < 0 ? 17629u : 18080u);
                sink.SubmitFutureHazard(in wave);
            }
        }
    }

    private sealed class HeavenlyCyclone(HuntEncounterModule module) : MarkWaves(module, 18078, 18079, 18126, 18127, 18128)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            base.RegisterOwnedIds(sink);
            sink.RegisterOwnedHeadmarkerId(167);
            sink.RegisterOwnedHeadmarkerId(168);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 18078 or 18079)
            {
                var end = Begin(caster, cast, nowSec, 0.5f) + 5.2f;
                var step = cast.ActionId == 18078 ? -MathF.PI / 2 : MathF.PI / 2;
                for (var i = 0; i < 6; ++i)
                    Add(i == 0 ? 18126u : (cast.ActionId == 18078 ? 18127u : 18128u),
                        HazardShape.Cone, caster.PosXZ, end + i * 1.7f, 28, MathF.PI / 2, cast.RotationRad + i * step);
            }
            else if (cast.ActionId is 18126 or 18127 or 18128)
            {
                if (Count > 0)
                    Resync(caster, cast, nowSec, cast.ActionId == 18126 ? 5 : 0.5f);
                else
                {
                    var end = Begin(caster, cast, nowSec, cast.ActionId == 18126 ? 5 : 0.5f);
                    Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, end, 28, MathF.PI / 2, cast.RotationRad);
                }
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is not (167 or 168) || actor.EntityId != SourceId || Count != 6) return;
            for (var i = 1; i < Count; ++i)
                Wave(i) = Wave(i) with { FacingRad = Wave(0).FacingRad + i * (iconId == 167 ? -MathF.PI / 2 : MathF.PI / 2) };
        }
    }
}
