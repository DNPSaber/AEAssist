using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A21nophica;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 911 for duty 'a21nophica' (Territory 1118).
/// </summary>
public sealed class A21nophicaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a21nophica";
    public const uint MapTerritoryId = 1118u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A21nophicaEncounterScript()
    {
        RegisterBoss(new A24MenphinaModule(), [0x3D70u]);
        RegisterBoss(new A23HaloneModule(), [0x3DADu]);
        RegisterBoss(new A21NophicaModule(), [0x3D81u]);
        RegisterBoss(new A22AlthykNymeiaModule(), [0x3CDFu]);
    }

    private sealed class A24MenphinaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A24MenphinaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(800f, 750f), 25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A24Menphina/A24Menphina.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(800f, 750f), 25f));
            b.Oid(0x3D70u, 10, isBoss: true);
            b.SimpleAoe(31677u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31678u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31687u, HazardShape.Donut, 60f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31711u, HazardShape.Donut, 60f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31724u, HazardShape.Donut, 60f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31693u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31694u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31697u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31698u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31709u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31710u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31722u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31723u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31712u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31713u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31727u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31676u, HazardShape.Rect, 80f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31734u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31690u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32870u, HazardShape.Cone, 45f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31740u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32868u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithCastComponent(this, 33018u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 31732u, 6f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: 31737u, iconId: 412u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3E79u], priority: 10));
        }
    }

    private sealed class A23HaloneModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A23HaloneModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-700f, 600f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A23Halone/A23Halone.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-700f, 600f), 29.5f));
            b.Oid(0x3DADu, 10, isBoss: true);
            b.SimpleAoe(32070u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(32071u, HazardShape.Donut, 30f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(32072u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(32073u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(32078u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(32079u, HazardShape.Donut, 30f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(32080u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(32081u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(32087u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(32088u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(32100u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32105u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32122u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32123u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32111u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32112u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32113u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32114u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32115u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32116u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32117u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 32120u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 32102u, 6f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 32103u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new TowerComponent(this, 32943u, defaultRadiusYalms: 6f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
            ActivatePersistentComponent(new TowerComponent(this, 32944u, defaultRadiusYalms: 6f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
            ActivatePersistentComponent(new TowerComponent(this, 32945u, defaultRadiusYalms: 6f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [32094u, 32095u, 32096u, 32097u, 32098u], [24f, 18f, 12f, 6f, 0f], [30f, 24f, 18f, 12f, 6f], intervalSec: 2f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3DAEu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3DAFu], priority: 10));
        }
    }

    private sealed class A21NophicaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A21NophicaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -238f), 34f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A21Nophica/A21Nophica.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -238f), 34f));
            b.Oid(0x3D81u, 10, isBoss: true);
            b.SimpleAoe(31758u, HazardShape.Rect, 72f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31760u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31759u, HazardShape.Donut, 40f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31772u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ForcedMarchComponent(this, 3538u, backwardStatusId: 3539u, leftStatusId: 3540u, rightStatusId: 3541u, marchDistanceYalms: 4f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 31766u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 31779u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new ExaflareComponent(this, 31764u, 31765u, 5f, 5f, 1.0f, totalExplosions: 5));
        }
    }

    private sealed class A22AlthykNymeiaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A22AlthykNymeiaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(50f, -750f), 25f, 25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A22AlthykNymeia/A22AlthykNymeia.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(50f, -750f), 25f, 25f));
            b.Oid(0x3CDFu, 10, isBoss: true);
            b.StayMoveStatus(3387u, StatusFactPolarity.Pyretic);
            b.StayMoveStatus(3388u, StatusFactPolarity.Freezing);
            b.StayMoveStatus(3522u, StatusFactPolarity.Pyretic);
            b.StayMoveStatus(3523u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(31302u, HazardShape.Cone, 71f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31296u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(31297u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31303u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31299u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 31301u, 6f));
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 31305u, iconId: 0u));
            ActivatePersistentComponent(new Gaze(this, 31316u, invertLookAt: false));
            ActivatePersistentComponent(new Gaze(this, 31317u, invertLookAt: true));
            ActivatePersistentComponent(new KnockbackComponent(this, 31291u, 28f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 31292u, 28f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 31293u, 28f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 31294u, 28f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 32698u, 28f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }
}
