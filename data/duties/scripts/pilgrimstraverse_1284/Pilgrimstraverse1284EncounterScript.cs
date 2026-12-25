using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Pilgrimstraverse1284;

/// <summary>
/// Generated from BossModReborn CFC 1035 for duty 'pilgrimstraverse_1284' (Territory 1284).
/// </summary>
public sealed class Pilgrimstraverse1284EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "pilgrimstraverse_1284";
    public const uint MapTerritoryId = 1284u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Pilgrimstraverse1284EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-600f, -300f), 16.777f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/DeepDungeon/PilgrimsTraverse/DD40ForgivenNaivety.cs
        // Arena is a 64-gon circle approximation of radius 16.777 centered at (-600, -300).
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x460Cu], priority: 10, reasonCode: "focus_adulation"));
        ActivatePersistentComponent(new SaltwaterShotComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 42129u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45170u, HazardShape.Donut, 60f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45169u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 42131u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44047u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class SaltwaterShotComponent : EncounterComponent
    {
        private const uint AidSaltwaterShot = 42128u;
        private const float KnockbackDistance = 21f;
        private const int MaxCasters = 6;

        private struct CastEntry
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly CastEntry[] _casts = new CastEntry[MaxCasters];
        private int _count;

        public SaltwaterShotComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSaltwaterShot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSaltwaterShot || _count >= MaxCasters)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
            var entry = new CastEntry
            {
                CasterId = caster.EntityId,
                OriginXZ = origin,
                StartSec = nowSec,
                EndSec = endSec
            };

            var idx = _count;
            while (idx > 0 && _casts[idx - 1].EndSec > entry.EndSec)
            {
                _casts[idx] = _casts[idx - 1];
                idx--;
            }
            _casts[idx] = entry;
            _count++;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSaltwaterShot)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId)
                {
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_casts, i + 1, _casts, i, remaining);
                    _casts[--_count] = default;
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.25f)
                {
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_casts, i + 1, _casts, i, remaining);
                    _casts[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            ref readonly var c0 = ref _casts[0];
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = c0.OriginXZ,
                DistanceYalms = KnockbackDistance,
                StartSec = c0.StartSec,
                EndSec = c0.EndSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            if (_count > 1 && !world.HasKnockbackImmunity(world.Player.EntityId))
            {
                // Position on the side of caster 0 aimed toward caster 1 for chained knockbacks.
                var dir = MechanicsMath.NormalizeOrDefault(_casts[1].OriginXZ - c0.OriginXZ, new Vector2(0f, -1f));
                var targetXZ = c0.OriginXZ + (dir * 2.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = targetXZ,
                    RadiusYalms = 2f,
                    Weight = 6f,
                    StartSec = c0.StartSec,
                    EndSec = c0.EndSec,
                    DeadbandYalms = 0.8f,
                    IsMandatory = false
                });
            }
        }
    }
}
