using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P8nhephaistos;

/// <summary>
/// Encounter script for 'p8nhephaistos' (Abyssos: The Eighth Circle Normal, T1087 / C883).
/// Grounded in live FFLogs kills (PzXNKgA6rpL21ZWC#1, LpjwzZ1f2vPcAY9Q#14) and Lumina CN rows.
/// Strictly excludes P8S Savage IDs (30992-30995, 31015, 31058-31060, 31368, 31370, 0x3AC9, 0x3AE5).
/// AutoHazardSensor retains Omen-backed Suneater circles (30965, 30966, 31053).
/// </summary>
public sealed class P8nhephaistosEncounterScript : EcsEncounterModule
{
    public const string Key = "p8nhephaistos";
    public const uint MapTerritoryId = 1087u;

    // Arena: 40x40 square centered at (100, 100); outer fire ring inflicts Burn DoT (3066).
    private static readonly ArenaBoundsSpec BaseArenaBounds =
        ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f);

    // Boss & Add DataIds (verified in FFLogs actors).
    private const uint OidHephaistos = 0x3AC5u; // 15045
    private const uint OidGorgon = 0x3AC8u;     // 15048

    // Sunforge (Serpent center line / Phoenix sides).
    private const uint AidSunforgeSerpentCast = 30956u; // 7.0s controller
    private const uint AidSunforgePhoenixCast = 30957u; // 7.0s controller
    private const uint AidRearingFang = 30958u;         // CT=12, ER=42, XA=14 -> hw=7, Omen=2, 8.0s
    private const uint AidWingsOfFlame = 30959u;        // CT=12, ER=14, XA=42 -> hw=21, Omen=2, 8.0s

    // Quadruple Flames & Suneater (30965/30966/31053 intentionally unowned for AutoHazardSensor).
    private const uint AidSuneaterController = 30960u;
    private const uint AidCornerFlameStorm = 30961u;    // CT=2, ER=60, Omen=27 (gl_shipimpact0f) proximity raidwide
    private const uint AidQuadrupleFlamesCast = 30962u;
    private const uint AidSuneaterVisualA = 30963u;
    private const uint AidSuneaterVisualB = 30964u;
    private const uint TetherFlameStorm = 5u;           // 0x0005 NPC(2000013) -> Boss

    // Volcanic Torches (3x4 grid tiles).
    private const uint AidVolcanicTorchesCast = 30967u;
    private const uint AidTorchBurn = 30968u;           // CT=12, ER=10, XA=10 -> hw=5, Omen=411, 10.0s

    // Gorgon phase.
    private const uint AidIntoTheShadows = 30971u;
    private const uint AidPetrifactionCast = 30972u;    // Gorgon 5.0s cast
    private const uint AidPetrifactionResolve = 26403u; // Instant resolve
    private const uint AidGorgonMitigation = 30973u;    // 15.0s add burn / mitigation check
    private const uint AidEktothermos = 30974u;         // 5.0s raidwide
    private const uint AidGorgonSpitShort = 30975u;     // CT=12, ER=60, XA=10 -> hw=5, Omen=2, 3.0s
    private const uint AidGorgonSpitLong = 28631u;      // CT=12, ER=60, XA=10 -> hw=5, Omen=2, 6.0s

    // Blazing Footfalls (previews 30987/30988; actual knockbacks 30989/28931).
    private const uint AidBlazingFootfallsCast = 30976u;
    private const uint AidStompImpactVisual = 30978u;
    private const uint AidStompCrushVisual = 30980u;
    private const uint AidFootfallsPreviewLine = 30987u;   // 2.5s Omen=427 knockaside preview (NOT a raidwide)
    private const uint AidFootfallsPreviewRadial = 30988u; // 2.5s Omen=422 radial knockback preview
    private const uint AidFootfallsChargeKb = 30989u;      // 0.6s CT=12 ER=42 XA=42 split left/right KB
    private const uint AidFootfallsRadialKb = 28931u;      // 0.8s CT=2 ER=60 radial KB

    // Raidwides, spread, tankbuster, transformations.
    private const uint AidGenesisOfFlame = 30981u;         // 5.0s raidwide
    private const uint AidHemitheosFlareCtrl = 30982u;     // 3.0s controller
    private const uint AidHemitheosFlareSpread = 30983u;   // 5.0s 6y spread, HM 139
    private const uint HmHemitheosFlare = 139u;            // 0x008B
    private const uint AidFlameviperTb = 30984u;           // 5.0s line TB, XA=5 -> hw=2.5, HM 230
    private const uint HmFlameviperTb = 230u;              // 0x00E6
    private const uint AidTransformA = 31051u;
    private const uint AidTransformB = 31052u;
    private const uint AidRearingRampage = 31147u;         // 5.0s raidwide

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P8nhephaistosEncounterScript()
        : base(BaseArenaBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseArenaBounds);
        b.Oid(OidHephaistos, 10, isBoss: true);

        // Omen-backed lines with verified Lumina cast durations and half-widths (XA * 0.5).
        b.SimpleAoe(AidGorgonSpitLong, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidGorgonSpitShort, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidTorchBurn, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 10.0f);
        b.SimpleAoe(AidWingsOfFlame, HazardShape.Rect, 14f, 21f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidRearingFang, HazardShape.Rect, 42f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);

        // Raidwide & mitigation hints (30961 is Omen 27 corner proximity AoE, NOT an avoidable 15y circle).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCornerFlameStorm, statusId: 0u, severity: 3, hintCode: "quadruple_flames");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRearingRampage, statusId: 0u, severity: 3, hintCode: "rearing_rampage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGenesisOfFlame, statusId: 0u, severity: 3, hintCode: "genesis_of_flame");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEktothermos, statusId: 0u, severity: 3, hintCode: "ektothermos");
        // CombatHintsComponent does not auto-own Mitigation; 30973 is also registered in P8NOwnershipComponent.
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidGorgonMitigation, statusId: 0u, severity: 3, hintCode: "gorgon_enrage");

        // Unowned on purpose: 30965 (5.0s), 30966 (2.0s), and 31053 (2.0s) are 23y Omen-1 circles
        // handled natively by AutoHazardSensor using exact spawned helper positions.
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Flameviper line TB: HM 230 confirmed on tank at begincast 30984 (5.0s, XA=5 -> hw=2.5).
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Rect,
            60f,
            2.5f,
            actionId: AidFlameviperTb,
            iconId: HmFlameviperTb,
            tetherId: 0u,
            isTankBuster: true,
            defaultDurationSec: 5.0f));

        // Hemitheos's Flare 4x spread: HM 139 confirmed on all 4 targets at begincast 30983 (5.0s, 6y).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this,
            AidHemitheosFlareSpread,
            6f,
            suppressHeadmarkerId: HmHemitheosFlare,
            defaultDurationSec: 5.0f));

        // Blazing Footfalls actual knockbacks (exact distance pending in-game verification; 15y matches observed ~15-17.5y push).
        ActivatePersistentComponent(new KnockbackComponent(
            this,
            AidFootfallsChargeKb,
            distanceYalms: 15f,
            isRadial: false,
            ignoreImmunity: false,
            isDrawIn: false,
            isSplitLeftRight: true));
        ActivatePersistentComponent(new KnockbackComponent(
            this,
            AidFootfallsRadialKb,
            distanceYalms: 15f,
            isRadial: true,
            ignoreImmunity: false,
            isDrawIn: false));

        // Prioritize Gorgon adds during Into the Shadows.
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidGorgon], priority: 10));

        // Explicit 3-bucket ownership for controller/instant/preview IDs, Mitigation visual 30973, and Tether 5.
        ActivatePersistentComponent(new P8NOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly registers controller, instant resolve, knockback preview, Mitigation visual (30973),
    /// and Quadruple Flames tether (5) IDs observed in P8N kills.
    /// Keeps 30965/30966/31053 unowned for AutoHazardSensor.
    /// </summary>
    private sealed class P8NOwnershipComponent : EncounterComponent
    {
        public P8NOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSunforgeSerpentCast);
            sink.RegisterOwnedActionId(AidSunforgePhoenixCast);
            sink.RegisterOwnedActionId(AidSuneaterController);
            sink.RegisterOwnedActionId(AidQuadrupleFlamesCast);
            sink.RegisterOwnedActionId(AidSuneaterVisualA);
            sink.RegisterOwnedActionId(AidSuneaterVisualB);
            sink.RegisterOwnedActionId(AidVolcanicTorchesCast);
            sink.RegisterOwnedActionId(AidIntoTheShadows);
            sink.RegisterOwnedActionId(AidPetrifactionCast);
            sink.RegisterOwnedActionId(AidPetrifactionResolve);
            sink.RegisterOwnedActionId(AidGorgonMitigation);
            sink.RegisterOwnedActionId(AidBlazingFootfallsCast);
            sink.RegisterOwnedActionId(AidStompImpactVisual);
            sink.RegisterOwnedActionId(AidStompCrushVisual);
            sink.RegisterOwnedActionId(AidHemitheosFlareCtrl);
            sink.RegisterOwnedActionId(AidFootfallsPreviewLine);
            sink.RegisterOwnedActionId(AidFootfallsPreviewRadial);
            sink.RegisterOwnedActionId(AidTransformA);
            sink.RegisterOwnedActionId(AidTransformB);

            sink.RegisterOwnedTetherId(TetherFlameStorm);
        }
    }
}
