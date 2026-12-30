using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E10shadowkeeper;

/// <summary>
/// Encounter script for Eden's Promise: Litany (e10shadowkeeper, Territory 943, CFC 747).
/// Verified against 3 CN FFLogs v2 clears (Zone 38 / Enc 74 / diff=100), Lumina action tables, and planmap.lgb.
/// </summary>
public sealed class E10shadowkeeperEncounterScript : EcsEncounterModule
{
    public const string Key = "e10shadowkeeper";
    public const uint MapTerritoryId = 943u;

    // Actor OIDs (all 4 verified in FFLogs).
    public const uint OidSlashShadow = 0x3061u;      // 12385 Giga Slash shadow clone
    public const uint OidBoss = 0x3062u;             // 12386 Shadowkeeper (main boss)
    public const uint OidImplosionShadow = 0x3063u;  // 12387 Implosion / Barbs shadow clone
    public const uint OidShadowWarrior = 0x3064u;    // 12388 Shadow Warrior clone (tether 131 / Cloak 22235)

    // Action IDs (strictly E10N; E10S variants 22204/22207/22210/22213/22216-22219/22221-22227/22243-22244/22246/22248-22265/23308/23310/23314-23316/23335/23340-23343/23466 excluded).
    public const uint AidRightGigaSlash = 22190u;          // 6.0s, CT=13, ER=70, Omen=107
    public const uint AidRightShadowSlash = 22191u;        // 6.0s, CT=13, ER=70, Omen=107
    public const uint AidLeftGigaSlash = 22193u;           // 6.0s, CT=13, ER=70, Omen=107
    public const uint AidLeftShadowSlash = 22194u;         // 6.0s, CT=13, ER=70, Omen=107
    public const uint AidForwardImplosion = 22196u;        // 6.0s, CT=13, ER=70, Omen=107
    public const uint AidForwardShadowImplosion = 22197u;  // 6.0s, CT=13, ER=70, Omen=107
    public const uint AidBackwardImplosion = 22199u;       // 6.0s, CT=13, ER=70, Omen=107
    public const uint AidBackwardShadowImplosion = 22200u; // 6.0s, CT=13, ER=70, Omen=107
    public const uint AidDistantScream = 22214u;           // 5.5s, CT=2, ER=80, Omen=203, radial KB ~12y
    public const uint AidThroneOfShadow = 22215u;          // 6.5s, CT=2, ER=16, Omen=1
    public const uint AidShadowsEdgeHit = 22229u;          // instant, CT=12, ER=50, XA=8 (50x4y), Omen=0
    public const uint AidBarbsOfAgonyNoOmen = 22233u;      // 6.0s, CT=13, ER=70, Omen=0
    public const uint AidVoidPulse = 22238u;               // 4.0s, CT=2, ER=100 raidwide
    public const uint AidShadowyEruption = 22241u;         // 3.0s, CT=2, ER=6, Omen=1
    public const uint AidDeepshadowNova = 22247u;          // 5.5s, CT=2, ER=80 raidwide
    public const uint AidShadowsEdgeCast = 23307u;         // 4.0s, CT=1, tankbuster line shell
    public const uint AidCloakOfShadowsHit = 23313u;       // 7.5s, CT=2, ER=20, Omen=1
    public const uint AidBarbsOfAgonyOmen = 23334u;        // 6.0s, CT=13, ER=60, Omen=107
    public const uint AidUmbraSmashCast = 23467u;          // 4.0s, CT=1, multi-hit tankbuster

    // Headmarker & Tether IDs (verified in 3/3 FFLogs clears).
    public const uint IconShadowsEdge = 230u;              // 0x00E6 tank line bait (~4.30s before 22229)
    public const uint TetherShadowWarrior = 131u;          // 0x0083 12386 <-> 12388 safe clone link

    private const float HalfPi = 1.57079637f;

    // Arena: 40x40 square (80..120), consistent with BMR CFC 747, planmap.lgb 26x26 inset, and FFLogs envelopes (83.97..116.00 x 82.76..115.99).
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E10shadowkeeperEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidSlashShadow, 11, isBoss: false);
        b.Oid(OidImplosionShadow, 12, isBoss: false);
        b.Oid(OidShadowWarrior, 13, isBoss: false);

        // Explicit Lumina cast durations (fixes previous default 4.0s truncation/inflation) and 23334 ER=60.
        b.SimpleAoe(AidThroneOfShadow, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.5f);
        b.SimpleAoe(AidShadowyEruption, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidCloakOfShadowsHit, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.5f);
        b.SimpleAoe(AidBarbsOfAgonyNoOmen, HazardShape.Cone, 70f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidBarbsOfAgonyOmen, HazardShape.Cone, 60f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidLeftGigaSlash, HazardShape.Cone, 70f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidRightGigaSlash, HazardShape.Cone, 70f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidLeftShadowSlash, HazardShape.Cone, 70f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidRightShadowSlash, HazardShape.Cone, 70f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidForwardImplosion, HazardShape.Cone, 70f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidBackwardImplosion, HazardShape.Cone, 70f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidForwardShadowImplosion, HazardShape.Cone, 70f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidBackwardShadowImplosion, HazardShape.Cone, 70f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVoidPulse, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDeepshadowNova, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidUmbraSmashCast, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidShadowsEdgeCast, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Distant Scream radial knockback (~11.78y observed in FFLogs, matching 12f).
        ActivatePersistentComponent(new KnockbackComponent(this, AidDistantScream, 12f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        // Shadow's Edge line tankbuster: HM 230 -> instant 50x4y no-Omen rect 22229 cast by boss 12386 (~4.30s after marker).
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Rect,
            50f,
            4f,
            actionId: AidShadowsEdgeHit,
            iconId: IconShadowsEdge,
            isTankBuster: true,
            defaultDurationSec: 4.5f)
        {
            IconSourceDataId = OidBoss
        });
        ActivatePersistentComponent(new ShadowkeeperOwnershipComponent(this));
    }

    /// <summary>
    /// Registers verified non-hazard E10N cast shells/instant echoes and visual tether 131
    /// so AutoHazardSensor does not materialize spurious capsule walls or duplicate warnings.
    /// </summary>
    private sealed class ShadowkeeperOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActions =
        [
            22192u, 22198u, 22201u, 22202u, 22203u, 22205u, 22206u, 22208u, 22209u, 22211u, 22212u,
            22220u, 22228u, 22230u, 22231u, 22232u, 22234u, 22235u, 22237u, 22239u, 22240u, 22242u,
            22245u, 22339u, 23304u, 23309u
        ];

        public ShadowkeeperOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedShellActions.Length; i++)
                sink.RegisterOwnedActionId(OwnedShellActions[i]);
            sink.RegisterOwnedTetherId(TetherShadowWarrior);
        }
    }
}
