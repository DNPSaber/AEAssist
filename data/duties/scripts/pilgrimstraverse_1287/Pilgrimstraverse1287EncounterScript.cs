using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Pilgrimstraverse1287;

/// <summary>
/// Generated from BossModReborn CFC 1038 for duty 'pilgrimstraverse_1287' (Territory 1287).
/// </summary>
public sealed class Pilgrimstraverse1287EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "pilgrimstraverse_1287";
    public const uint MapTerritoryId = 1287u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Pilgrimstraverse1287EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -300f), 10.002f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/DeepDungeon/PilgrimsTraverse/DD70ForgivenZeal.cs
        // Arena is a 72-gon circle approximation of radius 10.0015 centered at (-300, -300).
        var brutalHalo = ActivatePersistentComponent(new BrutalHaloComponent(this));
        ActivatePersistentComponent(new OctupleSwipeComponent(this));
        ActivatePersistentComponent(new DisorientingGroanComponent(this, brutalHalo));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43419u, HazardShape.DonutSector, 10f, 5f, MathF.PI * 0.25f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43420u, HazardShape.DonutSector, 10f, 5f, MathF.PI * 0.25f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43421u, HazardShape.DonutSector, 10f, 5f, MathF.PI * 0.25f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43422u, HazardShape.DonutSector, 10f, 5f, MathF.PI * 0.25f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43424u, HazardShape.DonutSector, 10f, 5f, MathF.PI * 0.25f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43425u, HazardShape.DonutSector, 10f, 5f, MathF.PI * 0.25f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43426u, HazardShape.DonutSector, 10f, 5f, MathF.PI * 0.25f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43427u, HazardShape.DonutSector, 10f, 5f, MathF.PI * 0.25f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43412u, HazardShape.Rect, 5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43413u, HazardShape.Rect, 5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43414u, HazardShape.Rect, 5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43415u, HazardShape.Rect, 5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43407u, HazardShape.Rect, 5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43408u, HazardShape.Rect, 5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43409u, HazardShape.Rect, 5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43410u, HazardShape.Rect, 5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43429u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class BrutalHaloComponent : EncounterComponent
    {
        private const uint OidHolySphere = 0x484Du;
        private const uint AidBrutalHalo = 43417u;
        private const uint AidArdorousVisual1 = 43418u;
        private const uint AidArdorousVisual2 = 43423u;
        private const uint AidZealousVisual1 = 43411u;
        private const uint AidZealousVisual2 = 43406u;
        private const int MaxEntries = 12;

        private struct SphereEntry
        {
            public ulong EntityId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly SphereEntry[] _entries = new SphereEntry[MaxEntries];
        private int _count;
        private float _nextBaseActivationSec;

        public bool HasActiveAoes => _count > 0;

        public BrutalHaloComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextBaseActivationSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBrutalHalo);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            switch (cast.ActionId)
            {
                case AidArdorousVisual1:
                case AidArdorousVisual2:
                    _nextBaseActivationSec = castEnd + 6.7f;
                    break;
                case AidZealousVisual1:
                case AidZealousVisual2:
                    _nextBaseActivationSec = castEnd + 8.4f;
                    break;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidHolySphere || _count >= MaxEntries)
                return;

            var pos = new Vector2(MathF.Round(actor.PosXZ.X * 2f) * 0.5f, MathF.Round(actor.PosXZ.Y * 2f) * 0.5f);
            var endSec = _count == 0
                ? (_nextBaseActivationSec > nowSec ? _nextBaseActivationSec : nowSec + 8f)
                : _entries[_count - 1].EndSec + 2.5f;

            var entry = new SphereEntry
            {
                EntityId = actor.EntityId,
                OriginXZ = pos,
                StartSec = nowSec,
                EndSec = endSec
            };

            // Insert sorted by EntityId to preserve activation order under latency.
            var idx = _count;
            while (idx > 0 && _entries[idx - 1].EntityId > entry.EntityId)
            {
                _entries[idx] = _entries[idx - 1];
                idx--;
            }
            _entries[idx] = entry;
            _count++;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count > 0 && cast.ActionId == AidBrutalHalo)
            {
                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_entries, 1, _entries, 0, remaining);
                _entries[--_count] = default;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 3f)
                {
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_entries, i + 1, _entries, i, remaining);
                    _entries[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            ref readonly var e = ref _entries[0];
            sink.SubmitHazard(HazardSpec.Donut(e.OriginXZ, 3f, 20f, e.StartSec, e.EndSec, id: AidBrutalHalo ^ unchecked((uint)e.EntityId), actionId: AidBrutalHalo, dangerWeight: 2.5f));
        }
    }

    private sealed class OctupleSwipeComponent : EncounterComponent
    {
        private const uint AidTelegraph = 43437u;
        private const uint AidSwipe1 = 43434u;
        private const uint AidSwipe2 = 43436u;
        private const uint AidSwipe3 = 43435u;
        private const uint AidSwipe4 = 43433u;
        private const int MaxEntries = 12;

        private struct SwipeEntry
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly SwipeEntry[] _entries = new SwipeEntry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public OctupleSwipeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTelegraph);
            sink.RegisterOwnedActionId(AidSwipe1);
            sink.RegisterOwnedActionId(AidSwipe2);
            sink.RegisterOwnedActionId(AidSwipe3);
            sink.RegisterOwnedActionId(AidSwipe4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidTelegraph || _count >= MaxEntries)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f;
            var endSec = _count == 0 ? castEnd + 8.2f : _entries[0].EndSec + (_count * 2f);
            _entries[_count++] = new SwipeEntry
            {
                HazardId = AidSwipe1 ^ (_nextSeq++ * 2654435761u),
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = endSec
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;

            if (cast.ActionId is AidSwipe1 or AidSwipe2 or AidSwipe3 or AidSwipe4)
            {
                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_entries, 1, _entries, 0, remaining);
                _entries[--_count] = default;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 1.5f)
                {
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_entries, i + 1, _entries, i, remaining);
                    _entries[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var max = _count > 2 ? 2 : _count;
            for (var i = 0; i < max; i++)
            {
                ref readonly var e = ref _entries[i];
                var weight = i == 0 && _count > 1 ? 2.5f : 1f;
                sink.SubmitHazard(HazardSpec.Cone(e.OriginXZ, e.FacingRad, 40f, MathF.PI * 0.25f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight));
            }
        }
    }

    private sealed class DisorientingGroanComponent : EncounterComponent
    {
        private const uint AidDisorientingGroan = 43431u;
        private const float KnockbackDistance = 7f;
        private readonly BrutalHaloComponent _brutalHalo;

        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public DisorientingGroanComponent(EncounterModule module, BrutalHaloComponent brutalHalo) : base(module)
        {
            _brutalHalo = brutalHalo;
        }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDisorientingGroan);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDisorientingGroan)
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDisorientingGroan)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.1f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DistanceYalms = KnockbackDistance,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            if (!_brutalHalo.HasActiveAoes)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _originXZ,
                    RadiusYalms = 2.5f,
                    Weight = 6f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    DeadbandYalms = 0.6f,
                    IsMandatory = false
                });
            }
        }
    }
}
