using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06sophia;

/// <summary>
/// Encounter script for Containment Bay P1T6 (Sophia Normal), duty 't06sophia' (Territory 576, CFC 183).
/// Verified against CN Lumina Excel (6505-6535, 6792, Status 680) and T576 planmap.lgb EventRange 6541238.
/// Strictly excludes EX6 Sophia (OID 0x1791, 6572-6594, 6790-6791) and Sophia Unreal (32172-32188).
/// </summary>
public sealed class T06sophiaEncounterScript : EcsEncounterModule
{
    public const string Key = "t06sophia";
    public const uint MapTerritoryId = 576u;

    private const uint OidSophia = 0x178Au;

    private const uint AidQuasarShell = 6510u;
    private const uint AidThunderIII = 6514u;
    private const uint AidAeroIII = 6515u;
    private const uint AidThunderII = 6516u;
    private const uint AidRadiantGaze = 6521u;
    private const uint AidCureII = 6522u;
    private const uint AidMagicalLance = 6523u;
    private const uint AidRingOfPain = 6524u;
    private const uint AidVerticalParry = 6525u;
    private const uint AidLateralParry = 6526u;
    private const uint AidCloudyHeavens = 6528u;
    private const uint AidScalesOfWisdom = 6529u;
    private const uint AidLightDew = 6530u;
    private const uint AidOnrush = 6533u;
    private const uint AidCintamani = 6535u;
    private const uint AidQuasarMeteor = 6792u;

    private const uint SidDirectionalParry = 680u;
    private const uint EobjVoidzone = 2007449u;

    // Verified vs planmap.lgb EventRange 6541238 (center=(-0.02, 0.00), hw=20.7, hl=15.75).
    private static readonly ArenaBoundsSpec SophiaArena =
        ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 15f, 0f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06sophiaEncounterScript()
        : base(SophiaArena)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(SophiaArena);
        b.Oid(OidSophia, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Thunder III (donut): ct=5, ER=15 (+5y hitbox = 20f outer, 5f inner), castSec=3.0, omen=124.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidThunderIII,
            HazardShape.Donut,
            20f,
            5f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));

        // Aero III (point-blank circle): ct=5, ER=5 (+5y hitbox = 10f), castSec=3.0, omen=1.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidAeroIII,
            HazardShape.Circle,
            10f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));

        // Thunder II (90-degree frontal cone): ct=3, ER=15 (+5y hitbox = 20f), halfAngle=0.785, castSec=3.0, omen=4.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidThunderII,
            HazardShape.Cone,
            20f,
            0.785f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));

        // Demiurge line thrust: ct=4, ER=20 (+0.75y hitbox = 20.75f), xAxis=4 (halfWidth=2f), castSec=3.0, omen=2.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidMagicalLance,
            HazardShape.Rect,
            20.75f,
            2f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));

        // Quasar proximity meteor (Omen 27): ct=2, ER=15, targetArea=true, castSec=5.0.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidQuasarMeteor,
            HazardShape.Circle,
            15f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 5.0f));

        // Light Dew (Omen=0, ER=50 > 44y sensor blind spot): ct=4, xAxis=18 (halfWidth=9f), castSec=1.0.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidLightDew,
            HazardShape.Rect,
            55f,
            9f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 1.0f));

        // Onrush (Omen=0, ER=50 > 44y sensor blind spot): ct=4, xAxis=16 (halfWidth=8f), castSec=1.0.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidOnrush,
            HazardShape.Rect,
            55f,
            8f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 1.0f));

        ActivatePersistentComponent(new DirectionalParryComponent(this, SidDirectionalParry));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: EobjVoidzone, dropActionId: AidRingOfPain));
        ActivatePersistentComponent(new Gaze(this, AidRadiantGaze, invertLookAt: false));

        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule
                {
                    Kind = CombatHintKind.Interrupt,
                    ActionId = AidCureII,
                    Severity = 4,
                    HintCode = "interrupt"
                },
                new CombatHintRule
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionId = AidCloudyHeavens,
                    Severity = 3,
                    HintCode = "cloudy_heavens"
                }
            ]));

        ActivatePersistentComponent(new SophiaOwnershipComponent(this));
    }

    private sealed class SophiaOwnershipComponent : EncounterComponent
    {
        public SophiaOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Verified non-hazard shell, stance, and instant raidwide casts from Lumina.
            sink.RegisterOwnedActionId(AidQuasarShell);
            sink.RegisterOwnedActionId(AidVerticalParry);
            sink.RegisterOwnedActionId(AidLateralParry);
            sink.RegisterOwnedActionId(AidScalesOfWisdom);
            sink.RegisterOwnedActionId(AidCintamani);
        }
    }
}
