using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T13bahamutprime;

/// <summary>
/// Encounter script for The Final Coil of Bahamut - Turn 4 (t13bahamutprime, Territory 196 / CFC 110).
/// Evidence tier: CrossCheckedCommunity (Cactbot t13.ts + local CN Lumina Action sheet
/// + T196 planmap.lgb/bg.lgb arena prior).
/// Arena: Circle(center=(450,0), r=17.55y) derived from LVD_Boss_01 EventRanges (15..17.55y) and
/// w1b4_collision_before mesh boxes centered at (450,0).
/// Zero invented entity DataIds; all mechanics are driven by verified Action/Headmarker/Tether IDs.
/// Strictly excludes UCOB (T733, 9896..9991) and Coil T1-T5 action IDs.
/// </summary>
public sealed class T13bahamutprimeEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t13bahamutprime";
    public const uint MapTerritoryId = 196u;

    private static readonly Vector2 ArenaCenter = new(450f, 0f);
    private const float ArenaRadiusYalms = 17.55f;

    // CN Lumina verified T13 Bahamut Prime ActionIds (0xBAD..0xBC8)
    private const uint AidFlareBreath = 2989u;         // 0xBAD (instant tank cone, er=25)
    private const uint AidFlatten = 2990u;             // 0xBAE (cast=4.0s TB)
    private const uint AidMegaflareCast = 2991u;       // 0xBAF (cast=3.0s RW)
    private const uint AidMegaflareSpread = 2992u;     // 0xBB0 (instant spread, er=5)
    private const uint AidMegaflarePuddle = 2993u;     // 0xBB1 (cast=3.0s, ct=2, r=100, er=6, ta=true, omen=64)
    private const uint AidMegaflareShare = 2994u;      // 0xBB2 (HM 0x0027 / 39u, er=5 stack)
    private const uint AidMegaflareTower = 2995u;      // 0xBB3 (cast=4.0s, ct=2, r=100, er=3, ta=true, omen=65)
    private const uint AidMegaflareBlast = 2996u;      // 0xBB4 (instant raidwide, er=80)
    private const uint AidEarthShakerInit = 2997u;     // 0xBB5
    private const uint AidEarthShaker1 = 2998u;        // 0xBB6 (ct=3, r=0, er=60)
    private const uint AidEarthShaker2 = 2999u;        // 0xBB7 (ct=3, r=0, er=60)
    private const uint AidEarthShaker3 = 3000u;        // 0xBB8 (ct=3, r=0, er=60)
    private const uint AidGigaflarePhase = 3001u;      // 0xBB9 (cast=5.0s RW)
    private const uint AidGigaflareLong = 3002u;       // 0xBBA (cast=10.0s RW)
    private const uint AidFlareStarCast = 3003u;       // 0xBBB (cast=3.0s RW)
    private const uint AidFlareStarHit = 3004u;        // 0xBBC (instant orb hit, er=5)
    private const uint AidRageOfBahamut = 3005u;       // 0xBBD (cast=4.0s RW)
    private const uint AidMegaflareDive = 3008u;       // 0xBC0 (cast=5.0s, ct=4, r=0, er=60, xa=12)
    private const uint AidTeraflare = 3009u;           // 0xBC1 (cast=20.0s transition RW)
    private const uint AidAkhMornCast = 3010u;         // 0xBC2 (cast=4.0s, r=100, er=4 multi-hit TB stack)
    private const uint AidAkhMornRepeat = 3011u;       // 0xBC3 (instant repeat hit, er=4)
    private const uint AidTempestWing = 3012u;         // 0xBC4 (Tether 0x0004 / 4u)
    private const uint AidHeatLightning = 3014u;       // 0xBC6 (er=15, xa=11)
    private const uint AidDoubleDive = 3016u;          // 0xBC8 (cast=5.0s, ct=4, r=0, er=60, xa=8)

    // Cactbot t13.ts verified headmarkers and tether
    private const uint IconMegaflareShare = 39u;       // 0x0027
    private const uint IconEarthShaker = 40u;          // 0x0028
    private const uint TetherTempestWing = 4u;         // 0x0004

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T13bahamutprimeEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenter, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Megaflare ground puddles (2993: cast=3.0s, ct=2, r=100, er=6, ta=true -> CastLocation)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMegaflarePuddle, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));

        // Megaflare Dive (3008: cast=5.0s, ct=4, r=0, er=60, xa=12, ta=false -> SourceActor, hw=6)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMegaflareDive, HazardShape.Rect, 60f, 6f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));

        // Double Dive (3016: cast=5.0s, ct=4, r=0, er=60, xa=8, ta=false -> SourceActor, hw=4)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidDoubleDive, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));

        // Megaflare Towers (2995: cast=4.0s, ct=2, r=100, er=3, ta=true)
        ActivatePersistentComponent(new TowerComponent(
            this, actionId: AidMegaflareTower, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 2));

        // Megaflare Share stack (HM 0x0027 / 39u -> 2994u, er=5)
        ActivatePersistentComponent(new StackWithIconComponent(
            this, iconId: IconMegaflareShare, resolveActionId: AidMegaflareShare, radiusYalms: 5f, durationSec: 5f));

        // Akh Morn multi-hit tank stack (3010u cast=4.0s -> 3011u repeat, er=4)
        ActivatePersistentComponent(new StackWithCastComponent(
            this, actionId: AidAkhMornCast, radiusYalms: 4f, repeatActionId: AidAkhMornRepeat, repeatCount: 2, defaultDurationSec: 4f));

        // Earth Shaker (HM 0x0028 / 40u -> 2998..3000)
        ActivatePersistentComponent(new EarthShakerComponent(this));

        // Tempest Wing tether (Tether 0x0004 / 4u -> 3012u)
        ActivatePersistentComponent(new TempestWingTetherComponent(this));

        // Hints (auto-registered in CombatHintsComponent)
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidFlatten, StatusId = 0u, Severity = 4, HintCode = "tankbuster_flatten" },
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidAkhMornCast, StatusId = 0u, Severity = 5, HintCode = "tankbuster_akhmorn" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidMegaflareCast, StatusId = 0u, Severity = 4, HintCode = "raidwide_megaflare" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidGigaflarePhase, StatusId = 0u, Severity = 5, HintCode = "raidwide_gigaflare" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidGigaflareLong, StatusId = 0u, Severity = 5, HintCode = "raidwide_gigaflare" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidFlareStarCast, StatusId = 0u, Severity = 3, HintCode = "raidwide_flarestar" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidRageOfBahamut, StatusId = 0u, Severity = 4, HintCode = "raidwide_rage" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidTeraflare, StatusId = 0u, Severity = 5, HintCode = "raidwide_teraflare" },
        ]));

        // Explicit ownership for instant/auxiliary actions verified in CN Lumina
        ActivatePersistentComponent(new InstantActionsOwnershipComponent(this));
    }

    private sealed class InstantActionsOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlareBreath);
            sink.RegisterOwnedActionId(AidMegaflareSpread);
            sink.RegisterOwnedActionId(AidMegaflareBlast);
            sink.RegisterOwnedActionId(AidFlareStarHit);
            sink.RegisterOwnedActionId(AidHeatLightning);
        }
    }

    /// <summary>Tracks Earth Shaker headmarkers (HM 40 / 0x0028 -> 2997..3000) as cone baits away from party.</summary>
    private sealed class EarthShakerComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxMarks = 4;
        private const float ConeRangeYalms = 60f;
        private const float ConeHalfAngleRad = 0.262f;

        private struct Entry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxMarks];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconEarthShaker);
            sink.RegisterOwnedActionId(AidEarthShakerInit);
            sink.RegisterOwnedActionId(AidEarthShaker1);
            sink.RegisterOwnedActionId(AidEarthShaker2);
            sink.RegisterOwnedActionId(AidEarthShaker3);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconEarthShaker || targetEntityId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == targetEntityId)
                {
                    _entries[i].StartSec = nowSec;
                    _entries[i].EndSec = nowSec + 6f;
                    return;
                }
            }
            if (_count < MaxMarks)
                _entries[_count++] = new Entry { TargetId = targetEntityId, StartSec = nowSec, EndSec = nowSec + 6f };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidEarthShaker1 or AidEarthShaker2 or AidEarthShaker3)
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
            var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenter;
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (!world.TryFindActor(e.TargetId, out var tgt) || tgt.IsDead)
                    continue;
                if (tgt.EntityId == selfId)
                {
                    var outDir = tgt.PosXZ - ArenaCenter;
                    var norm = outDir.LengthSquared() > 0.01f ? Vector2.Normalize(outDir) : new Vector2(1f, 0f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = ArenaCenter + norm * (ArenaRadiusYalms - 1.5f),
                        RadiusYalms = 3f,
                        DeadbandYalms = 1f,
                        Weight = 7f,
                        StartSec = e.StartSec,
                        EndSec = e.EndSec,
                        IsMandatory = false
                    });
                    continue;
                }
                var facing = MechanicsMath.FacingBetween(origin, tgt.PosXZ);
                sink.SubmitHazard(HazardSpec.Cone(
                    origin, facing, ConeRangeYalms, ConeHalfAngleRad,
                    e.StartSec, e.EndSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: tgt.EntityId,
                    id: AidEarthShaker1 ^ unchecked((uint)tgt.EntityId),
                    actionId: AidEarthShaker1));
            }
        }
    }

    /// <summary>Tracks Tempest Wing tethers (Tether 4 / 0x0004 -> 3012u).</summary>
    private sealed class TempestWingTetherComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxTethers = 4;

        private struct Entry
        {
            public ulong SourceId;
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxTethers];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherTempestWing);
            sink.RegisterOwnedActionId(AidTempestWing);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherTempestWing)
                return;
            var playerCandidate = source.EntityId != 0UL ? source.EntityId : tether.TargetEntityId;
            if (playerCandidate == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].SourceId == source.EntityId && _entries[i].TargetId == tether.TargetEntityId)
                {
                    _entries[i].StartSec = nowSec;
                    _entries[i].EndSec = nowSec + 10f;
                    return;
                }
            }
            if (_count < MaxTethers)
                _entries[_count++] = new Entry { SourceId = source.EntityId, TargetId = tether.TargetEntityId, StartSec = nowSec, EndSec = nowSec + 10f };
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherTempestWing)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if ((source.EntityId == 0UL || _entries[i].SourceId == source.EntityId)
                    && (tether.TargetEntityId == 0UL || _entries[i].TargetId == tether.TargetEntityId))
                {
                    _entries[i] = _entries[--_count];
                    _entries[_count] = default;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTempestWing)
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
                if (e.SourceId == selfId || e.TargetId == selfId)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = AidTempestWing,
                        Kind = RadarMarkerKind.TextHint,
                        PosXZ = world.Player.PosXZ,
                        Label = "TEMPEST TETHER",
                        ExpiresAtSec = e.EndSec
                    });
                }
            }
        }
    }
}
