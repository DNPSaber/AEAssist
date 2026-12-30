using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T09nael;

/// <summary>
/// Encounter script for The Second Coil of Bahamut - Turn 4 (t09nael, Territory 358 / CFC 101).
/// Evidence tier: CrossCheckedCommunity (Cactbot t9.ts/t9.txt + local CN Lumina Action/Status sheets
/// + T358 planmap.lgb/bg.lgb deathwall prior).
/// Arena: Circle(center=(0,0), r=21y) inside 6 symmetric barrier pylons at r=22.0y (stdDev=0).
/// Zero invented entity DataIds; all mechanics are driven by verified Action/Status/Headmarker/Tether IDs.
/// Strictly excludes UCOB (T733, 9896..9991) and Coil Savage (CFC 105) action IDs.
/// </summary>
public sealed class T09naelEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t09nael";
    public const uint MapTerritoryId = 358u;

    private static readonly Vector2 ArenaCenter = Vector2.Zero;
    private const float ArenaRadiusYalms = 21f;

    // Phase 1 / 4 Nael actions (CN Lumina verified)
    private const uint AidRavensclaw = 2005u;           // 0x7D5
    private const uint AidRavensbeak = 2006u;           // 0x7D6 (TB, cast=3.0s)
    private const uint AidIronChariot1 = 2008u;         // 0x7D8 (cast=2.5s, er=6)
    private const uint AidIronChariot2 = 2009u;         // 0x7D9 (cast=2.5s, er=6)
    private const uint AidLunarDynamo1 = 2010u;         // 0x7DA (cast=2.5s, er=20 donut)
    private const uint AidLunarDynamo2 = 2011u;         // 0x7DB (cast=2.5s, er=20 donut)
    private const uint AidDalamudDive = 2012u;          // 0x7DC (instant tank dive)
    private const uint AidRavenDive = 2013u;            // 0x7DD (instant dive)
    private const uint AidMeteorStream = 2014u;         // 0x7DE (HM 0x0008, er=4)
    private const uint AidThermionicBeam = 2015u;       // 0x7DF (HM 0x000F, er=4 stack)
    private const uint AidSuperNova = 2016u;            // 0x7E0 (er=5)
    private const uint AidBindingCoil = 2018u;          // 0x7E2
    private const uint AidHeavensfallHit = 2020u;       // 0x7E4 (radial KB)
    private const uint AidThermionicBurst = 2021u;      // 0x7E5 (cast=3.0s, ct=3, er=24)
    private const uint AidBahamutsFavor = 2022u;        // 0x7E6 (cast=3.0s)
    private const uint AidMegaflareTransition = 2023u;  // 0x7E7 (instant raidwide)
    private const uint AidMegaflareEnrage = 2024u;      // 0x7E8 (cast=4.0s enrage)
    private const uint AidMeteorImpact1 = 2025u;        // 0x7E9
    private const uint AidMeteorImpact2 = 2026u;        // 0x7EA
    private const uint AidMeteorImpact3 = 2027u;        // 0x7EB
    private const uint AidHeavensfallCast = 2107u;      // 0x83B (cast=3.0s)
    private const uint AidBahamutsClaw = 2161u;         // 0x871 (instant TB combo)
    private const uint AidStardust = 2167u;             // 0x877 (cast=2.0s)

    // Phase 2 Golem adds actions (CN Lumina verified)
    private const uint AidDemolition = 2031u;           // 0x7EF (cast=3.0s, er=60 raidwide)
    private const uint AidHeartCore = 2032u;            // 0x7F0 (cast=2.5s, ct=2, r=100, er=6, ta=true)
    private const uint AidHeavyStrikeSmall = 2034u;     // 0x7F2 (cast=2.5s, ct=3, er=6)
    private const uint AidHeavyStrikeMed = 2035u;       // 0x7F3 (cast=2.5s, ct=3, er=12)
    private const uint AidHeavyStrikeLarge = 2036u;     // 0x7F4 (cast=2.5s, ct=3, er=18)
    private const uint AidEarthshock = 2037u;           // 0x7F5 (cast=3.0s, interruptible)
    private const uint AidMagnetism = 2038u;            // 0x7F6 (cast=2.0s, ct=5, er=10)

    // Phase 3 Ghost add actions (CN Lumina verified)
    private const uint AidBindingChain = 2041u;         // 0x7F9 (cast=10.0s)
    private const uint AidBindingImpact = 2042u;        // 0x7FA (cast=4.0s, ct=5, er=10)

    // Phase 4 Dragon actions (CN Lumina verified)
    private const uint AidFireball = 2043u;             // 0x7FB (er=4, Tether 0x0005)
    private const uint AidIceball = 2044u;              // 0x7FC
    private const uint AidChainLightningApply = 2045u;  // 0x7FD
    private const uint AidChainLightningHit = 2046u;    // 0x7FE (er=5)
    private const uint AidCauterizeFire = 2047u;        // 0x7FF (cast=3.0s, ct=4, er=48, xa=20)
    private const uint AidCauterizeIce = 2048u;         // 0x800 (cast=3.0s, ct=4, er=48, xa=20)
    private const uint AidCauterizeThunder = 2049u;     // 0x801 (cast=3.0s, ct=4, er=48, xa=20)

    // Verified headmarkers, tether, and statuses
    private const uint IconGolemMeteor = 7u;            // 0x0007
    private const uint IconMeteorStream = 8u;           // 0x0008
    private const uint IconMeteor1 = 9u;                // 0x0009
    private const uint IconMeteor2 = 10u;               // 0x000A
    private const uint IconThermionicBeam = 15u;        // 0x000F
    private const uint IconDragonDive = 20u;            // 0x0014
    private const uint TetherFirehorn = 5u;             // 0x0005
    private const uint SidRavenBlight = 458u;           // 0x01CA
    private const uint SidGarotteTwist = 462u;          // 0x01CE

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T09naelEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenter, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Phase 1 & 4: Iron Chariot (2008/2009, cast=2.5s, r=0, ta=false -> SourceActor)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidIronChariot1, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidIronChariot2, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));

        // Phase 1 & 4: Lunar Dynamo donut (2010/2011, cast=2.5s, er=20 outer / 10 inner, r=0, ta=false -> SourceActor)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidLunarDynamo1, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidLunarDynamo2, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));

        // Phase 1 & 4: Meteor Stream spread (HM 8 -> 2014, er=4) and Thermionic Beam stack (HM 15 -> 2015, er=4)
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, iconId: IconMeteorStream, radiusYalms: 4f, durationSec: 5f, clearActionId: AidMeteorStream));
        ActivatePersistentComponent(new StackWithIconComponent(
            this, iconId: IconThermionicBeam, resolveActionId: AidThermionicBeam, radiusYalms: 4f, durationSec: 5f));

        // Phase 1 & 2: Stardust / Golem meteor bait (HM 7/9/10)
        ActivatePersistentComponent(new StardustMeteorBaitComponent(this));

        // Phase 2: Golem AoEs (all Lumina verified)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidHeartCore, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidHeavyStrikeSmall, HazardShape.Cone, 6f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidHeavyStrikeMed, HazardShape.Cone, 12f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidHeavyStrikeLarge, HazardShape.Cone, 18f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMagnetism, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));

        // Phase 3: Heavensfall radial KB (2107 cast), Thermionic Burst cone (2021, 3.0s), Binding Impact (2042, 4.0s)
        ActivatePersistentComponent(new KnockbackComponent(
            this, actionId: AidHeavensfallCast, distanceYalms: 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidThermionicBurst, HazardShape.Cone, 24f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidBindingImpact, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
        ActivatePersistentComponent(new RavenBlightComponent(this));
        ActivatePersistentComponent(new GarotteTwistComponent(this));

        // Phase 4: Firehorn tether (Out/In alternating), Chain Lightning spread, Cauterize divebombs (48x20 rect, hw=10), dive mark 20
        ActivatePersistentComponent(new FirehornTetherComponent(this));
        ActivatePersistentComponent(new ChainLightningComponent(this));
        ActivatePersistentComponent(new DragonDiveMarkerComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidCauterizeFire, HazardShape.Rect, 48f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidCauterizeIce, HazardShape.Rect, 48f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidCauterizeThunder, HazardShape.Rect, 48f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));

        // Hints (auto-registered in CombatHintsComponent)
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidRavensbeak, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = AidEarthshock, StatusId = 0u, Severity = 5, HintCode = "interrupt_earthshock" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidDemolition, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidBahamutsFavor, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidMegaflareTransition, StatusId = 0u, Severity = 4, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidMegaflareEnrage, StatusId = 0u, Severity = 5, HintCode = "enrage_megaflare" },
        ]));

        // Explicit ownership for instant/auxiliary actions verified in Cactbot t9.txt + CN Lumina
        ActivatePersistentComponent(new InstantActionsOwnershipComponent(this));
    }

    private sealed class InstantActionsOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRavensclaw);
            sink.RegisterOwnedActionId(AidDalamudDive);
            sink.RegisterOwnedActionId(AidRavenDive);
            sink.RegisterOwnedActionId(AidSuperNova);
            sink.RegisterOwnedActionId(AidBindingCoil);
            sink.RegisterOwnedActionId(AidHeavensfallHit);
            sink.RegisterOwnedActionId(AidBindingChain);
            sink.RegisterOwnedActionId(AidIceball);
            sink.RegisterOwnedActionId(AidBahamutsClaw);
        }
    }

    /// <summary>Guides local player toward the arena edge on Stardust / Golem meteor markers (HM 7, 9, 10).</summary>
    private sealed class StardustMeteorBaitComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxEntries = 8;

        private struct Entry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidStardust);
            sink.RegisterOwnedActionId(AidMeteorImpact1);
            sink.RegisterOwnedActionId(AidMeteorImpact2);
            sink.RegisterOwnedActionId(AidMeteorImpact3);
            sink.RegisterOwnedHeadmarkerId(IconGolemMeteor);
            sink.RegisterOwnedHeadmarkerId(IconMeteor1);
            sink.RegisterOwnedHeadmarkerId(IconMeteor2);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is not (IconGolemMeteor or IconMeteor1 or IconMeteor2) || targetEntityId == 0UL)
                return;
            var dur = iconId == IconGolemMeteor ? 11f : 7f;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == targetEntityId)
                {
                    _entries[i].StartSec = nowSec;
                    _entries[i].EndSec = nowSec + dur;
                    return;
                }
            }
            if (_count < MaxEntries)
                _entries[_count++] = new Entry { TargetId = targetEntityId, StartSec = nowSec, EndSec = nowSec + dur };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidMeteorImpact1 or AidMeteorImpact2 or AidMeteorImpact3)
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                {
                    _entries[i] = _entries[--_count];
                    _entries[_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.TargetId != selfId)
                    continue;
                var outward = world.Player.PosXZ - ArenaCenter;
                var dir = outward.LengthSquared() > 0.01f ? Vector2.Normalize(outward) : new Vector2(0f, -1f);
                var target = ArenaCenter + dir * (ArenaRadiusYalms - 1.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = target,
                    RadiusYalms = 3f,
                    DeadbandYalms = 1f,
                    Weight = 6f,
                    StartSec = e.StartSec,
                    EndSec = e.EndSec,
                    IsMandatory = false
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = AidStardust,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = target,
                    Label = "METEOR OUT",
                    ExpiresAtSec = e.EndSec
                });
                return;
            }
        }
    }

    /// <summary>Emits spread circle around any player afflicted by Raven Blight (SID 458).</summary>
    private sealed class RavenBlightComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxEntries = 8;

        private struct Entry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidRavenBlight || actor.EntityId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == actor.EntityId)
                {
                    _entries[i].StartSec = nowSec;
                    _entries[i].EndSec = nowSec + 10f;
                    return;
                }
            }
            if (_count < MaxEntries)
                _entries[_count++] = new Entry { TargetId = actor.EntityId, StartSec = nowSec, EndSec = nowSec + 10f };
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidRavenBlight)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].TargetId == actor.EntityId)
                {
                    _entries[i] = _entries[--_count];
                    _entries[_count] = default;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                {
                    _entries[i] = _entries[--_count];
                    _entries[_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (!world.TryFindActor(e.TargetId, out var tgt) || tgt.IsDead)
                    continue;
                if (tgt.EntityId == world.Player.EntityId)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = SidRavenBlight,
                        Kind = RadarMarkerKind.TextHint,
                        PosXZ = tgt.PosXZ,
                        Label = "BLIGHT SPREAD",
                        ExpiresAtSec = e.EndSec
                    });
                    continue;
                }
                sink.SubmitHazard(HazardSpec.Circle(
                    tgt.PosXZ, 10f, e.StartSec, e.EndSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: tgt.EntityId,
                    id: SidRavenBlight ^ unchecked((uint)tgt.EntityId)));
            }
        }
    }

    /// <summary>Alerts players with Garotte Twist (SID 462) to cleanse in the white puddle after Ghost dies (2042).</summary>
    private sealed class GarotteTwistComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _cleanseReady;
        private float _endSec;

        public override void Reset() => _cleanseReady = false;

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBindingImpact)
            {
                _cleanseReady = true;
                _endSec = nowSec + 8f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_cleanseReady && world.NowSec > _endSec)
                _cleanseReady = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_cleanseReady || !world.HasStatus(world.Player.EntityId, SidGarotteTwist))
                return;
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = SidGarotteTwist,
                Kind = RadarMarkerKind.TextHint,
                PosXZ = world.Player.PosXZ,
                Label = "CLEANSE GAROTTE",
                ExpiresAtSec = _endSec
            });
        }
    }

    /// <summary>Tracks Firehorn tether (0x0005 -> Fireball 2043), alternating Out (odd) and In/Stack (even).</summary>
    private sealed class FirehornTetherComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _active;
        private bool _untethered;
        private ulong _sourceId;
        private ulong _targetId;
        private int _tetherCount;
        private float _startSec;
        private float _endSec;

        public override void Reset()
        {
            _active = false;
            _untethered = false;
            _sourceId = 0UL;
            _targetId = 0UL;
            _tetherCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherFirehorn);
            sink.RegisterOwnedActionId(AidFireball);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherFirehorn || tether.TargetEntityId == 0UL)
                return;
            _active = true;
            _untethered = false;
            _sourceId = source.EntityId;
            _targetId = tether.TargetEntityId;
            _tetherCount++;
            _startSec = nowSec;
            _endSec = nowSec + 8f;
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherFirehorn)
                return;
            var matched = source.EntityId == _sourceId
                || (tether.TargetEntityId != 0UL && tether.TargetEntityId == _targetId);
            if (_active && matched && !_untethered)
            {
                _untethered = true;
                _endSec = MathF.Min(_endSec, nowSec + 0.5f);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFireball)
            {
                _active = false;
                _untethered = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var expiry = _untethered ? _endSec : _endSec + 0.5f;
            if (_active && world.NowSec > expiry)
            {
                _active = false;
                _untethered = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !world.TryFindActor(_targetId, out var tgt) || tgt.IsDead)
                return;
            var isOut = (_tetherCount % 2) == 1;
            if (isOut)
            {
                if (tgt.EntityId != world.Player.EntityId)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        tgt.PosXZ, 4f, _startSec, _endSec,
                        certainty: HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: tgt.EntityId,
                        id: AidFireball,
                        actionId: AidFireball));
                }
                else
                {
                    var dir = tgt.PosXZ - ArenaCenter;
                    var norm = dir.LengthSquared() > 0.01f ? Vector2.Normalize(dir) : new Vector2(0f, -1f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = ArenaCenter + norm * (ArenaRadiusYalms - 2f),
                        RadiusYalms = 3f,
                        DeadbandYalms = 1f,
                        Weight = 7f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = false
                    });
                }
            }
            else
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = tgt.PosXZ,
                    TargetEntityId = tgt.EntityId,
                    RadiusYalms = 4f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }
    }

    /// <summary>Tracks Thunderwing Chain Lightning (2045 -> 2046, r=5y spread circle for 6s).</summary>
    private sealed class ChainLightningComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxTargets = 4;

        private struct Entry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxTargets];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChainLightningApply);
            sink.RegisterOwnedActionId(AidChainLightningHit);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidChainLightningApply && cast.TargetEntityId != 0UL && _count < MaxTargets)
            {
                _entries[_count++] = new Entry { TargetId = cast.TargetEntityId, StartSec = nowSec, EndSec = nowSec + 6f };
            }
            else if (cast.ActionId == AidChainLightningHit)
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                {
                    _entries[i] = _entries[--_count];
                    _entries[_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (!world.TryFindActor(e.TargetId, out var tgt) || tgt.IsDead)
                    continue;
                if (tgt.EntityId == world.Player.EntityId)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    tgt.PosXZ, 5f, e.StartSec, e.EndSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: tgt.EntityId,
                    id: AidChainLightningHit ^ unchecked((uint)tgt.EntityId),
                    actionId: AidChainLightningHit));
            }
        }
    }

    /// <summary>Registers and hints Dragon Divebomb headmarker (0x0014 / 20u) in Phase 4.</summary>
    private sealed class DragonDiveMarkerComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxEntries = 4;

        private struct Entry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconDragonDive);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconDragonDive || targetEntityId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == targetEntityId)
                {
                    _entries[i].StartSec = nowSec;
                    _entries[i].EndSec = nowSec + 5f;
                    return;
                }
            }
            if (_count < MaxEntries)
                _entries[_count++] = new Entry { TargetId = targetEntityId, StartSec = nowSec, EndSec = nowSec + 5f };
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                {
                    _entries[i] = _entries[--_count];
                    _entries[_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.TargetId != selfId)
                    continue;
                var dir = world.Player.PosXZ - ArenaCenter;
                var norm = dir.LengthSquared() > 0.01f ? Vector2.Normalize(dir) : new Vector2(0f, -1f);
                var target = ArenaCenter + norm * (ArenaRadiusYalms - 1.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = target,
                    RadiusYalms = 3f,
                    DeadbandYalms = 1f,
                    Weight = 7f,
                    StartSec = e.StartSec,
                    EndSec = e.EndSec,
                    IsMandatory = false
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = IconDragonDive,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = target,
                    Label = "DIVEBOMB OUT",
                    ExpiresAtSec = e.EndSec
                });
                return;
            }
        }
    }
}
