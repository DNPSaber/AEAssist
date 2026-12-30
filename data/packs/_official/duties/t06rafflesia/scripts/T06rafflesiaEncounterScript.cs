using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06rafflesia;

/// <summary>
/// Encounter script for The Second Coil of Bahamut - Turn 1 (t06rafflesia, Territory 355 / CFC 98).
/// Cross-checked against Cactbot t6.ts/t6.txt, CN Lumina Action/Status dumps (1943-2180, status 446),
/// and T355 planmap.lgb/planevent.lgb geometry (LVD_maprange_01 + QB_JobBrd700_001 barrier gates).
/// Strictly excludes Second Coil Savage CFC 102 IDs (2484-2500). No unverified Boss/Add DataIds used.
/// </summary>
public sealed class T06rafflesiaEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t06rafflesia";
    public const uint MapTerritoryId = 355u;

    private static readonly Vector2 ArenaCenter = new(-271.09f, 32.88f);
    private const float ArenaRadiusYalms = 24.6f;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T06rafflesiaEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenter, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Acid Rain puddle (1953u / 0x7A1): Lumina castSec=2.5s, castType=2, range=100, er=6, ta=true.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, 1953u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
        // Rotten Stench line stack (HM 0x000E = 14u -> 1954u / 0x7A2): Lumina er=45, xAxisModifier=12 -> hw=6f.
        ActivatePersistentComponent(new LineStackComponent(
            this, iconId: 14u, resolveActionId: 1954u, lengthYalms: 45f, halfWidthYalms: 6f, durationSec: 5.5f));
        // Blighted Bouquet stop-everything cast (1949u / 0x79D, castSec=4.0s).
        ActivatePersistentComponent(new BlightedBouquetComponent(this));
        // Thorn Whip tether pair chains (Tether 0x0012 = 18u, action 2169u / 0x879).
        ActivatePersistentComponent(new ThornWhipComponent(this));
        // Floral Trap / Devour (HM 0x000D = 13u, actions 1945u/1946u, Honey-Glazed status 446u).
        ActivatePersistentComponent(new FloralTrapComponent(this));
        // Core tankbusters and raidwides verified in CN Lumina and Cactbot t6.txt.
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 1943u, StatusId = 0u, Severity = 4, HintCode = "bloody_caress_cleave" },
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 1952u, StatusId = 0u, Severity = 4, HintCode = "swarm_tankbuster" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 1947u, StatusId = 0u, Severity = 3, HintCode = "spit_raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 1950u, StatusId = 0u, Severity = 3, HintCode = "leafstorm_raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 2156u, StatusId = 0u, Severity = 3, HintCode = "acid_rain_stack" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 2170u, StatusId = 0u, Severity = 5, HintCode = "leafstorm_enrage" },
        ]));
    }

    /// <summary>Blighted Bouquet (1949u): stop moving and acting before cast finishes.</summary>
    private sealed class BlightedBouquetComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint AidBlightedBouquet = 1949u;
        private const float CastDurationSec = 4.0f;

        private bool _active;
        private float _startSec;
        private float _endSec;

        public override void Reset()
        {
            _active = false;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidBlightedBouquet);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBlightedBouquet)
                return;
            _active = true;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + CastDurationSec;
            _startSec = MathF.Max(nowSec, _endSec - 1.5f);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlightedBouquet)
                Reset();
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlightedBouquet)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.35f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Pyretic,
                OriginXZ = world.Player.PosXZ,
                StartSec = _startSec,
                EndSec = _endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }

    /// <summary>Thorn Whip (Tether 18u / 0x0012, Action 2169u): stretch away from tethered partner to snap chains.</summary>
    private sealed class ThornWhipComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint AidThornWhip = 2169u;
        private const uint TetherThornWhip = 18u;
        private const float BreakDistanceYalms = 18f;
        private const float DurationSec = 15f;
        private const int MaxChains = 8;

        private struct ChainEntry
        {
            public ulong SourceId;
            public ulong TargetId;
            public float StartSec;
        }

        private readonly ChainEntry[] _chains = new ChainEntry[MaxChains];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_chains, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidThornWhip);
            sink.RegisterOwnedTetherId(TetherThornWhip);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherThornWhip)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_chains[i].SourceId == source.EntityId && _chains[i].TargetId == tether.TargetEntityId)
                {
                    _chains[i].StartSec = nowSec;
                    return;
                }
            }
            if (_count < MaxChains)
            {
                _chains[_count++] = new ChainEntry
                {
                    SourceId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    StartSec = nowSec
                };
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherThornWhip)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_chains[i].SourceId != source.EntityId)
                    continue;
                if (tether.TargetEntityId != 0UL && _chains[i].TargetId != tether.TargetEntityId)
                    continue;
                RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _chains[i].StartSec + DurationSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _chains[i];
                if (!world.TryFindActor(c.SourceId, out var src) || !world.TryFindActor(c.TargetId, out var dst))
                    continue;

                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 2169u + (uint)i,
                    Kind = RadarMarkerKind.LineLink,
                    PosXZ = src.PosXZ,
                    SecondaryXZ = dst.PosXZ,
                    Label = "THORN"
                });

                if (selfId != c.SourceId && selfId != c.TargetId)
                    continue;

                var partner = selfId == c.SourceId ? dst : src;
                sink.SubmitCoupledBand(new CoupledBandSpec
                {
                    RuleId = 2169u ^ TetherThornWhip,
                    Kind = CoupledBandKind.PairDistanceBand,
                    PartnerEntityId = partner.EntityId,
                    AnchorXZ = partner.PosXZ,
                    MinDistanceYalms = BreakDistanceYalms,
                    StartSec = c.StartSec,
                    EndSec = c.StartSec + DurationSec,
                    Weight = 6f
                });
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StayOutside,
                    TargetXZ = partner.PosXZ,
                    RadiusYalms = BreakDistanceYalms,
                    TargetEntityId = partner.EntityId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 6f,
                    StartSec = c.StartSec,
                    EndSec = c.StartSec + DurationSec,
                    IsMandatory = true
                });
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_chains, index + 1, _chains, index, remaining);
            _chains[--_count] = default;
        }
    }

    /// <summary>Floral Trap / Devour (HM 13u / 0x000D, Actions 1945u/1946u, Honey-Glazed status 446u).</summary>
    private sealed class FloralTrapComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint IconFloralTrap = 13u;
        private const uint AidFloralTrap = 1945u;
        private const uint AidDevour = 1946u;
        private const uint SidHoneyGlazed = 446u;
        private const float ConeRangeYalms = 45f;
        private const float ConeHalfAngleRad = 0.524f;
        private const float DurationSec = 6.5f;

        private bool _active;
        private ulong _sourceId;
        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _targetId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconFloralTrap);
            sink.RegisterOwnedActionId(AidFloralTrap);
            sink.RegisterOwnedActionId(AidDevour);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconFloralTrap || targetEntityId == 0UL)
                return;
            _active = true;
            _sourceId = actor.EntityId;
            _targetId = targetEntityId;
            _startSec = nowSec;
            _endSec = nowSec + DurationSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDevour)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL)
                return;

            var hasHoney = false;
            for (var i = 0; i < world.Statuses.Length; i++)
            {
                var s = world.Statuses[i];
                if (s.TargetEntityId == world.Player.EntityId && s.StatusId == SidHoneyGlazed)
                {
                    hasHoney = true;
                    break;
                }
            }

            if (world.TryFindActor(_targetId, out var target) && !target.IsDead)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = AidFloralTrap,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = target.PosXZ,
                    RadiusYalms = 3f,
                    Label = hasHoney ? "HONEY" : "DEVOUR"
                });

                if (world.Player.EntityId != _targetId && !hasHoney)
                {
                    var origin = world.TryFindActor(_sourceId, out var src)
                        ? src.PosXZ
                        : (world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenter);
                    var delta = target.PosXZ - origin;
                    if (delta.LengthSquared() > 0.01f)
                    {
                        var facing = MechanicsMath.FacingFromDirection(delta);
                        var cone = HazardSpec.Cone(
                            origin, facing, ConeRangeYalms, ConeHalfAngleRad,
                            _startSec, _endSec, id: AidFloralTrap, actionId: AidFloralTrap, dangerWeight: 2.5f);
                        sink.SubmitHazard(in cone);
                    }
                }
            }
        }
    }
}
