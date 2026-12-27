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
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-205f, 192f), new Vector2(-206.903f, 201.567f), new Vector2(-212.322f, 209.678f), new Vector2(-220.433f, 215.097f), new Vector2(-230f, 217f), new Vector2(-239.567f, 215.097f), new Vector2(-247.678f, 209.678f), new Vector2(-253.097f, 201.567f), new Vector2(-255f, 192f), new Vector2(-253.097f, 182.433f), new Vector2(-247.678f, 174.322f), new Vector2(-239.567f, 168.903f), new Vector2(-230f, 167f), new Vector2(-220.433f, 168.903f), new Vector2(-212.322f, 174.322f), new Vector2(-206.903f, 182.433f) }, new Vector2[] { new Vector2(-217.856f, 209.5f), new Vector2(-218.78f, 214.147f), new Vector2(-221.413f, 218.087f), new Vector2(-225.353f, 220.72f), new Vector2(-230f, 221.644f), new Vector2(-234.647f, 220.72f), new Vector2(-238.587f, 218.087f), new Vector2(-241.22f, 214.147f), new Vector2(-242.144f, 209.5f), new Vector2(-241.22f, 204.853f), new Vector2(-238.587f, 200.913f), new Vector2(-234.647f, 198.28f), new Vector2(-230f, 197.356f), new Vector2(-225.353f, 198.28f), new Vector2(-221.413f, 200.913f), new Vector2(-218.78f, 204.853f) }, new Vector2[] { new Vector2(-202.701f, 183.25f), new Vector2(-203.625f, 187.897f), new Vector2(-206.258f, 191.837f), new Vector2(-210.198f, 194.47f), new Vector2(-214.845f, 195.394f), new Vector2(-219.492f, 194.47f), new Vector2(-223.432f, 191.837f), new Vector2(-226.065f, 187.897f), new Vector2(-226.989f, 183.25f), new Vector2(-226.065f, 178.603f), new Vector2(-223.432f, 174.663f), new Vector2(-219.492f, 172.03f), new Vector2(-214.845f, 171.106f), new Vector2(-210.198f, 172.03f), new Vector2(-206.258f, 174.663f), new Vector2(-203.625f, 178.603f) }, new Vector2[] { new Vector2(-233.011f, 183.25f), new Vector2(-233.935f, 187.897f), new Vector2(-236.568f, 191.837f), new Vector2(-240.508f, 194.47f), new Vector2(-245.155f, 195.394f), new Vector2(-249.802f, 194.47f), new Vector2(-253.742f, 191.837f), new Vector2(-256.375f, 187.897f), new Vector2(-257.299f, 183.25f), new Vector2(-256.375f, 178.603f), new Vector2(-253.742f, 174.663f), new Vector2(-249.802f, 172.03f), new Vector2(-245.155f, 171.106f), new Vector2(-240.508f, 172.03f), new Vector2(-236.568f, 174.663f), new Vector2(-233.935f, 178.603f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A21AegisUnit/A21AegisUnit.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-205f, 192f), new Vector2(-206.903f, 201.567f), new Vector2(-212.322f, 209.678f), new Vector2(-220.433f, 215.097f), new Vector2(-230f, 217f), new Vector2(-239.567f, 215.097f), new Vector2(-247.678f, 209.678f), new Vector2(-253.097f, 201.567f), new Vector2(-255f, 192f), new Vector2(-253.097f, 182.433f), new Vector2(-247.678f, 174.322f), new Vector2(-239.567f, 168.903f), new Vector2(-230f, 167f), new Vector2(-220.433f, 168.903f), new Vector2(-212.322f, 174.322f), new Vector2(-206.903f, 182.433f) }, new Vector2[] { new Vector2(-217.856f, 209.5f), new Vector2(-218.78f, 214.147f), new Vector2(-221.413f, 218.087f), new Vector2(-225.353f, 220.72f), new Vector2(-230f, 221.644f), new Vector2(-234.647f, 220.72f), new Vector2(-238.587f, 218.087f), new Vector2(-241.22f, 214.147f), new Vector2(-242.144f, 209.5f), new Vector2(-241.22f, 204.853f), new Vector2(-238.587f, 200.913f), new Vector2(-234.647f, 198.28f), new Vector2(-230f, 197.356f), new Vector2(-225.353f, 198.28f), new Vector2(-221.413f, 200.913f), new Vector2(-218.78f, 204.853f) }, new Vector2[] { new Vector2(-202.701f, 183.25f), new Vector2(-203.625f, 187.897f), new Vector2(-206.258f, 191.837f), new Vector2(-210.198f, 194.47f), new Vector2(-214.845f, 195.394f), new Vector2(-219.492f, 194.47f), new Vector2(-223.432f, 191.837f), new Vector2(-226.065f, 187.897f), new Vector2(-226.989f, 183.25f), new Vector2(-226.065f, 178.603f), new Vector2(-223.432f, 174.663f), new Vector2(-219.492f, 172.03f), new Vector2(-214.845f, 171.106f), new Vector2(-210.198f, 172.03f), new Vector2(-206.258f, 174.663f), new Vector2(-203.625f, 178.603f) }, new Vector2[] { new Vector2(-233.011f, 183.25f), new Vector2(-233.935f, 187.897f), new Vector2(-236.568f, 191.837f), new Vector2(-240.508f, 194.47f), new Vector2(-245.155f, 195.394f), new Vector2(-249.802f, 194.47f), new Vector2(-253.742f, 191.837f), new Vector2(-256.375f, 187.897f), new Vector2(-257.299f, 183.25f), new Vector2(-256.375f, 178.603f), new Vector2(-253.742f, 174.663f), new Vector2(-249.802f, 172.03f), new Vector2(-245.155f, 171.106f), new Vector2(-240.508f, 172.03f), new Vector2(-236.568f, 174.663f), new Vector2(-233.935f, 178.603f) }])));
            b.Oid(0x2EA2u, 10, isBoss: true);
            b.SimpleAoe(20620u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 20631u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20633u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21427u, HazardShape.Cone, 30f, 0.873f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 3));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 20627u, 6f, durationSec: 5.1f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 20624u, iconId: 198u, tetherId: 0u, isTankBuster: true));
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
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-210.188f, -141.012f), new Vector2(-209.278f, -141.081f), new Vector2(-207.235f, -141.234f), new Vector2(-204.348f, -141.893f), new Vector2(-201.592f, -142.975f), new Vector2(-199.028f, -144.455f), new Vector2(-196.712f, -146.302f), new Vector2(-194.698f, -148.472f), new Vector2(-193.438f, -150.321f), new Vector2(-192.889f, -151.212f), new Vector2(-191.745f, -153.586f), new Vector2(-190.873f, -156.416f), new Vector2(-190.431f, -159.344f), new Vector2(-190.431f, -162.305f), new Vector2(-190.873f, -165.233f), new Vector2(-191.745f, -168.063f), new Vector2(-192.48f, -169.609f), new Vector2(-193.03f, -170.731f), new Vector2(-212.609f, -204.642f), new Vector2(-213.172f, -205.53f), new Vector2(-214.51f, -207.493f), new Vector2(-216.524f, -209.663f), new Vector2(-218.839f, -211.51f), new Vector2(-221.404f, -212.99f), new Vector2(-224.16f, -214.072f), new Vector2(-226.866f, -214.685f), new Vector2(-229.408f, -214.9f), new Vector2(-230.589f, -214.9f), new Vector2(-233.134f, -214.685f), new Vector2(-235.84f, -214.072f), new Vector2(-238.596f, -212.99f), new Vector2(-241.161f, -211.51f), new Vector2(-243.476f, -209.663f), new Vector2(-245.49f, -207.493f), new Vector2(-246.779f, -205.607f), new Vector2(-247.293f, -204.811f), new Vector2(-266.97f, -170.731f), new Vector2(-267.502f, -169.638f), new Vector2(-268.255f, -168.063f), new Vector2(-269.127f, -165.233f), new Vector2(-269.569f, -162.305f), new Vector2(-269.569f, -159.344f), new Vector2(-269.127f, -156.416f), new Vector2(-268.255f, -153.586f), new Vector2(-267.149f, -151.245f), new Vector2(-266.611f, -150.343f), new Vector2(-265.093f, -148.25f), new Vector2(-263.288f, -146.301f), new Vector2(-260.973f, -144.455f), new Vector2(-258.408f, -142.974f), new Vector2(-255.652f, -141.893f), new Vector2(-252.765f, -141.234f), new Vector2(-250.75f, -141.083f), new Vector2(-249.812f, -141.013f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A22SuperiorFlightUnits/A22SuperiorFlightUnits.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-210.188f, -141.012f), new Vector2(-209.278f, -141.081f), new Vector2(-207.235f, -141.234f), new Vector2(-204.348f, -141.893f), new Vector2(-201.592f, -142.975f), new Vector2(-199.028f, -144.455f), new Vector2(-196.712f, -146.302f), new Vector2(-194.698f, -148.472f), new Vector2(-193.438f, -150.321f), new Vector2(-192.889f, -151.212f), new Vector2(-191.745f, -153.586f), new Vector2(-190.873f, -156.416f), new Vector2(-190.431f, -159.344f), new Vector2(-190.431f, -162.305f), new Vector2(-190.873f, -165.233f), new Vector2(-191.745f, -168.063f), new Vector2(-192.48f, -169.609f), new Vector2(-193.03f, -170.731f), new Vector2(-212.609f, -204.642f), new Vector2(-213.172f, -205.53f), new Vector2(-214.51f, -207.493f), new Vector2(-216.524f, -209.663f), new Vector2(-218.839f, -211.51f), new Vector2(-221.404f, -212.99f), new Vector2(-224.16f, -214.072f), new Vector2(-226.866f, -214.685f), new Vector2(-229.408f, -214.9f), new Vector2(-230.589f, -214.9f), new Vector2(-233.134f, -214.685f), new Vector2(-235.84f, -214.072f), new Vector2(-238.596f, -212.99f), new Vector2(-241.161f, -211.51f), new Vector2(-243.476f, -209.663f), new Vector2(-245.49f, -207.493f), new Vector2(-246.779f, -205.607f), new Vector2(-247.293f, -204.811f), new Vector2(-266.97f, -170.731f), new Vector2(-267.502f, -169.638f), new Vector2(-268.255f, -168.063f), new Vector2(-269.127f, -165.233f), new Vector2(-269.569f, -162.305f), new Vector2(-269.569f, -159.344f), new Vector2(-269.127f, -156.416f), new Vector2(-268.255f, -153.586f), new Vector2(-267.149f, -151.245f), new Vector2(-266.611f, -150.343f), new Vector2(-265.093f, -148.25f), new Vector2(-263.288f, -146.301f), new Vector2(-260.973f, -144.455f), new Vector2(-258.408f, -142.974f), new Vector2(-255.652f, -141.893f), new Vector2(-252.765f, -141.234f), new Vector2(-250.75f, -141.083f), new Vector2(-249.812f, -141.013f) }])));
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
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(200f, -100f), 29.5f, 0f, new Vector2(200f, -100f), 6.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A23HeavyArtilleryUnit/A23HeavyArtilleryUnit.cs
            b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(200f, -100f), 29.5f, 0f, new Vector2(200f, -100f), 6.5f, 0f));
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
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 4f, actionId: 20482u, iconId: 230u, tetherId: 0u, isTankBuster: true));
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
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2E83u, 10, isBoss: true);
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
