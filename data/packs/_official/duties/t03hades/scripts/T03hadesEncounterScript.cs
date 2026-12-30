using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03hades;

/// <summary>
/// Encounter script for The Dying Gasp Normal ('t03hades', T847 / CFC 687).
/// Verified against offline Lumina action geometry, planmap.lgb (Circle r=20), and existing BMR baseline.
/// No independent FFLogs normal zone exists; runtime-only signals (Phase 2 square transition, unknown MapEffect/adds)
/// are intentionally left unfabricated pending combat-log-v1 confirmation.
/// Strictly isolated from EX3 Hades (T885 / CFC 693: OID 0x2C1C, actions 18342-18429/18760, tethers 96/97).
/// </summary>
public sealed class T03hadesEncounterScript : EcsEncounterModule
{
    public const string Key = "t03hades";
    public const uint MapTerritoryId = 847u;

    // Verified T03 Hades normal boss OID.
    public const uint OidBoss = 0x2949u;

    // Verified T03 Hades normal AoE ActionIds (Lumina geometries & cast durations).
    public const uint AidBadFaithA = 16715u;          // 5.0s, CT=12, rect 20x10 (XA=20), Omen=0
    public const uint AidBadFaithB = 16716u;          // 5.0s, CT=12, rect 20x10 (XA=20), Omen=0
    public const uint AidBrokenFaith = 16718u;        // 0.0s, CT=2, circle 10 (resolve after 16717 3.0s shell), Omen=0
    public const uint AidDarkEruptionCircle = 16722u; // 3.0s, CT=2, circle 6, Omen=1
    public const uint AidShadowSpreadA = 16726u;      // 3.0s, CT=13, cone 40/0.262, Omen=105
    public const uint AidShadowSpreadB = 16727u;      // 3.0s, CT=13, cone 40/0.262, Omen=105
    public const uint AidShadowStream = 16732u;       // 5.0s, CT=12, rect 100x8 (XA=16), Omen=0
    public const uint AidEchoOfTheLostA = 16739u;     // 7.0s, CT=13, cone 100/0.785, Omen=0
    public const uint AidEchoOfTheLostB = 16740u;     // 7.0s, CT=13, cone 100/0.785, Omen=0
    public const uint AidWailOfTheLostLeft = 16741u;  // 5.0s, CT=12, rect 40x20 (XA=40), Omen=229, VFX=110
    public const uint AidWailOfTheLostKb = 16743u;    // 4.0s, CT=2, ER=100, Omen=203 (knockback), VFX=112
    public const uint AidPolyominoidSigmaA = 16753u;  // 5.0s, CT=12, rect 100x8 (XA=16), Omen=0
    public const uint AidPolyominoidSigmaB = 16754u;  // 5.0s, CT=12, rect 100x8 (XA=16), Omen=0
    public const uint AidAncientAero = 17813u;        // 5.0s, CT=12, rect 40x4 (XA=8), Omen=2

    // Verified T03 Hades BaitAway / Stack / TankBuster ActionIds.
    public const uint AidDarkEruptionSpread = 16723u; // 0.0s, CT=2, circle 6, HM 139
    public const uint AidRavenousAssault = 16728u;    // 5.0s, CT=2, circle 5, tankbuster
    public const uint AidDualStrike = 16738u;         // 5.0s, CT=2, circle 5
    public const uint AidCaptivity = 16745u;          // 0.0s, CT=2, circle 8, HM 120
    public const uint AidVoiceOfUnderworld = 16751u;  // 4.0s, CT=13, cone 100/0.524, Omen=3, tankbuster
    public const uint AidNetherBlast = 16755u;        // 0.0s, CT=2, circle 6, TH 17
    public const uint AidAncientDarkness = 17811u;    // 5.0s, CT=2, circle 5
    public const uint AidAncientWater = 17812u;       // 5.0s, CT=2, circle 6 stack

    // Verified T03 Hades Raidwide hints and instant resolve ID.
    public const uint AidCauldronOfDarkness = 16730u; // 0.0s, CT=2, ER=100
    public const uint AidChorusOfTheLost = 16748u;    // 30.0s, CT=2, ER=100
    public const uint AidCaptiveLife = 16757u;        // 4.0s, CT=2, ER=100
    public const uint AidDarkErosion = 16759u;        // 3.0s, CT=1 -> resolves as 16761
    public const uint AidDarkErosionResolve = 16761u; // 0.0s, CT=2, ER=100
    public const uint AidTitanomachy = 16768u;        // 4.0s, CT=2, ER=100
    public const uint AidAncientDark = 17815u;        // 5.0s, CT=2, ER=100

