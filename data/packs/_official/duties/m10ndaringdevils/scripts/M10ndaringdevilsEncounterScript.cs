using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M10ndaringdevils;

/// <summary>
/// Encounter script for AAC Heavyweight M2 (m10ndaringdevils, Territory 1322, CFC 1070).
/// Verified against FFLogs kills jFdyL1awA97VBkYD#41 and 9w2NPhjfRVBFpb3Y#6 plus Lumina geometry.
/// Covers Red Hot (0x4B53) and Deep Blue (0x4B54) tankbusters with markers 259/344, spread 660,
/// stack 659, cone bait 664, Hot Aerial towers 46476, Sick Swell knockback 46481, Xtreme Spectacular
/// beam 46499 (XA=40 -> halfWidth 20y) and follow-up raidwides, plus Insane Air / Snaking ownership.
/// Deliberately leaves Omen-backed auto-sensed actions (46495, 46496, 47247) out of ownership.
/// </summary>
public sealed class M10ndaringdevilsEncounterScript : EcsEncounterModule
{
    public const string Key = "m10ndaringdevils";
    public const uint MapTerritoryId = 1322u;

    // Actor DataIds (verified in both FFLogs M10N kills).
    public const uint OidRedHot = 0x4B53u;
    public const uint OidDeepBlue = 0x4B54u;
    public const uint OidXtremeAether = 0x4B55u;
    public const uint OidXtremeBros = 0x4BDEu;

    // Orchestration & instant ActionIds (verified in FFLogs M10N kills + Lumina).
    public const uint AidUnknownB578 = 46456u;
    public const uint AidUnknownB579 = 46457u;
    public const uint AidEpicBrotherhoodRed = 46458u;
    public const uint AidEpicBrotherhoodBlue = 46459u;
    public const uint AidUnknownB57C = 46460u;
    public const uint AidUnknownB57D = 46461u;

    public const uint AidFiresnaking = 46462u;
    public const uint AidWatersnaking = 46463u;
    public const uint AidHotImpact = 46464u;
    public const uint AidDeepImpact = 46465u;
    public const uint AidDiversDareRed = 46466u;
    public const uint AidDiversDareBlue = 46467u;

    public const uint AidAlleyOopInfernoCast = 46470u;
    public const uint AidAlleyOopInfernoAoe = 46471u;
    public const uint AidPyrotationCast = 46472u;
    public const uint AidPyrotationResolve = 46473u;
    public const uint AidHotAerialCast = 46474u;
    public const uint AidHotAerialInstant = 46475u;
    public const uint AidHotAerialTower = 46476u;
    public const uint AidCutbackBlazeCast = 46478u;
    public const uint AidCutbackBlazeResolve = 46479u;

    public const uint AidSickSwellCast = 46480u;
    public const uint AidSickSwellKb = 46481u;
    public const uint AidSickestTakeOffCast = 46482u;
    public const uint AidSickestTakeOffRect = 46483u;
    public const uint AidDeepVarialCone = 46488u;
    public const uint AidAlleyOopMaelstromCast = 46494u;

    public const uint AidXtremeSpectacularCastRed = 46497u;
    public const uint AidXtremeSpectacularCastBlue = 46498u;
    public const uint AidXtremeSpectacularBeam = 46499u;
    public const uint AidXtremeSpectacularPulse = 46555u;
    public const uint AidXtremeSpectacularFinale = 47049u;

    public const uint AidBlastingSnapCast = 46503u;
    public const uint AidPlungingSnapCast = 46504u;
    public const uint AidBlastingSnapCone = 46505u;
    public const uint AidPlungingSnapCone = 46506u;
    public const uint AidSteamBurst = 46507u;

    public const uint AidInsaneAirRedCast1 = 47251u;
    public const uint AidInsaneAirBlueCast1 = 47252u;
    public const uint AidInsaneAirRedCast2 = 47253u;
    public const uint AidInsaneAirBlueCast2 = 47254u;

    // HeadmarkerIds (verified in both FFLogs M10N kills).
    public const uint IconHotImpact = 259u;
    public const uint IconDeepImpact = 344u;
    public const uint IconAlleyOopInferno = 660u;
    public const uint IconPyrotation = 659u;
    public const uint IconCutbackBlaze = 664u;
    public const uint IconInsaneAirBlue = 635u;
    public const uint IconInsaneAirRed = 636u;
    public const uint IconInsaneAirArrow1 = 651u;
    public const uint IconInsaneAirMark1 = 661u;
    public const uint IconInsaneAirMark2 = 662u;
    public const uint IconInsaneAirArrow2 = 665u;

