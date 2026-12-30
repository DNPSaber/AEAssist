using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D20lostcityofamdapor;

/// <summary>
/// Encounter script for The Lost City of Amdapor (d20lostcityofamdapor, Territory 363, CFC 22).
/// Verified against CN Lumina (941, 1848, 1882..1904, statuses 19/275), planmap.lgb LVD_maprange_02,
/// and BMR CFC 22. Strictly isolated from hard mode d12lostcityofamdaporhard (T519 / C140).
/// </summary>
public sealed class D20lostcityofamdaporEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d20lostcityofamdapor";
    public const uint MapTerritoryId = 363u;

    public const uint OidDecayingGourmand = 0xA80u;
    public const uint OidArioch = 0xA8Du;
    public const uint OidDiabolos = 0xA7Cu;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D20lostcityofamdaporEncounterScript()
    {
        RegisterBoss(new D201DecayingGourmandModule(), [OidDecayingGourmand]);
        RegisterBoss(new D202AriochModule(), [OidArioch]);
        RegisterBoss(new D203DiabolosModule(), [OidDiabolos]);
    }

    private sealed class D201DecayingGourmandModule : EcsEncounterModule
    {
        // Verified inside planmap.lgb MR 4639200 ((101.46, -25.94), hw=26.65, hl=26.85).
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(100f, -18f), 24f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D201DecayingGourmandModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D20LostCityOfAmdapor/D201DecayingGourmand.cs
            b.BaseArena(BaseBounds);
            b.Oid(OidDecayingGourmand, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 275u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 19u, severity: 4, hintCode: "cleanse");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina: 1848u cast=2.0s CT=4 ta=false -> SourceActor; 941u cast=2.5s CT=2 ta=true -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1848u, HazardShape.Rect, 5.85f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 941u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
        }
    }

    private sealed class D202AriochModule : EcsEncounterModule
    {
        // Verified inside planmap.lgb MR 4639204 ((-19.71, 70.34), hw=24.3, hl=26.9).
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(-18f, 72f), 20f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D202AriochModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D20LostCityOfAmdapor/D202Arioch.cs
            b.BaseArena(BaseBounds);
            b.Oid(OidArioch, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1902u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina: all three ta=false -> SourceActor with exact castSec.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1904u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1903u, HazardShape.Cone, 16f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1898u, HazardShape.Cone, 11f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            // Scoped 1900u cleave to OidArioch so adds cannot emit fake 16y cones.
            ActivatePersistentComponent(new CleaveComponent(this, 1900u, HazardShape.Cone, 16f, 1.047f, activeOnlyDuringCast: false, enemyOids: [OidArioch], originAtTarget: false));
        }
    }

    private sealed class D203DiabolosModule : EcsEncounterModule
    {
        // Verified inside planmap.lgb MR 4639214 ((-1.17, -1.11), hw=25.35, hl=26.9).
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D203DiabolosModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D20LostCityOfAmdapor/D203Diabolos.cs
            b.BaseArena(BaseBounds);
            b.Oid(OidDiabolos, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1893u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 1884u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1884u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 1883u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina: 1895u cast=3.0s CT=2 ta=true -> CastLocation; 1894u cast=4.0s CT=2 ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1895u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1894u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2699u, dropActionId: 0u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: 1890u, iconId: 1u, tetherId: 0u, isTankBuster: false, centerAtTarget: true));
            // Scoped 1882u cleave to OidDiabolos so doors/adds cannot emit fake 10.5y cones.
            ActivatePersistentComponent(new CleaveComponent(this, 1882u, HazardShape.Cone, 10.5f, 1.047f, activeOnlyDuringCast: false, enemyOids: [OidDiabolos], originAtTarget: false));
        }
    }
}
