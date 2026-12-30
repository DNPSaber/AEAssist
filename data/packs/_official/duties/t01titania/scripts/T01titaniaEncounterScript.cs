using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T01titania;

/// <summary>
/// Verified encounter script for The Dancing Plague Normal ('t01titania', T845 / CFC 657).
/// Built from local Lumina geometry, planmap.lgb, and BossModReborn CFC 657 cross-check.
/// No dedicated FFLogs normal zone exists; zero unverified MapEffect/Tether IDs are fabricated.
/// Strictly isolated from Ex1 Titania (T858) IDs (15657-15693, 16258, 16610, 16926).
/// </summary>
public sealed class T01titaniaEncounterScript : EcsEncounterModule
{
    public const string Key = "t01titania";
    public const uint MapTerritoryId = 845u;

    // Verified T01 Normal Boss & Add OIDs (BMR CFC 657; Ex1 boss is 0x27E3u).
    public const uint OidBoss = 0x27EDu; // 10221 Titania (Normal)

    // Verified T01 Normal AoE actions with exact Lumina geometry and cast durations.
    public const uint AidPeasebombShell = 15668u;       // 5.0s, CT=1 spread cast shell (no Ex1 dupe; Ex1 uses 15679u/15669u)
    public const uint AidFrostRune = 15694u;            // 6.0s, Circle 10, Omen 58
    public const uint AidBeingMortal = 15697u;          // 12.5s, Raidwide (ER=60)
    public const uint AidPeasebombResolve = 15698u;     // 5.0s, Circle 6, Omen 0
    public const uint AidHardSwipe = 15699u;            // 4.0s, Add TankBuster (CT=1)
    public const uint AidPummel = 15700u;               // 4.0s, Add TankBuster (CT=1)
    public const uint AidLeafstormFast = 15701u;        // 3.0s, Cone 50x0.175, Omen 146
    public const uint AidPucksCaprice = 15702u;         // 4.0s, Raidwide (ER=50)
    public const uint AidPucksBreath = 15703u;          // 5.0s, Stack Circle 6, Omen 0
    public const uint AidPucksRebukeCircle = 15704u;    // 5.0s, Circle 5, Omen 109
    public const uint AidPucksRebukeKb = 15705u;        // 5.0s, radial knockback 10y, Omen 203
    public const uint AidExplosionRaidwide = 15706u;    // 4.0s, Raidwide (ER=60, T01 pair of Ex1 15686u)
    public const uint AidDivinationRune = 15707u;       // 4.0s, TB Cone 60x0.654, Omen 0, HM 230
    public const uint AidBrightSabbath = 15708u;        // 4.0s, Raidwide (ER=60)
    public const uint AidPhantomRuneOut = 15709u;       // 5.0s, Circle 10, Omen 1
    public const uint AidPhantomRuneIn = 15710u;        // 5.0s, Donut 60/5, Omen 247
    public const uint AidPeasebombLarge = 15789u;       // 5.0s, BaitAway Circle 10, Omen 0
    public const uint AidLeafstormSlow = 15875u;        // 5.0s, Cone 50x0.175, Omen 146
    public const uint AidGentleBreeze = 16259u;         // 2.5s, Rect 60x2 (fixed prior 4.0f half-width -> Lumina XAxis=4 => 2.0f)
    public const uint AidUplift = 16927u;               // 5.0s, Spread Circle 6 (fixed prior 8.0f -> Lumina ER=6)
    public const uint AidFlameHammer = 17267u;          // 0.0s, Stack Circle 6 (fixed prior 5.0f/3.0s -> ER=6, 5.5s), HM 62

    // Verified global headmarker IDs (from BMR CFC 657; shared across SE Shadowbringers duties).
    public const uint IconStack = 62u;                  // 0x003E -> 17267u Flame Hammer
    public const uint IconDivinationTb = 230u;          // 0x00E6 -> 15707u Divination Rune

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T01titaniaEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Rect 40x40 (hw=20, hl=20) verified by planmap.lgb LVD_LucKba141_GIMMICK (20x20) and LVD_maprange_01 (22x22).
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Explicit Lumina durations and widths (fixed 16259u half-width 4.0f -> 2.0f and all 4.0s defaults).
        b.SimpleAoe(AidFrostRune, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidPeasebombResolve, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidLeafstormFast, HazardShape.Cone, 50f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidPucksRebukeCircle, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidPhantomRuneOut, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidPhantomRuneIn, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidLeafstormSlow, HazardShape.Cone, 50f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidGentleBreeze, HazardShape.Rect, 60f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);

        // Combat hints (Raidwide + TankBuster).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBeingMortal, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidPummel, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidHardSwipe, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPucksCaprice, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidExplosionRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidDivinationRune, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBrightSabbath, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, AidPucksRebukeKb, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidPeasebombShell, 6f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidPucksBreath, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 10f, 0f, actionId: AidPeasebombLarge, iconId: 0u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x27F0u, 0x27F4u, 0x27EEu, 0x27F2u, 0x27EFu, 0x27F3u, 0x2878u, 0x27F1u], priority: 10));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidUplift, 6f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.654f, actionId: AidDivinationRune, iconId: IconDivinationTb, tetherId: 0u, isTankBuster: true, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconStack, AidFlameHammer, 6f, durationSec: 5.5f));
    }
}