    // TetherIds (verified in both FFLogs M10N kills).
    public const uint TetherSickSwell = 372u;
    public const uint TetherWatersnaking = 380u;
    public const uint TetherFiresnaking = 381u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M10ndaringdevilsEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M10NDaringDevils/M10NDaringDevils.cs + FFLogs M10N kills + Lumina.
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(OidRedHot, 10, isBoss: true);
        b.Oid(OidDeepBlue, 10, isBoss: true);
        // 46499 (Xtreme Spectacular, 7.1s cast, XA=40 -> halfWidth 20f) is registered via SimpleAoeComponent below.
        b.SimpleAoe(AidSickestTakeOffRect, HazardShape.Rect, 50f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidDeepVarialCone, HazardShape.Cone, 60f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidSteamBurst, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidXtremeSpectacularBeam, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidXtremeSpectacularPulse, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidXtremeSpectacularFinale, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFiresnaking, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidWatersnaking, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiversDareBlue, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiversDareRed, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, IconPyrotation, AidPyrotationResolve, 6f, durationSec: 5f));
        ActivatePersistentComponent(new KnockbackComponent(this, AidSickSwellKb, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new TowerComponent(this, AidHotAerialTower, defaultRadiusYalms: 6f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidAlleyOopInfernoAoe, 5f, suppressHeadmarkerId: IconAlleyOopInferno));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.524f, actionId: AidCutbackBlazeResolve, iconId: IconCutbackBlaze, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: AidDeepImpact, iconId: IconDeepImpact, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: AidHotImpact, iconId: IconHotImpact));
        // Lumina 46499: CastType=12, EffectRange=50, XAxisModifier=40 -> halfWidth 20f (was 18f), 7.1s cast.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidXtremeSpectacularBeam,
            HazardShape.Rect,
            50f,
            20f,
            0f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 7.1f));
        ActivatePersistentComponent(new DaringDevilsOwnershipComponent(this));
    }

    /// <summary>
    /// Registers verified M10N orchestration/instant ActionIds, Insane Air / Snaking headmarkers,
    /// and tethers 372/380/381 to prevent AutoHazardSensor from emitting spurious 5y circles or 4y walls.
    /// Deliberately excludes Omen-backed auto-sensed actions 46495, 46496, and 47247.
    /// </summary>
    private sealed class DaringDevilsOwnershipComponent : EncounterComponent
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public DaringDevilsOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidUnknownB578);
            sink.RegisterOwnedActionId(AidUnknownB579);
            sink.RegisterOwnedActionId(AidEpicBrotherhoodRed);
            sink.RegisterOwnedActionId(AidEpicBrotherhoodBlue);
            sink.RegisterOwnedActionId(AidUnknownB57C);
            sink.RegisterOwnedActionId(AidUnknownB57D);
            sink.RegisterOwnedActionId(AidAlleyOopInfernoCast);
            sink.RegisterOwnedActionId(AidPyrotationCast);
            sink.RegisterOwnedActionId(AidHotAerialCast);
            sink.RegisterOwnedActionId(AidHotAerialInstant);
            sink.RegisterOwnedActionId(AidCutbackBlazeCast);
            sink.RegisterOwnedActionId(AidSickSwellCast);
            sink.RegisterOwnedActionId(AidSickestTakeOffCast);
            sink.RegisterOwnedActionId(AidAlleyOopMaelstromCast);
            sink.RegisterOwnedActionId(AidXtremeSpectacularCastRed);
            sink.RegisterOwnedActionId(AidXtremeSpectacularCastBlue);
            sink.RegisterOwnedActionId(AidBlastingSnapCast);
            sink.RegisterOwnedActionId(AidPlungingSnapCast);
            sink.RegisterOwnedActionId(AidBlastingSnapCone);
            sink.RegisterOwnedActionId(AidPlungingSnapCone);
            sink.RegisterOwnedActionId(AidInsaneAirRedCast1);
            sink.RegisterOwnedActionId(AidInsaneAirBlueCast1);
            sink.RegisterOwnedActionId(AidInsaneAirRedCast2);
            sink.RegisterOwnedActionId(AidInsaneAirBlueCast2);

            sink.RegisterOwnedHeadmarkerId(IconInsaneAirBlue);
            sink.RegisterOwnedHeadmarkerId(IconInsaneAirRed);
            sink.RegisterOwnedHeadmarkerId(IconInsaneAirArrow1);
            sink.RegisterOwnedHeadmarkerId(IconInsaneAirMark1);
            sink.RegisterOwnedHeadmarkerId(IconInsaneAirMark2);
            sink.RegisterOwnedHeadmarkerId(IconInsaneAirArrow2);

            sink.RegisterOwnedTetherId(TetherSickSwell);
            sink.RegisterOwnedTetherId(TetherWatersnaking);
            sink.RegisterOwnedTetherId(TetherFiresnaking);
        }
    }
}
