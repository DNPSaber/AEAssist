using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A20heavyartilleryunit;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 736 for duty 'a20heavyartilleryunit' (Territory 917).
/// </summary>
public sealed class A20heavyartilleryunitEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a20heavyartilleryunit";
    public const uint MapTerritoryId = 917u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A20heavyartilleryunitEncounterScript()
    {
        RegisterBoss(new A21AegisUnitModule(), [0x2EA2u]);
        RegisterBoss(new A20LightArtilleryUnitModule(), [0x2EE4u]);
        RegisterBoss(new A22SuperiorFlightUnitsModule(), [0x2E10u]);
        RegisterBoss(new A23HeavyArtilleryUnitModule(), [0x2E6Au]);
        RegisterBoss(new A20HeavyArtilleryUnitModule(), [0x2E83u]);
        RegisterBoss(new A24TheCompound2PModule(), [0x2EC4u]);
    }

    private sealed class A21AegisUnitModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A21AegisUnitModule()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(-230f, 192f), 25f, 0f, new Vector2(-230f, 192f), 10.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A21AegisUnit/A21AegisUnit.cs
            b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(-230f, 192f), 25f, 0f, new Vector2(-230f, 192f), 10.5f));
            b.Oid(0x2EA2u, 10, isBoss: true);
            b.SimpleAoe(21427u, HazardShape.Cone, 30f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20620u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20633u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 20627u, 6f, durationSec: 5.1f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 20624u, iconId: 198u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class A20LightArtilleryUnitModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20LightArtilleryUnitModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-230f, -15f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A20Trash/A20LightArtilleryUnit.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-230f, -15f), 24.5f, 24.5f));
            b.Oid(0x2EE4u, 10, isBoss: true);
            b.SimpleAoe(21010u, HazardShape.Rect, 70f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21007u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 21011u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 21009u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 21008u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002331u, dropActionId: 0u));
        }
    }

    private sealed class A22SuperiorFlightUnitsModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A22SuperiorFlightUnitsModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-230f, -177.956f), 39.569f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A22SuperiorFlightUnits/A22SuperiorFlightUnits.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-230f, -177.956f), 39.569f));
            b.Oid(0x2E10u, 10, isBoss: true);
            b.SimpleAoe(20410u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20416u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20408u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20403u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20401u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20402u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20413u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 27f, entityDataId: 2011259u, dropActionId: 20399u));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 20405u, lengthYalms: 80f, halfWidthYalms: 7f, durationSec: 5.3f, castActionId: 20406u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 20421u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 20411u, 6f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2010824u, dropActionId: 20409u));
        }
    }

    private sealed class A23HeavyArtilleryUnitModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A23HeavyArtilleryUnitModule()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(200f, -100f), 29.5f, 0f, new Vector2(200f, -100f), 6.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A23HeavyArtilleryUnit/A23HeavyArtilleryUnit.cs
            b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(200f, -100f), 29.5f, 0f, new Vector2(200f, -100f), 6.5f));
            b.Oid(0x2E6Au, 10, isBoss: true);
            b.SimpleAoe(20465u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20464u, HazardShape.Rect, 60f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20476u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20486u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.262f, actionId: 20484u, iconId: 172u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 4f, actionId: 20482u, iconId: 230u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class A20HeavyArtilleryUnitModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20HeavyArtilleryUnitModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A20Trash/A20HeavyArtilleryUnit.cs
            // Unbounded reason: Multi-arena corridor: 3 separate rects along X=200 (Z=-216.25/-316.532/-416.5) selected by primary.PosRot.Z
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2E83u, 10, isBoss: true);
            b.Oid(0x2E85u, 10, isBoss: true);
            b.SimpleAoe(20657u, HazardShape.Rect, 90f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class A24TheCompound2PModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A24TheCompound2PModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, -700f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A24TheCompound2P/A24TheCompound2P.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, -700f), 30f, 30f));
            b.Oid(0x2EC4u, 10, isBoss: true);
            b.SimpleAoe(20914u, HazardShape.Rect, 80f, 75f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20919u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20916u, HazardShape.Donut, 43f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20915u, HazardShape.Rect, 85f, 5.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20911u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20906u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21537u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21536u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21535u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20920u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20912u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 20918u, 6f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 20909u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 20910u, 6f));
        }
    }
}
