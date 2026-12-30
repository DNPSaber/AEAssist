using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P5nprotocarbuncle;

/// <summary>
/// Encounter script for Abyssos: The Fifth Circle Normal (p5nprotocarbuncle, Territory 1081, CFC 872).
/// Verified against FFLogs kills 4nG7AwL6mbDWB2ZN#3 and 2xKDJ1QdpT3gfPac#4 plus Lumina data.
/// </summary>
public sealed class P5nprotocarbuncleEncounterScript : EcsEncounterModule
{
    public const string Key = "p5nprotocarbuncle";
    public const uint MapTerritoryId = 1081u;

    // Verified P5N actor data ID (P5S variant excluded).
    private const uint OidProtoCarbuncle = 0x39E6u;     // 14822: Primary boss

    // Verified P5N action IDs (Savage-exclusive IDs excluded).
    private const uint AidRubyGlowCast = 30420u;        // 5.0s boss cast shell
    private const uint AidRubyGlowRaidwide = 30421u;    // 5.0s raidwide (ER=60)
    private const uint AidUnknown76d6 = 30422u;         // Instant helper action (3x/fight)
    private const uint AidSearingRayCone = 30423u;      // 7.0s 180-deg cone (CT=13, ER=45, Omen=107)
    private const uint AidSearingRayReflected = 30424u; // 6.5s reflected cast shell (CT=6, ER=8, Omen=0)
    private const uint AidRubyReflectionLaser = 30426u; // 7.0s beam to Ruby wall (CT=6, ER=1, XA=4, Omen=409)
    private const uint AidTopazStonesCast = 30430u;     // 4.0s boss cast shell
    private const uint AidTopazStonesHelper = 30431u;   // 4.0s helper cast shell (13x/fight)
    private const uint AidTopazRayAoe = 30432u;         // 6.5s circle (CT=2, ER=4, Omen=412)
    private const uint AidUnknown76e3 = 30435u;         // Instant transition helper
    private const uint AidVenomSquallCast = 30444u;     // 5.0s combo starter shell
    private const uint AidVenomRain = 30445u;           // 5.0s spread (CT=2, ER=5, HM 376)
    private const uint AidVenomDrops = 30446u;          // 5.0s baited puddle (CT=2, ER=5, Omen=110)
    private const uint AidVenomPool = 30447u;           // 8.0s party stack (CT=2, ER=6, HM 100)
    private const uint AidCrunch = 30448u;              // 5.0s tankbuster (HM 218)
    private const uint AidToxicCrunch = 30449u;         // 5.0s poison tankbuster (HM 218)
    private const uint AidSonicHowl = 30450u;           // 5.0s raidwide (ER=60)
    private const uint AidUnknown78ea = 30954u;         // Instant transition helper
    private const uint AidAcidicSlaver = 30955u;        // 3.0s phase transition raidwide (ER=60)
    private const uint AidRubyReflectionTriResolve = 31217u;  // Instant resolve paired with 30426
    private const uint AidRubyReflectionRectResolve = 31218u; // Instant resolve paired with 30434
    private const uint AidImpactAoe = 31263u;           // 4.5s circle retained from base script (Omen=181)

    // Deliberately NOT owned so AutoHazardSensor keeps tracking valid Omen telegraphs:
    // 30434u (CT=12, ER=15, XA=15, Omen=182:er_general02f)
    // 31228u (CT=2, ER=4, Omen=413:gen_bent_5circle3_o0p)

    // Verified P5N headmarkers (all 3 markers observed in both FFLogs kills).
    private const uint IconVenomPool = 100u;            // 0x0064: 1x/fight -> 30447u stack
    private const uint IconTankbuster = 218u;           // 0x00DA: 4x/fight -> 30448u (2x) + 30449u (2x)
    private const uint IconVenomRain = 376u;            // 0x0178: 8x/fight -> 30445u spread

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P5nprotocarbuncleEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P5NProtoCarbuncle/P5NProtoCarbuncle.cs + P5N FFLogs verification
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f));
        b.Oid(OidProtoCarbuncle, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAcidicSlaver, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSonicHowl, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidToxicCrunch, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidCrunch, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRubyGlowRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ProtoCarbuncleOwnershipComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSearingRayCone, HazardShape.Cone, 45f, 1.571f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidTopazRayAoe, HazardShape.Circle, 4f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidVenomDrops, HazardShape.Circle, 5f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidImpactAoe, HazardShape.Circle, 6f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidVenomPool, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconVenomPool, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidVenomRain, 5f, suppressHeadmarkerId: IconVenomRain, defaultDurationSec: 5.0f));
    }

    private sealed class ProtoCarbuncleOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Tankbuster headmarker shared by Crunch (30448u) and Toxic Crunch (30449u).
            sink.RegisterOwnedHeadmarkerId(IconTankbuster);

            // Verified P5N cast shells and instant resolves (non-avoidable or reflection-coupled pending MapEffect logs).
            sink.RegisterOwnedActionId(AidRubyGlowCast);
            sink.RegisterOwnedActionId(AidUnknown76d6);
            sink.RegisterOwnedActionId(AidSearingRayReflected);
            sink.RegisterOwnedActionId(AidRubyReflectionLaser);
            sink.RegisterOwnedActionId(AidTopazStonesCast);
            sink.RegisterOwnedActionId(AidTopazStonesHelper);
            sink.RegisterOwnedActionId(AidUnknown76e3);
            sink.RegisterOwnedActionId(AidVenomSquallCast);
            sink.RegisterOwnedActionId(AidUnknown78ea);
            sink.RegisterOwnedActionId(AidRubyReflectionTriResolve);
            sink.RegisterOwnedActionId(AidRubyReflectionRectResolve);
        }
    }
}
