using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T08thornmarchh;

/// <summary>
/// Encounter script for reworked Patch 6.2 Thornmarch (Hard) (t08thornmarchh, Territory 1067, CFC 66).
/// Verified against Lumina Action data (29188-29217), T1067 planmap.lgb/bg.lgb collision geometry,
/// and BossModReborn CFC 66 reference (legacy 2.x/Extreme IDs excluded).
/// </summary>
public sealed class T08thornmarchhEncounterScript : EcsEncounterModule
{
    public const string Key = "t08thornmarchh";
    public const uint MapTerritoryId = 1067u;

    // Reworked Patch 6.2 boss DataId and Pom Bog voidzone EObj DataId.
    private const uint OidGoodKingMoggle = 0x391Cu;      // 14620: Primary boss
    private const uint EObjPomBog = 2002791u;            // Pom Bog poison puddle

    // Verified Patch 6.2 CT=1 shell casts (Lumina ChineseSimplified).
    private const uint AidDecree1 = 29188u;              // 4.0s CT=1 ER=0 decree shell
    private const uint AidDecree2 = 29189u;              // 4.0s CT=1 ER=0 decree shell
    private const uint AidDecree3 = 29190u;              // 4.0s CT=1 ER=0 decree shell
    private const uint AidMograinShell = 29191u;         // 3.0s CT=1 ER=0 shell for 29192
    private const uint AidPomMeteorShell = 29193u;       // 3.0s CT=1 ER=0 tower phase shell
    private const uint AidMogCometShell = 29198u;        // 3.0s CT=1 ER=0 shell for 29199
    private const uint AidPomStoneShell = 29200u;        // 3.0s CT=1 ER=0 shell for 29201/29202
    private const uint AidMogStone4Shell = 29203u;       // 3.0s CT=1 ER=0 shell for 29204
    private const uint AidTwinPomMeteorShell = 29205u;   // 5.0s CT=1 ER=0 shell for 29206

    // Verified Patch 6.2 mechanics (Lumina ChineseSimplified + BMR CFC 66).
    private const uint AidMograinOfDeath = 29192u;       // 6.0s CT=2 ER=6 spread
    private const uint AidMogComet = 29199u;             // 3.0s CT=2 ER=6 circle (Omen 1)
    private const uint AidPomStoneDonut = 29202u;        // 5.0s CT=10 ER=20 XA=0 donut (Omen 111: gl_sircle_2010bf, 10..20y)
    private const uint AidMogStone4 = 29204u;            // 6.0s CT=2 ER=6 party stack
    private const uint AidTwinPomMeteor = 29206u;        // 5.0s CT=2 ER=6 shared tankbuster
    private const uint AidPomBog = 29207u;               // 5.0s CT=2 ER=8 poison puddle
    private const uint AidMogCreation = 29208u;          // 3.0s CT=12 ER=50 XA=10 line AoE (Omen 2)
    private const uint AidKuponzeCharge = 29209u;        // 5.0s CT=1 tankbuster
    private const uint AidPomHolyAdd = 29210u;           // 5.0s CT=2 ER=50 raidwide
    private const uint AidPomHolyKing = 29211u;          // 5.0s CT=2 ER=50 raidwide
    private const uint AidMoggledayFever = 29213u;       // 5.0s CT=13 ER=30 120-deg cone (Omen 5)
    private const uint AidMoogleThrust = 29214u;         // 5.0s CT=1 tankbuster
    private const uint AidKuponzeSwipe = 29215u;         // 5.0s CT=13 ER=20 90-deg cone (Omen 4)
    private const uint AidSpinningMogshield = 29216u;    // 3.0s CT=2 ER=6 circle (Omen 1)
    private const uint AidMementoMoogle = 29217u;        // 6.0s CT=2 ER=50 raidwide

    // Deliberately NOT owned so AutoHazardSensor keeps tracking valid Omen 1 telegraphs:
    // - 29196u/29197u (Moogle-Go-Round: 9.0s CT=2 ER=20 Omen=1:general_1bf)
    // - 29201u (Pom Stone inner circle: 5.0s CT=2 ER=10 Omen=1:general_1bf)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T08thornmarchhEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena Circle((0,0), 21f) sits inside T1067 bg.lgb ibara perimeter (minR=24.54y) and planmap LVD_maprange_01 (r=30y).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21f));
        b.Oid(OidGoodKingMoggle, 10, isBoss: true);
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidKuponzeCharge, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPomHolyAdd, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMementoMoogle, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidMoogleThrust, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPomHolyKing, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ThornmarchOwnershipComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMogCreation, HazardShape.Rect, 50f, 5f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMogComet, HazardShape.Circle, 6f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidPomStoneDonut, HazardShape.Donut, 20f, 10f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMoggledayFever, HazardShape.Cone, 30f, 1.047f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidKuponzeSwipe, HazardShape.Cone, 20f, 0.785f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSpinningMogshield, HazardShape.Circle, 6f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SharedTankbusterComponent(
            this, 6f, actionId: AidTwinPomMeteor, iconId: 0u, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidMogStone4, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new VoidzoneComponent(
            this, 8f, entityDataId: EObjPomBog, dropActionId: AidPomBog));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidMograinOfDeath, 6f, defaultDurationSec: 6.0f));
    }

    private sealed class ThornmarchOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Verified Patch 6.2 CT=1 shell casts (no ground telegraph).
            sink.RegisterOwnedActionId(AidDecree1);
            sink.RegisterOwnedActionId(AidDecree2);
            sink.RegisterOwnedActionId(AidDecree3);
            sink.RegisterOwnedActionId(AidMograinShell);
            sink.RegisterOwnedActionId(AidPomMeteorShell);
            sink.RegisterOwnedActionId(AidMogCometShell);
            sink.RegisterOwnedActionId(AidPomStoneShell);
            sink.RegisterOwnedActionId(AidMogStone4Shell);
            sink.RegisterOwnedActionId(AidTwinPomMeteorShell);
        }
    }
}
