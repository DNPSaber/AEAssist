using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07titanh;

/// <summary>
/// Encounter script for The Navel (Hard) / t07titanh (Territory 293 / CFC 60).
/// Verified against CN Lumina (contiguous Hard block 1360..1366 + 1052 + reused 643),
/// planmap.lgb (LVD_MapRange_01 r=30), and preserved BMR CFC 60 semantics.
/// Strictly isolated from ex3titan (1463..1479, 0xF8u) and 4p MSQ Titan (28266..29671).
/// </summary>
public sealed class T07titanhEncounterScript : EcsEncounterModule
{
    public const string Key = "t07titanh";
    public const uint MapTerritoryId = 293u;

    // Verified origin-centered platform inside planmap.lgb LVD_MapRange_01 cylinder (0,0) r=30
    // (matches BMR CFC 60 and ex3titan on shared s1fa platform).
    public static readonly Vector2 ArenaCenterXZ = Vector2.Zero;
    public const float ArenaRadiusYalms = 25f;

    // Primary boss OID (strictly excludes ex3titan 0xF8u)
    public const uint OidTitan = 0xF7u; // 247

    // Lumina-verified t07titanh ActionIds
    public const uint AidMountainBuster = 643u;    // 0x283 instant Cone ER=16 Omen=0 (reused by Hard)
    public const uint AidBombBurst = 1052u;        // 0x41C 5.0s Circle ER=5 Omen=0
    public const uint AidRockBuster = 1360u;       // 0x550 instant Cone ER=6 Omen=0
    public const uint AidTumult = 1361u;           // 0x551 instant raidwide pulse
    public const uint AidWeightCastShell = 1362u;  // 0x552 2.0s CT=1 ER=0
    public const uint AidWeightOfTheLand = 1363u;  // 0x553 2.5s Circle ER=6 Omen=8
    public const uint AidLandslide = 1364u;        // 0x554 2.2s Rect ER=35 XA=6 Omen=9
    public const uint AidGeocrush = 1365u;         // 0x555 3.0s CT=2 ER=100 raidwide/proximity
    public const uint AidEarthenFury = 1366u;      // 0x556 instant transition raidwide

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07titanhEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));
        b.Oid(OidTitan, 10, isBoss: true);

        // Geocrush transition raidwide hint (auto-registered in OwnedActionIds by CombatHintsComponent)
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGeocrush, statusId: 0u, severity: 3, hintCode: "geocrush");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent durations aligned to CN Lumina cast100ms
        // (fixes default 4.0s durations on 1364: 2.2s, 1363: 2.5s, 1052: 5.0s)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidLandslide, HazardShape.Rect, 40.25f, 3f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.2f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidWeightOfTheLand, HazardShape.Circle, 6f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidBombBurst, HazardShape.Circle, 6.3f, 0f, 0f,
            originSource: AoeOriginSource.CastLocation, isChargeRect: false,
            defaultDurationSec: 5.0f, maxCasts: 2));

        // Untelegraphed frontal cleaves scoped strictly to t07titanh boss OID (0xF7u)
        ActivatePersistentComponent(new CleaveComponent(
            this, AidMountainBuster, HazardShape.Cone, 21.25f, 1.047f,
            activeOnlyDuringCast: false, enemyOids: [OidTitan], originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidRockBuster, HazardShape.Cone, 11.25f, 1.047f,
            activeOnlyDuringCast: false, enemyOids: [OidTitan], originAtTarget: false));

        // Verified Hard block unavoidable raidwide pulses and shell
        ActivatePersistentComponent(new TitanHardOwnershipComponent(this));
    }

    /// <summary>Registers verified t07titanh unavoidable raidwide pulses and cast shell.</summary>
    private sealed class TitanHardOwnershipComponent : EncounterComponent
    {
        public TitanHardOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTumult);
            sink.RegisterOwnedActionId(AidWeightCastShell);
            sink.RegisterOwnedActionId(AidEarthenFury);
        }
    }
}