    // Verified T03 Hades CT=1 non-hazard warning shells.
    public const uint AidBadFaithShellA = 16713u;     // 5.0s, CT=1, VFX=91
    public const uint AidBadFaithShellB = 16714u;     // 5.0s, CT=1, VFX=92
    public const uint AidBrokenFaithShell = 16717u;   // 3.0s, CT=1
    public const uint AidDoubleShell = 16719u;        // 3.0s, CT=1
    public const uint AidDarkEruptionShellA = 16720u; // 3.0s, CT=1
    public const uint AidDarkEruptionShellB = 16721u; // 0.0s, CT=1
    public const uint AidShadowSpreadShellA = 16724u; // 3.0s, CT=1
    public const uint AidShadowSpreadShellB = 16725u; // 0.0s, CT=1
    public const uint AidDarkErosionShellA = 16729u;  // 0.0s, CT=1
    public const uint AidShadowSpreadShellC = 16733u; // 3.0s, CT=1 (warning for Omen 105 action 16734)
    public const uint AidDualStrikeShell = 16737u;    // 5.0s, CT=1
    public const uint AidCaptivityShell = 16744u;     // 5.0s, CT=1
    public const uint AidVoiceShell = 16750u;         // 5.0s, CT=1
    public const uint AidPolyominoidShell = 16752u;   // 5.0s, CT=1
    public const uint AidCauldronShell = 16758u;      // 0.0s, CT=1
    public const uint AidDarkErosionShellB = 16760u;  // 0.0s, CT=1
    public const uint AidAncientRuinShell = 17814u;   // 0.0s, CT=1

    // Verified baseline headmarkers and tether.
    public const uint IconCaptivity = 120u;           // 0x0078 -> 16745
    public const uint IconDarkEruption = 139u;        // 0x008B -> 16723
    public const uint TetherNetherBlast = 17u;        // 0x0011 -> 16755

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03hadesEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Phase 1 circle r=20 verified by planmap.lgb (LVD_GIMMICK_01 Cylinder r=20, LVD_maprange_01 r=20.5).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default truncation/inflation).
        // Clean Omen actions 16734 (Omen=105) and 16742 (Omen=229) are intentionally left out for AutoHazardSensor.
        b.SimpleAoe(AidWailOfTheLostLeft, HazardShape.Rect, 40f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidEchoOfTheLostA, HazardShape.Cone, 100f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidEchoOfTheLostB, HazardShape.Cone, 100f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidShadowStream, HazardShape.Rect, 100f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidPolyominoidSigmaB, HazardShape.Rect, 100f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidPolyominoidSigmaA, HazardShape.Rect, 100f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidAncientAero, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBrokenFaith, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidShadowSpreadA, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidShadowSpreadB, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidDarkEruptionCircle, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidBadFaithA, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBadFaithB, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Radial knockback 16743 (Lumina Omen=203 m0295_nockback_omen01i, VFX=112, 4.0s; 15y cross-checked with EX3 18401).
        ActivatePersistentComponent(new KnockbackComponent(this, AidWailOfTheLostKb, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));

        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: AidNetherBlast, iconId: 0u, tetherId: TetherNetherBlast, isTankBuster: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: AidCaptivity, iconId: IconCaptivity, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 100f, 0.524f, actionId: AidVoiceOfUnderworld, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: AidDualStrike, iconId: 0u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: AidAncientDarkness, iconId: 0u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidAncientWater, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: AidDarkEruptionSpread, iconId: IconDarkEruption, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: AidRavenousAssault, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));

        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidCauldronOfDarkness, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidCaptiveLife, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidDarkErosion, ResolveActionId = AidDarkErosionResolve, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidChorusOfTheLost, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidTitanomachy, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidAncientDark, Severity = 3, HintCode = "raidwide" }
            ]));
        ActivatePersistentComponent(new HadesOwnershipComponent(this));
    }

    /// <summary>
    /// Claims ownership of verified Lumina CT=1 warning shells in the T03 Hades normal action block
    /// without fabricating any unverified runtime headmarker, tether, or MapEffect IDs.
    /// </summary>
    private sealed class HadesOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActions =
        [
            AidBadFaithShellA,
            AidBadFaithShellB,
            AidBrokenFaithShell,
            AidDoubleShell,
            AidDarkEruptionShellA,
            AidDarkEruptionShellB,
            AidShadowSpreadShellA,
            AidShadowSpreadShellB,
            AidDarkErosionShellA,
            AidShadowSpreadShellC,
            AidDualStrikeShell,
            AidCaptivityShell,
            AidVoiceShell,
            AidPolyominoidShell,
            AidCauldronShell,
            AidDarkErosionShellB,
            AidAncientRuinShell
        ];

        public HadesOwnershipComponent(EncounterModule module)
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
        }
    }
}
