using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DW1d21245;

/// <summary>
/// Generated from BossModReborn CFC 7 for duty 'd_w1d2_1245' (Territory 1245).
/// </summary>
public sealed class DW1d21245EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_w1d2_1245";
    public const uint MapTerritoryId = 1245u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DW1d21245EncounterScript()
    {
        RegisterBoss(new D041FiremaneModule(), [0x4643u]);
        RegisterBoss(new D043TangataModule(), [0x4645u]);
        RegisterBoss(new D042ThunderclapGuivreModule(), [0x4644u]);
    }

    private sealed class D041FiremaneModule : EncounterModule
    {
        private static readonly Vector2[] ArenaVertices =
        [
            new(4.24f, 117.97f), new(8.04f, 108.80f), new(31.94f, 110.21f), new(51.14f, 127.53f),
            new(55.04f, 140.77f), new(49.99f, 148.92f), new(33.76f, 155.83f), new(7.10f, 146.06f),
        ];

        public D041FiremaneModule()
            : base(ArenaBoundsSpec.ConvexPolygon(ArenaVertices))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D04Halatali/D041Firemane.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40592u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40588u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40589u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 40591u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class D043TangataModule : EncounterModule
    {
        public D043TangataModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-258.3f, 17.3f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D04Halatali/D043Tangata.cs
            ActivatePersistentComponent(new PlainPoundComponent(this));
            ActivatePersistentComponent(new BurningWardAvoidComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41123u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 40602u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class PlainPoundComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint PlainPoundId = 40599u;
            private const uint TremblorId = 40600u;
            private const uint EarthquakeId = 40601u;

            private int _step = -1;
            private Vector2 _centerXZ;
            private float _nextHitSec;

            public override void Reset()
            {
                _step = -1;
                _centerXZ = default;
                _nextHitSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(PlainPoundId);
                sink.RegisterOwnedActionId(TremblorId);
                sink.RegisterOwnedActionId(EarthquakeId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != PlainPoundId)
                    return;
                // The whole sequence shares the opener's center. Effect packets can carry a near-origin location.
                _centerXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _step = 0;
                _nextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
                AdvanceForAction(cast.ActionId, nowSec);

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
                AdvanceForAction(cast.ActionId, nowSec);

            private void AdvanceForAction(uint actionId, float nowSec)
            {
                if (_step < 0)
                    return;
                var expected = _step switch
                {
                    0 => PlainPoundId,
                    1 => TremblorId,
                    2 => EarthquakeId,
                    _ => 0u
                };
                if (actionId != expected)
                    return;
                _step++;
                if (_step > 2)
                    _step = -1;
                else
                    _nextHitSec = nowSec + 3f;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_step >= 0 && world.NowSec > _nextHitSec + 4f)
                    _step = -1;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_step < 0)
                    return;
                var endSec = MathF.Max(_nextHitSec, world.NowSec + 0.25f);
                var hazard = _step switch
                {
                    0 => HazardSpec.Circle(_centerXZ, 10f, world.NowSec, endSec, id: PlainPoundId, actionId: PlainPoundId),
                    1 => HazardSpec.Donut(_centerXZ, 10f, 20f, world.NowSec, endSec, id: TremblorId, actionId: TremblorId),
                    _ => HazardSpec.Donut(_centerXZ, 20f, 30f, world.NowSec, endSec, id: EarthquakeId, actionId: EarthquakeId)
                };
                sink.SubmitHazard(in hazard);
            }
        }

        private sealed class BurningWardAvoidComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint BurningWardStatusId = 4175u;

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (world.HasPrimaryBoss && !world.PrimaryBoss.IsDead && world.HasStatus(world.PrimaryBoss.EntityId, BurningWardStatusId))
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = world.PrimaryBoss.EntityId,
                        DataId = world.PrimaryBoss.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = -1,
                        ReasonCode = "burning_ward_invincible"
                    });
                }

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.IsDead || !actor.IsHostile || !actor.IsTargetable || (world.HasPrimaryBoss && actor.EntityId == world.PrimaryBoss.EntityId))
                        continue;
                    if (!world.HasStatus(actor.EntityId, BurningWardStatusId))
                        continue;
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = -1,
                        ReasonCode = "burning_ward_invincible"
                    });
                }
            }
        }
    }

    private sealed class D042ThunderclapGuivreModule : EncounterModule
    {
        public D042ThunderclapGuivreModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-179.2f, -133.0f), 25.0f, 33.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D04Halatali/D042ThunderclapGuivre.cs
            ActivatePersistentComponent(new HydroelectricShockComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40595u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 40594u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class HydroelectricShockComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint ActionId = 41113u;

            // Approximate centers of the two elevated dry rock islands in BMR D042ThunderclapGuivre.
            private static readonly Vector2 SafeIslandNorth = new(-172.5f, -161.0f);
            private static readonly Vector2 SafeIslandSouth = new(-180.7f, -106.5f);

            private bool _active;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ActionId)
                    return;
                _active = true;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ActionId)
                    _active = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var endSec = MathF.Max(_endSec, world.NowSec + 0.5f);

                // Central flooded channel between SafeIslandNorth (Z <= -154) and SafeIslandSouth (Z >= -113.7).
                var centerWater = HazardSpec.Rect(new Vector2(-179.2f, -153.5f), 0f, 39.5f, 30f, _startSec, endSec, id: ActionId, actionId: ActionId);
                sink.SubmitHazard(in centerWater);

                // Flanking water west/east of the two dry islands so players climb fully onto dry land.
                var northWestWater = HazardSpec.Rect(new Vector2(-191.5f, -168f), 0f, 15f, 14f, _startSec, endSec, id: ActionId + 1u, actionId: ActionId);
                var southWestWater = HazardSpec.Rect(new Vector2(-196.5f, -114f), 0f, 18f, 8.5f, _startSec, endSec, id: ActionId + 2u, actionId: ActionId);
                var southEastWater = HazardSpec.Rect(new Vector2(-163.5f, -114f), 0f, 18f, 10f, _startSec, endSec, id: ActionId + 3u, actionId: ActionId);
                sink.SubmitHazard(in northWestWater);
                sink.SubmitHazard(in southWestWater);
                sink.SubmitHazard(in southEastWater);

                var targetIsland = Vector2.DistanceSquared(world.Player.PosXZ, SafeIslandNorth) <= Vector2.DistanceSquared(world.Player.PosXZ, SafeIslandSouth)
                    ? SafeIslandNorth
                    : SafeIslandSouth;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = targetIsland,
                    RadiusYalms = 5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 25f,
                    StartSec = _startSec,
                    EndSec = endSec,
                    DeadbandYalms = 0.5f,
                    IsMandatory = true,
                    RequiresExactOccupancy = false
                });
            }
        }
    }
}
