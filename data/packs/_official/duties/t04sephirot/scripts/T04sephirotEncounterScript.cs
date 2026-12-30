using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04sephirot;

/// <summary>
/// Encounter script for Containment Bay S1T7 (t04sephirot, Territory 517, CFC 134).
/// Verified against Lumina Action data, T517 bg.lgb/planmap.lgb collision bounds (wall model r=21.15y),
/// and BossModReborn CFC 134 reference (Extreme/Unreal IDs excluded).
/// </summary>
public sealed class T04sephirotEncounterScript : EcsEncounterModule
{
    public const string Key = "t04sephirot";
    public const uint MapTerritoryId = 517u;

    // Normal-mode boss DataId (Extreme variant excluded).
    private const uint OidSephirot = 0x15B3u;            // 5555: Primary boss at (0, 0)

    // Verified Normal-mode ActionIds (CrossCheckedCommunity BMR + Lumina ChineseSimplified).
    private const uint AidChesedGevurah = 5497u;         // 5.0s CT=1 shared raidwide transition cast
    private const uint AidUnnamedOrb = 5579u;            // 5.0s CT=2 ER=5 (Omen 109: m0311sp06o0c)
    private const uint AidTripleTrial = 5850u;           // Instant CT=3 ER=14 boss cleave (+4.5y hitbox = 18.5y)
    private const uint AidChesed = 5851u;                // 4.0s CT=1 tankbuster
    private const uint AidAin = 5853u;                   // 5.0s CT=4 ER=45 XA=45 half-arena rect from boss
    private const uint AidRatzon = 5854u;                // Instant CT=2 ER=5 spread resolve (HM 70)
    private const uint AidFiendishRage = 5855u;          // Instant CT=2 ER=6 stack resolve (HM 72)
    private const uint AidDaat = 5857u;                  // 6.0s CT=2 ER=5 tankbuster bait circle
    private const uint AidFiendishWail = 5859u;          // 4.0s CT=2 ER=5 tower (Omen 65: m0117_trap_01s)
    private const uint AidEarthShaker = 5863u;           // Instant CT=3 ER=60 cone bait (HM 40)
    private const uint AidYesod = 5864u;                 // 3.0s CT=2 ER=4 circle (Omen 1: general_1bf)
    private const uint AidPillarOfMercy = 5866u;         // 4.5s CT=6 ER=5 circle + 10y radial knockback
    private const uint AidMalkuth = 5867u;               // 6.0s CT=5 ER=80 15y radial knockback
    private const uint AidEinSof = 5868u;                // 15.0s CT=5 ER=80 transition mitigation cast

    // Community-verified Normal-mode headmarkers (no FFLogs Normal Zone; pending live combat-log-v1 confirmation).
    private const uint IconEarthShaker = 40u;            // 0x28: Earth Shaker cone bait
    private const uint IconRatzon = 70u;                 // 0x46: Ratzon spread
    private const uint IconFiendishRage = 72u;           // 0x48: Fiendish Rage stack

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04sephirotEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena verified against bg.lgb a2fd_a1_wall1.mdl (Replace collision, center (0,0), r=21.15y)
        // and planmap.lgb LVD_gimmick_02 (X:[-20.01,+20.01], Z:[-20.72,+20.28]).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(OidSephirot, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidEinSof, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidChesedGevurah, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidChesed, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SephirotOwnershipComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidYesod, HazardShape.Circle, 4f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidPillarOfMercy, HazardShape.Circle, 5f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidUnnamedOrb, HazardShape.Circle, 5f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidAin, HazardShape.Rect, 49.5f, 22.5f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Cone, 60.5f, 0.262f,
            actionId: AidEarthShaker, iconId: IconEarthShaker, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 5f, 0f,
            actionId: AidDaat, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new TowerComponent(
            this, AidFiendishWail, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidMalkuth, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidPillarOfMercy, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackWithIconComponent(
            this, IconFiendishRage, AidFiendishRage, 6f, durationSec: 5.7f));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconRatzon, 5f, durationSec: 5.2f, clearActionId: AidRatzon));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidTripleTrial, HazardShape.Cone, 18.5f, 0.785f,
            activeOnlyDuringCast: false, enemyOids: [OidSephirot], originAtTarget: false));
    }

    private sealed class SephirotOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // CombatHintsComponent does not auto-register Mitigation action IDs.
            sink.RegisterOwnedActionId(AidEinSof);
        }
    }
}
