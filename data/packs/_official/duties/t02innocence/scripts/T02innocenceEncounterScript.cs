using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T02innocence;

/// <summary>
/// Encounter script for The Crown of the Immaculate Normal ('t02innocence', Territory 846, CFC 666).
/// Verified against Lumina sqpack (Normal trial range, 18060-18066, 14588), planmap.lgb (Cylinder r=20),
/// and cross-checked against ex2innocence (replaced leaked Extreme raidwide with Normal 16067u).
/// Clean Omen AoEs (16029 Daybreak, 16058 Cross, 18064 Shackles) are intentionally left to AutoHazardSensor.
/// </summary>
public sealed class T02innocenceEncounterScript : EcsEncounterModule
{
    public const string Key = "t02innocence";
    public const uint MapTerritoryId = 846u;

    private const uint OidInnocence = 0x28FBu;

    private const uint AidReprobationGaze = 16025u;
    private const uint AidShadowreaverShell = 16026u;
    private const uint AidScoldsBridle = 16030u;
    private const uint AidRighteousBoltHint = 16031u;
    private const uint AidRighteousBoltTb = 16035u;
    private const uint AidSoulAndBody = 16049u;
    private const uint AidHolyTrinity = 16051u;
    private const uint AidWingedReprobationShort = 16056u;
    private const uint AidGodRayInner = 16062u;
    private const uint AidGodRayMid = 16063u;
    private const uint AidGodRayOuter = 16064u;
    private const uint AidShadowreaverNormal = 16067u;
    private const uint AidDropOfLight = 16069u;
    private const uint AidLightPillarStack = 16070u;
    private const uint AidLightPillarAux = 14588u;
    private const uint AidBeatificVision = 16071u;
    private const uint AidWingedReprobationLong = 16075u;
    private const uint AidFlamingRetributionMitigation = 18065u;

    private const uint IconDropOfLight = 138u;

    // Confirmed Normal cast wrappers, instant resolves, and manual Mitigation ownership (18065u).
    private static readonly uint[] OwnedShellAndMitigationIds =
    [
        16021u, 16022u, 16027u, 16028u,
        16036u, 16037u, 16038u, 16039u,
        16052u, 16053u, 16054u, 16055u,
        16057u, 16059u, 16060u, 16061u,
        16065u, 16066u, 16068u,
        AidFlamingRetributionMitigation, 18066u
    ];

    private static readonly uint[] AddOids =
    [
        0x28FCu, 0x28FDu, 0x2900u, 0x2BEEu, 0x2BEFu, 0x2902u
    ];

    public T02innocenceEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena bounds verified against planmap.lgb (TriggerBoxShapeCylinder center=(100,100) r=20).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(OidInnocence, 10, isBoss: true);

        // Explicit Lumina cast durations (fixes default 4.0s fallback truncation/inflation).
        // Beatific Vision: Lumina XA=40 (hw=20) vs BMR core hw=15f preserving outer edge safe zones.
        b.SimpleAoe(AidBeatificVision, HazardShape.Rect, 45f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);
        b.SimpleAoe(AidGodRayOuter, HazardShape.DonutSector, 20f, 10f, 0.873f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.5f);
        b.SimpleAoe(AidGodRayMid, HazardShape.DonutSector, 10f, 5f, 0.873f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.5f);
        b.SimpleAoe(AidGodRayInner, HazardShape.Cone, 5f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.5f);
        b.SimpleAoe(AidWingedReprobationLong, HazardShape.Rect, 42f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 1.5f);
        b.SimpleAoe(AidWingedReprobationShort, HazardShape.Rect, 21f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidHolyTrinity, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);

        b.CombatHint(CombatHintKind.TankBuster, actionId: AidRighteousBoltHint, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidFlamingRetributionMitigation, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidShadowreaverNormal, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidScoldsBridle, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidShadowreaverShell, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new InnocenceOwnershipComponent(this, OwnedShellAndMitigationIds));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 10f, 0f,
            actionId: AidDropOfLight, iconId: IconDropOfLight, tetherId: 0u,
            isTankBuster: false, centerAtTarget: true, defaultDurationSec: 5f));
        ActivatePersistentComponent(new LineStackComponent(
            this, 0u, AidLightPillarStack, lengthYalms: 40f, halfWidthYalms: 3f,
            durationSec: 4.7f, castActionId: AidLightPillarAux));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSoulAndBody, HazardShape.DonutSector, 20f, 15f, 0.349f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f, maxCasts: 8));
        ActivatePersistentComponent(new Gaze(this, AidReprobationGaze, invertLookAt: false));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 3f, 0f,
            actionId: AidRighteousBoltTb, iconId: 0u, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 5f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, AddOids, priority: 10));
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    /// <summary>
    /// Registers Normal-mode cast shells, instant resolves, and the Mitigation visual ActionId 18065u
    /// (CombatHintsComponent does not auto-register Mitigation hints in OwnedActionIds).
    /// </summary>
    private sealed class InnocenceOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;

        public InnocenceOwnershipComponent(EncounterModule module, uint[] actionIds)
            : base(module)
        {
            _actionIds = actionIds;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }
    }
}
