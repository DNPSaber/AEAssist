using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03shinryu;

/// <summary>
/// Encounter script for The Royal Menagerie Normal ('t03shinryu', Territory 679, CFC 239).
/// Verified against Lumina sqpack, planmap.lgb (3x3 breakable tile grid), and cross-checked
/// against ex3shinryu (zero Extreme-only IDs).
/// Clean Omen 1 circles (8073 Fire Arrow, 8732 Fireball, 8733 Earth Shaker) are intentionally left to AutoHazardSensor.
/// </summary>
public sealed class T03shinryuEncounterScript : EcsEncounterModule
{
    public const string Key = "t03shinryu";
    public const uint MapTerritoryId = 679u;

    private const uint OidShinryu = 0x1983u;

    private const uint AidTidalWaveKb = 8075u;
    private const uint AidHellfire = 8076u;
    private const uint AidJudgmentBolt = 8077u;
    private const uint AidDiamondDust = 8078u;
    private const uint AidEarthenFury = 8079u;
    private const uint AidAerialBlastKb = 8080u;
    private const uint AidTailSlapA = 8083u;
    private const uint AidProtostar = 8085u;
    private const uint AidMeteorImpactRaidwide = 8086u;
    private const uint AidDarkMatter = 8088u;
    private const uint AidSupernovaStack = 8090u;
    private const uint AidLightningSpread = 8092u;
    private const uint AidEarthBreathBait = 8093u;
    private const uint AidEarthBreathCone = 8094u;
    private const uint AidIcicleImpact = 8097u;
    private const uint AidBlizzard = 8098u;
    private const uint AidAkhMornTb = 8100u;
    private const uint AidGyreCharge = 8180u;
    private const uint AidBlazingMiasma = 8730u;
    private const uint AidHypernovaKb = 8984u;
    private const uint AidTailSlapB = 9130u;
    private const uint AidSplitDeckRect = 9146u;
    private const uint AidMeteorImpactProx = 9291u;
    private const uint AidDragonPalm = 9456u;

    private const uint IconEarthBreath = 23u;
    private const uint IconLightningSpread = 24u;
    private const uint IconSupernovaStack = 62u;

    private const uint TetherChains = 9u;
    private const uint StatusThinIce = 911u;

    // Verified Normal cast wrappers and instant resolves (no Extreme IDs).
    private static readonly uint[] OwnedShellActionIds =
    [
        8087u, 8089u, 8091u, 8095u, 8096u, 8099u, 8101u, 8102u, 8179u, 8729u, 8731u
    ];

    public T03shinryuEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f, 0.3f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Conservative inner safe bounds; full 3x3 breakable tile grid in planmap.lgb is 30x30.
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f, 0.3f));
        b.Oid(OidShinryu, 10, isBoss: true);

        // Explicit Lumina cast durations (fixes 4.0s default truncation/inflation).
        b.SimpleAoe(AidSplitDeckRect, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 10f);
        b.SimpleAoe(AidDragonPalm, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4f);
        b.SimpleAoe(AidTailSlapA, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidTailSlapB, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidGyreCharge, HazardShape.Rect, 100f, 30f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.3f);
        b.SimpleAoe(AidBlazingMiasma, HazardShape.Rect, 15f, 5.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidMeteorImpactProx, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);
        b.SimpleAoe(AidEarthBreathCone, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.5f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBlizzard, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidProtostar, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarkMatter, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidJudgmentBolt, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEarthenFury, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHellfire, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiamondDust, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMeteorImpactRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ShinryuOwnershipComponent(this, OwnedShellActionIds));
        // Supernova (8090): Lumina ER=8 (fixed from 7f).
        ActivatePersistentComponent(new StackWithIconComponent(this, IconSupernovaStack, AidSupernovaStack, 8f, durationSec: 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, AidAerialBlastKb, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, AidHypernovaKb, 5f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new ThinIceComponent(this, StatusThinIce, slideDistanceYalms: 30f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B14u, 0x1C83u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B13u, 0x1C86u], priority: 10));
        ActivatePersistentComponent(new TetherComponent(this, TetherChains, TetherMechanicKind.StretchTether, distanceYalms: 30f));
        ActivatePersistentComponent(new KnockbackComponent(this, AidIcicleImpact, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidIcicleImpact, HazardShape.Rect, 64.5f, 5f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f, maxCasts: 3));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B16u], priority: 10));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: AidAkhMornTb, iconId: 0u, defaultDurationSec: 4f));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Cone, 60f, 0.524f, actionId: AidEarthBreathBait, iconId: IconEarthBreath,
            tetherId: 0u, isTankBuster: false, defaultDurationSec: 9f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconLightningSpread, 5f, durationSec: 6f, clearActionId: AidLightningSpread));
        ActivatePersistentComponent(new KnockbackComponent(this, AidTidalWaveKb, 35f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    private sealed class ShinryuOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;

        public ShinryuOwnershipComponent(EncounterModule module, uint[] actionIds)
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
