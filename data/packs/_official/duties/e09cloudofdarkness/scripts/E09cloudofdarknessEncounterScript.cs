using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E09cloudofdarkness;

/// <summary>
/// Verified encounter script for Eden's Promise: Umbra Normal ('e09cloudofdarkness', T942 / CFC 749).
/// Built from local Lumina geometry, planmap.lgb arena bounds, and FFLogs v2 normal kill logs (diff=100, Zone 38 / Enc 73).
/// Strictly isolated from E9S savage-only IDs (21998-22053, 23296-23297, 23321) and Ch01 chaotic alliance raid.
/// </summary>
public sealed class E09cloudofdarknessEncounterScript : EcsEncounterModule
{
    public const string Key = "e09cloudofdarkness";
    public const uint MapTerritoryId = 942u;

    // Verified E9N Actor DataIds (FFLogs 3zvwBDynNXGaWPRr#1).
    public const uint OidBoss = 0x3056u;              // 12374 Cloud of Darkness
    public const uint OidClone = 0x3057u;             // 12375 Clone of Darkness
    public const uint OidHyperchargedCloud = 0x3058u; // 12376 Hypercharged Cloud
    public const uint OidStygianTendrils = 0x3059u;   // 12377 Stygian Tendrils (4y bramble voidzone)
    public const uint OidStygianArbor = 0x305Au;      // 12378 Stygian Arbor

    // Verified E9N Raidwide casts and instant resolve IDs.
    public const uint AidObscureWoods = 20386u;              // 5.0s, CT=2, ER=60
    public const uint AidEmptyPlane = 20422u;                // 5.0s, CT=2, ER=60
    public const uint AidDelugeOfDarkness = 20821u;          // 5.0s, CT=1 -> resolves as 20825
    public const uint AidDelugeOfDarknessResolve = 20825u;   // 0.0s, CT=2, ER=60
    public const uint AidGroundRazingBeam = 21997u;          // 5.0s, CT=1 -> resolves as 23320
    public const uint AidGroundRazingBeamResolve = 23320u;   // 0.0s, CT=2, ER=60

    // Verified E9N AoE / Tankbuster / Knockback actions.
    public const uint AidArtOfDarknessA = 21027u;            // 5.0s, CT=13, ER=60, 180 deg cone, Omen=107, VFX=186
    public const uint AidArtOfDarknessB = 21028u;            // 5.0s, CT=13, ER=60, 180 deg cone, Omen=107, VFX=185
    public const uint AidZeroFormClone = 21979u;             // 5.0s, CT=12, ER=60, XA=8 (hw=4), Omen=2
    public const uint AidAntiAirParticleBeam = 21980u;       // 5.0s, CT=2, ER=13, Omen=1
    public const uint AidWasteAway = 21982u;                 // 5.2s, CT=2, ER=50, radial KB 12y, Omen=203
    public const uint AidWideAnglePhaserWarning = 21984u;    // 6.0s, CT=1, boss warning shell for 21985
    public const uint AidWideAnglePhaser = 21985u;           // 7.6s, CT=13, ER=45, 130 deg cone, Omen=0
    public const uint AidBadVibrations = 21990u;             // 8.0s, CT=13, ER=22, 180 deg cone, Omen=107
    public const uint AidEvilSeed = 21991u;                  // 7.5s, CT=2, ER=4, Omen=181 (drops 12377)
    public const uint AidZeroFormTankbuster = 21995u;        // 4.2s, CT=12, ER=60, XA=8 (hw=4), Omen=0, HM 230
    public const uint AidWideAngleParticleBeam = 23295u;     // 5.0s, CT=13, ER=45, 130 deg cone, Omen=306

    // Verified E9N non-hazard cast shells and resolve hits.
    public const uint AidFloodOfEmptiness = 20786u;          // 5.0s, CT=1
    public const uint AidHyperchargedCondensation = 21294u;  // 3.0s, CT=1
    public const uint AidHyperchargedDispersal = 21295u;     // 0.0s, CT=1 (cloud absorbed)
    public const uint AidSummon = 21296u;                    // 3.0s, CT=1
    public const uint AidRejuvenatingBalmWarning = 21986u;   // 4.0s, CT=1
    public const uint AidRejuvenatingBalmEmpower = 21987u;   // 1.5s, CT=1
    public const uint AidWithdraw = 21988u;                  // 0.0s, CT=1 (tendrils pull)
    public const uint AidAetherosynthesis = 21989u;          // 0.0s, CT=1 (tendrils drain)
    public const uint AidParticleConcentration = 21992u;     // 3.0s, CT=1 (spawns 4 towers)
    public const uint AidParticleBeamTower = 21993u;         // 0.0s, CT=2, ER=4 (instant tower resolve)
    public const uint AidFloodOfObscurity = 22769u;          // 5.0s, CT=1

