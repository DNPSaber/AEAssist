using System.Numerics;

namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    // A forecast is queued separately from the current hit so opposing waves never block the entire arena.
    private abstract class HuntSequence(HuntEncounterModule module, params uint[] actions) : EncounterComponent(module)
    {
        private readonly HazardSpec[] _queue = new HazardSpec[10];
        private int _first;
        private uint _trigger;
        private float _triggerEnd;
        protected ulong SourceId { get; private set; }
        protected int Count { get; private set; }
        protected ref HazardSpec Wave(int index) => ref _queue[(_first + index) % _queue.Length];

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            foreach (var action in actions)
                sink.RegisterOwnedActionId(action);
        }

        public override void Reset() => Start(0);

        protected void Start(ulong sourceId)
        {
            SourceId = sourceId;
            _first = 0;
            Count = 0;
            _trigger = 0;
            _triggerEnd = 0f;
        }

        protected float Begin(in EncounterActor actor, in ActorCastInfo cast, float nowSec, float duration)
        {
            Start(actor.EntityId);
            _trigger = cast.ActionId;
            _triggerEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + duration;
            return _triggerEnd;
        }

        protected void Add(uint actionId, HazardShape shape, Vector2 origin, float at, float param1,
            float param2 = 0f, float facing = 0f)
        {
            if (Count >= _queue.Length)
                return;
            Wave(Count) = new HazardSpec
            {
                Id = actionId ^ ((uint)(Count + 1) << 24),
                ActionId = actionId,
                Shape = shape,
                OriginXZ = origin,
                FacingRad = MechanicsMath.NormalizeSignedAngle(facing),
                Param1 = param1,
                Param2 = param2,
                Certainty = HazardCertainty.DeterministicStatic,
                TargetPartyMask = PartyBitMask.All8,
                StartSec = at - 0.35f,
                EndSec = at,
                DangerWeight = 1f
            };
            Count++;
        }

        protected void Resync(in EncounterActor actor, in ActorCastInfo cast, float nowSec, float duration)
        {
            if (Count == 0 || SourceId != actor.EntityId)
                return;
            ref var current = ref Wave(0);
            var at = cast.EndSec > nowSec ? cast.EndSec : nowSec + duration;
            Shift(at - current.EndSec);
            current = current with
            {
                ActionId = cast.ActionId, OriginXZ = actor.PosXZ, FacingRad = cast.RotationRad
            };
            _trigger = cast.ActionId;
            _triggerEnd = at;
        }

        private void Shift(float delta)
        {
            for (var i = 0; i < Count; ++i)
            {
                ref var wave = ref Wave(i);
                wave = wave with { StartSec = wave.StartSec + delta, EndSec = wave.EndSec + delta };
            }
        }

        protected void Advance(float nowSec)
        {
            // A multi-target hit can produce several effects followed by a cast-finish event.
            if (Count == 0 || nowSec < Wave(0).EndSec - 0.85f)
                return;
            var skew = nowSec - Wave(0).EndSec;
            Pop();
            if (Count > 0 && MathF.Abs(skew) <= 0.85f)
                Shift(skew);
        }

        private void Pop()
        {
            _first = (_first + 1) % _queue.Length;
            Count--;
            _trigger = 0;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (caster.EntityId == SourceId && cast.ActionId == _trigger && nowSec < _triggerEnd - 0.15f)
                Reset();
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (actor.EntityId == SourceId)
                Reset();
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => OnActorDeath(actor, nowSec);

        public override void Update(in EncounterWorldView world)
        {
            while (Count > 0 && world.NowSec > Wave(0).EndSec + 0.25f)
                Pop();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < Math.Min(3, Count); ++i)
            {
                ref readonly var wave = ref Wave(i);
                var hazard = wave with
                {
                    StartSec = MathF.Max(world.NowSec, wave.EndSec - 0.35f),
                    EndSec = MathF.Max(world.NowSec, wave.EndSec)
                };
                if (i == 0)
                    sink.SubmitHazard(in hazard);
                else
                    sink.SubmitFutureHazard(in hazard);
            }
        }
    }
}
