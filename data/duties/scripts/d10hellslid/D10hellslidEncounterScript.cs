using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D10hellslid;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 284 for duty 'd10hellslid' (Territory 742).
/// </summary>
public sealed class D10hellslidEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d10hellslid";
    public const uint MapTerritoryId = 742u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D10hellslidEncounterScript()
    {
        RegisterBoss(new D101OtakeMaruModule(), [0x20BCu]);
        RegisterBoss(new D102KamaitachiModule(), [0x20BDu]);
        RegisterBoss(new D103GenbuModule(), [0x20BFu]);
    }

    private sealed class D101OtakeMaruModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D101OtakeMaruModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-70.35f, 109.84f), new Vector2(-76.61f, 109.84f), new Vector2(-78.74f, 110.41f), new Vector2(-83.23f, 112.32f), new Vector2(-84.54f, 113.5f), new Vector2(-85.57f, 115.58f), new Vector2(-87.99f, 118.93f), new Vector2(-89.03f, 119.86f), new Vector2(-90.3f, 124.61f), new Vector2(-91.44f, 126.47f), new Vector2(-91.88f, 127.89f), new Vector2(-92.15f, 131.13f), new Vector2(-91.86f, 133.32f), new Vector2(-90.68f, 134.95f), new Vector2(-87.71f, 140.88f), new Vector2(-85.01f, 143.33f), new Vector2(-84.64f, 144f), new Vector2(-79.38f, 148.34f), new Vector2(-74.36f, 149.41f), new Vector2(-66.12f, 149.41f), new Vector2(-60.49f, 146.79f), new Vector2(-57.53f, 144.3f), new Vector2(-54.8f, 141.11f), new Vector2(-51.35f, 135.68f), new Vector2(-50.81f, 133.44f), new Vector2(-50.98f, 128.55f), new Vector2(-51.8f, 124.49f), new Vector2(-54.91f, 119.09f), new Vector2(-55.54f, 117.02f), new Vector2(-57.4f, 114.87f), new Vector2(-58.97f, 114.28f), new Vector2(-64.1f, 110.79f), new Vector2(-65.87f, 109.83f), new Vector2(-68.25f, 109.84f) }])))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D10HellsLid/D101OtakeMaru.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-70.35f, 109.84f), new Vector2(-76.61f, 109.84f), new Vector2(-78.74f, 110.41f), new Vector2(-83.23f, 112.32f), new Vector2(-84.54f, 113.5f), new Vector2(-85.57f, 115.58f), new Vector2(-87.99f, 118.93f), new Vector2(-89.03f, 119.86f), new Vector2(-90.3f, 124.61f), new Vector2(-91.44f, 126.47f), new Vector2(-91.88f, 127.89f), new Vector2(-92.15f, 131.13f), new Vector2(-91.86f, 133.32f), new Vector2(-90.68f, 134.95f), new Vector2(-87.71f, 140.88f), new Vector2(-85.01f, 143.33f), new Vector2(-84.64f, 144f), new Vector2(-79.38f, 148.34f), new Vector2(-74.36f, 149.41f), new Vector2(-66.12f, 149.41f), new Vector2(-60.49f, 146.79f), new Vector2(-57.53f, 144.3f), new Vector2(-54.8f, 141.11f), new Vector2(-51.35f, 135.68f), new Vector2(-50.81f, 133.44f), new Vector2(-50.98f, 128.55f), new Vector2(-51.8f, 124.49f), new Vector2(-54.91f, 119.09f), new Vector2(-55.54f, 117.02f), new Vector2(-57.4f, 114.87f), new Vector2(-58.97f, 114.28f), new Vector2(-64.1f, 110.79f), new Vector2(-65.87f, 109.83f), new Vector2(-68.25f, 109.84f) }])));
            b.Oid(0x20BCu, 10, isBoss: true);
            b.SimpleAoe(10181u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10178u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10175u, HazardShape.Cone, 45.6f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10174u, HazardShape.Circle, 13.6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class D102KamaitachiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D102KamaitachiModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(59f, -120f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D10HellsLid/D102Kamaitachi.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(59f, -120f), 19.5f));
            b.Oid(0x20BDu, 10, isBoss: true);
            b.SimpleAoe(9342u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10599u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10185u, HazardShape.Rect, 84.2f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10184u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10183u, HazardShape.Cone, 44.2f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10187u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 8434u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 8433u, dropActionId: 0u));
        }
    }

    private sealed class D103GenbuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D103GenbuModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(58.15f, -495.005f), new Vector2(65.85f, -495.005f), new Vector2(69.7f, -488.337f), new Vector2(77.4f, -488.337f), new Vector2(81.25f, -481.668f), new Vector2(77.4f, -475f), new Vector2(81.25f, -468.332f), new Vector2(77.4f, -461.663f), new Vector2(69.7f, -461.663f), new Vector2(65.85f, -454.995f), new Vector2(58.15f, -454.995f), new Vector2(54.3f, -461.663f), new Vector2(46.6f, -461.663f), new Vector2(42.75f, -468.332f), new Vector2(46.6f, -475f), new Vector2(42.75f, -481.668f), new Vector2(46.6f, -488.337f), new Vector2(54.3f, -488.337f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D10HellsLid/D103Genbu.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(58.15f, -495.005f), new Vector2(65.85f, -495.005f), new Vector2(69.7f, -488.337f), new Vector2(77.4f, -488.337f), new Vector2(81.25f, -481.668f), new Vector2(77.4f, -475f), new Vector2(81.25f, -468.332f), new Vector2(77.4f, -461.663f), new Vector2(69.7f, -461.663f), new Vector2(65.85f, -454.995f), new Vector2(58.15f, -454.995f), new Vector2(54.3f, -461.663f), new Vector2(46.6f, -461.663f), new Vector2(42.75f, -468.332f), new Vector2(46.6f, -475f), new Vector2(42.75f, -481.668f), new Vector2(46.6f, -488.337f), new Vector2(54.3f, -488.337f) }])));
            b.Oid(0x20BFu, 10, isBoss: true);
            b.SimpleAoe(10192u, HazardShape.Cross, 50f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10195u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10878u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 10195u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new KnockbackComponent(this, 10878u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 43u, 8f, durationSec: 3.1f, clearActionId: 10194u));
        }
    }
}