    // Verified Headmarker & Tether IDs (FFLogs 3zvwBDynNXGaWPRr#1).
    public const uint IconTendrilsPrey = 12u;                // 0x000C -> Stygian Tendrils marker (paired with TH 17)
    public const uint IconZeroFormTankbuster = 230u;         // 0x00E6 -> 21995 line tankbuster

    public const uint TetherBossLink = 1u;                   // 0x0001 -> Arbor (12378) / Cloud (12376) -> Boss (12374)
    public const uint TetherTendrilsInitial = 17u;           // 0x0011 -> Tendrils (12377) -> Player
    public const uint TetherTendrilsActive = 18u;            // 0x0012 -> Tendrils (12377) -> Player (+3.0s after TH 17)
    public const uint TetherTendrilsPull = 43u;              // 0x002B -> Tendrils (12377) -> Player (paired with DB 2386 / 21989)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E09cloudofdarknessEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Verified square arena hw=20, hl=20 from planmap.lgb LVD_zone_01 (5x5 grid of 8x8y tiles covering 80..120).
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidClone, 6, isBoss: false);
        b.Oid(OidHyperchargedCloud, 8, isBoss: false);
        b.Oid(OidStygianTendrils, 4, isBoss: false);
        b.Oid(OidStygianArbor, 5, isBoss: false);

        // Explicit Lumina cast durations (avoiding SimpleAoe 4.0s default truncation).
        // Omen-telegraphed lines 21029 (Earth-Shattering) and 23303 (Mire of Despair) use Omen=2 (general02f)
        // and are intentionally left out of ownership so AutoHazardSensor handles them natively.
        b.SimpleAoe(AidZeroFormClone, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidAntiAirParticleBeam, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBadVibrations, HazardShape.Cone, 22f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidWideAnglePhaser, HazardShape.Cone, 45f, 1.134f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.6f);
        b.SimpleAoe(AidEvilSeed, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.5f);
        b.SimpleAoe(AidWideAngleParticleBeam, HazardShape.Cone, 45f, 1.134f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidArtOfDarknessA, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidArtOfDarknessB, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidHyperchargedCloud], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: OidStygianTendrils, dropActionId: 0u));
        ActivatePersistentComponent(new KnockbackComponent(this, AidWasteAway, 12f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Rect,
            60f,
            4f,
            actionId: AidZeroFormTankbuster,
            iconId: IconZeroFormTankbuster,
            tetherId: 0u,
            isTankBuster: true,
            defaultDurationSec: 4.2f)
        {
            IconSourceDataId = OidBoss
        });
        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidGroundRazingBeam, ResolveActionId = AidGroundRazingBeamResolve, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidObscureWoods, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidEmptyPlane, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidDelugeOfDarkness, ResolveActionId = AidDelugeOfDarknessResolve, Severity = 3, HintCode = "raidwide" }
            ]));
        ActivatePersistentComponent(new CloudOfDarknessOwnershipComponent(this));
    }

    /// <summary>
    /// Claims ownership of verified non-hazard cast shells, headmarker 12 (Stygian Tendrils prey),
    /// and tethers 1/17/18/43 so AutoHazardSensor does not emit spurious 5y circles or 2y capsule walls.
    /// </summary>
    private sealed class CloudOfDarknessOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActions =
        [
            AidFloodOfEmptiness,
            AidHyperchargedCondensation,
            AidHyperchargedDispersal,
            AidSummon,
            AidWideAnglePhaserWarning,
            AidRejuvenatingBalmWarning,
            AidRejuvenatingBalmEmpower,
            AidWithdraw,
            AidAetherosynthesis,
            AidParticleConcentration,
            AidParticleBeamTower,
            AidFloodOfObscurity
        ];

        private static readonly uint[] OwnedTethers =
        [
            TetherBossLink,
            TetherTendrilsInitial,
            TetherTendrilsActive,
            TetherTendrilsPull
        ];

        public CloudOfDarknessOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedShellActions.Length; i++)
                sink.RegisterOwnedActionId(OwnedShellActions[i]);
            sink.RegisterOwnedHeadmarkerId(IconTendrilsPrey);
            for (var i = 0; i < OwnedTethers.Length; i++)
                sink.RegisterOwnedTetherId(OwnedTethers[i]);
        }
    }
}
