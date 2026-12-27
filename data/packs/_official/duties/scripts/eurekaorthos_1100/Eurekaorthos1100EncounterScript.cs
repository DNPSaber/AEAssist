using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos1100;

/// <summary>
/// Generated from BossModReborn CFC 898 for duty 'eurekaorthos_1100' (Territory 1100).
/// </summary>
public sealed class Eurekaorthos1100EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "eurekaorthos_1100";
    public const uint MapTerritoryId = 1100u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Eurekaorthos1100EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -300f), 19.5f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD20CloningNode.cs
        ActivatePersistentComponent(new FlameBreathComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 32547u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class FlameBreathComponent : EncounterComponent
    {
        private const uint AidFlameBreathVisual3 = 32552u;
        private const uint AidFlameBreath = 32864u;
        private const float ConeRadius = 50f;
        private const float ConeHalfAngleRad = 15f * MathF.PI / 180f;
        private const float IntercardinalDistance = 22.627417f;
        private const float CardinalDistance = 22f;
        private const float DegToRad = MathF.PI / 180f;
        private const int MaxEntries = 48;

        private static readonly Vector2 ArenaCenter = new(-300f, -300f);
        private static readonly Vector2 TopLeftSnap = new(-315f, -315f);
        private static readonly Vector2 TopLeftAdjusted = new(-315.5f, -315.5f);

        private struct Entry
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public FlameBreathComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlameBreathVisual3);
            sink.RegisterOwnedActionId(AidFlameBreath);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFlameBreathVisual3 || _count >= MaxEntries)
                return;

            var endSec = nowSec + 9.6f;
            Vector2 origin;
            if (Vector2.DistanceSquared(caster.PosXZ, ArenaCenter) > 625f)
            {
                origin = CalculatePosition(caster.PosXZ, caster.FacingRad);
            }
            else
            {
                origin = RoundPosition(caster.PosXZ);
            }

            _entries[_count++] = new Entry
            {
                HazardId = AidFlameBreath ^ (_nextSeq++ * 2654435761u),
                OriginXZ = origin,
                FacingRad = caster.FacingRad,
                StartSec = nowSec,
                EndSec = endSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count > 0 && cast.ActionId == AidFlameBreath)
                RemoveAt(0);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 1.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var minEndSec = float.MaxValue;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].EndSec >= world.NowSec - 0.1f && _entries[i].EndSec < minEndSec)
                    minEndSec = _entries[i].EndSec;
            }
            if (minEndSec == float.MaxValue)
                return;
            var deadline = minEndSec + 1f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.EndSec < world.NowSec - 0.1f || e.EndSec >= deadline)
                    continue;
                sink.SubmitHazard(HazardSpec.Cone(e.OriginXZ, e.FacingRad, ConeRadius, ConeHalfAngleRad, e.StartSec, e.EndSec, id: e.HazardId, actionId: AidFlameBreath));
            }
        }

        private static Vector2 CalculatePosition(Vector2 casterPos, float facingRad)
        {
            var isIntercardinal = IsIntercardinal(facingRad);
            var dist = isIntercardinal ? IntercardinalDistance : CardinalDistance;
            var pos = RoundPosition(casterPos + (dist * MechanicsMath.DirectionFromFacing(facingRad)));
            return pos == TopLeftSnap ? TopLeftAdjusted : pos;
        }

        private static bool IsIntercardinal(float facingRad)
        {
            for (var i = 0; i < 4; i++)
            {
                var target = (45f + (90f * i)) * DegToRad;
                if (MathF.Abs(MechanicsMath.AngleDelta(facingRad, target)) <= DegToRad)
                    return true;
            }
            return false;
        }

        private static Vector2 RoundPosition(Vector2 p) =>
            new(MathF.Round(p.X * 2f) * 0.5f, MathF.Round(p.Y * 2f) * 0.5f);

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }
}
