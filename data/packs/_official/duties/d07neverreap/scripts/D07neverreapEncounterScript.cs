using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07neverreap;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 33 for duty 'd07neverreap' (Territory 420).
/// </summary>
public sealed class D07neverreapEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07neverreap";
    public const uint MapTerritoryId = 420u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07neverreapEncounterScript()
    {
        RegisterBoss(new D071NunyenuncModule(), [0xF6Bu]);
        RegisterBoss(new D072CanuVanuModule(), [0xF82u]);
        RegisterBoss(new D073WaukkeonModule(), [0xF83u]);
    }

    private sealed class D071NunyenuncModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D071NunyenuncModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(53f, 241.9f), new Vector2(58.2f, 241.3f), new Vector2(61.5f, 240.1f), new Vector2(64.3f, 238.2f), new Vector2(70.2f, 231.9f), new Vector2(71.8f, 228.8f), new Vector2(73.2f, 222f), new Vector2(73.1f, 218.5f), new Vector2(69.1f, 210.7f), new Vector2(67f, 208f), new Vector2(64.3f, 205.8f), new Vector2(58.1f, 203.2f), new Vector2(53f, 202.3f), new Vector2(44.5f, 203.7f), new Vector2(40.2f, 206.7f), new Vector2(37.8f, 209.2f), new Vector2(35.4f, 213.8f), new Vector2(33.3f, 222f), new Vector2(35.9f, 231.9f), new Vector2(39.2f, 235.8f), new Vector2(46.3f, 240.5f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D07Neverreap/D071Nunyenunc.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(53f, 241.9f), new Vector2(58.2f, 241.3f), new Vector2(61.5f, 240.1f), new Vector2(64.3f, 238.2f), new Vector2(70.2f, 231.9f), new Vector2(71.8f, 228.8f), new Vector2(73.2f, 222f), new Vector2(73.1f, 218.5f), new Vector2(69.1f, 210.7f), new Vector2(67f, 208f), new Vector2(64.3f, 205.8f), new Vector2(58.1f, 203.2f), new Vector2(53f, 202.3f), new Vector2(44.5f, 203.7f), new Vector2(40.2f, 206.7f), new Vector2(37.8f, 209.2f), new Vector2(35.4f, 213.8f), new Vector2(33.3f, 222f), new Vector2(35.9f, 231.9f), new Vector2(39.2f, 235.8f), new Vector2(46.3f, 240.5f) }])));
            b.Oid(0xF6Bu, 10, isBoss: true);
            b.SimpleAoe(3885u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xF81u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xF80u], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 3883u, HazardShape.Rect, 8.8f, 1.5f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D072CanuVanuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D072CanuVanuModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(170f, 10.1f), new Vector2(177.4f, 8.2f), new Vector2(183.3f, 3.9f), new Vector2(187.4f, 0.2f), new Vector2(188.9f, -3.2f), new Vector2(190.1f, -10.2f), new Vector2(189.7f, -13.7f), new Vector2(187.9f, -18.5f), new Vector2(185.4f, -22.8f), new Vector2(175.8f, -28f), new Vector2(173f, -28.8f), new Vector2(170f, -28.7f), new Vector2(167f, -28.9f), new Vector2(165.7f, -27.9f), new Vector2(162.9f, -27.2f), new Vector2(158.9f, -25.3f), new Vector2(155.4f, -22.2f), new Vector2(152.9f, -18.2f), new Vector2(152.2f, -15.1f), new Vector2(151.3f, -13.6f), new Vector2(151.2f, -7f), new Vector2(151.3f, -5.2f), new Vector2(153.8f, -0.6f), new Vector2(154.8f, 3.2f), new Vector2(156f, 4.6f), new Vector2(159.1f, 6.9f), new Vector2(168.1f, 10.1f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D07Neverreap/D072CanuVanu.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(170f, 10.1f), new Vector2(177.4f, 8.2f), new Vector2(183.3f, 3.9f), new Vector2(187.4f, 0.2f), new Vector2(188.9f, -3.2f), new Vector2(190.1f, -10.2f), new Vector2(189.7f, -13.7f), new Vector2(187.9f, -18.5f), new Vector2(185.4f, -22.8f), new Vector2(175.8f, -28f), new Vector2(173f, -28.8f), new Vector2(170f, -28.7f), new Vector2(167f, -28.9f), new Vector2(165.7f, -27.9f), new Vector2(162.9f, -27.2f), new Vector2(158.9f, -25.3f), new Vector2(155.4f, -22.2f), new Vector2(152.9f, -18.2f), new Vector2(152.2f, -15.1f), new Vector2(151.3f, -13.6f), new Vector2(151.2f, -7f), new Vector2(151.3f, -5.2f), new Vector2(153.8f, -0.6f), new Vector2(154.8f, 3.2f), new Vector2(156f, 4.6f), new Vector2(159.1f, 6.9f), new Vector2(168.1f, 10.1f) }])));
            b.Oid(0xF82u, 10, isBoss: true);
            b.SimpleAoe(4985u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(4111u, HazardShape.Cone, 10.6f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 273u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 4112u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xEC8u], priority: 10));
        }
    }

    private sealed class D073WaukkeonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D073WaukkeonModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(172f, -322f), new Vector2(179.7f, -323.9f), new Vector2(181.4f, -324.8f), new Vector2(185.5f, -328.9f), new Vector2(187.2f, -329.8f), new Vector2(189.2f, -333f), new Vector2(190.6f, -336.3f), new Vector2(190.8f, -340f), new Vector2(191.9f, -343.3f), new Vector2(191.3f, -345f), new Vector2(191.7f, -346.7f), new Vector2(188.9f, -351.2f), new Vector2(188.8f, -352.8f), new Vector2(187.2f, -353.8f), new Vector2(186.5f, -355.2f), new Vector2(180.4f, -359.5f), new Vector2(177.7f, -360.7f), new Vector2(174.8f, -360.8f), new Vector2(173.4f, -361.4f), new Vector2(172f, -361f), new Vector2(170.5f, -362.7f), new Vector2(167.5f, -361.9f), new Vector2(165f, -360f), new Vector2(163.5f, -359.7f), new Vector2(160.8f, -358.4f), new Vector2(157.3f, -355.3f), new Vector2(153.6f, -349.9f), new Vector2(152.6f, -346.7f), new Vector2(151.2f, -339.4f), new Vector2(152.5f, -337.9f), new Vector2(152.5f, -335.9f), new Vector2(154.2f, -332.5f), new Vector2(159f, -326.4f), new Vector2(160.5f, -325.1f), new Vector2(164.2f, -323.6f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D07Neverreap/D073Waukkeon.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(172f, -322f), new Vector2(179.7f, -323.9f), new Vector2(181.4f, -324.8f), new Vector2(185.5f, -328.9f), new Vector2(187.2f, -329.8f), new Vector2(189.2f, -333f), new Vector2(190.6f, -336.3f), new Vector2(190.8f, -340f), new Vector2(191.9f, -343.3f), new Vector2(191.3f, -345f), new Vector2(191.7f, -346.7f), new Vector2(188.9f, -351.2f), new Vector2(188.8f, -352.8f), new Vector2(187.2f, -353.8f), new Vector2(186.5f, -355.2f), new Vector2(180.4f, -359.5f), new Vector2(177.7f, -360.7f), new Vector2(174.8f, -360.8f), new Vector2(173.4f, -361.4f), new Vector2(172f, -361f), new Vector2(170.5f, -362.7f), new Vector2(167.5f, -361.9f), new Vector2(165f, -360f), new Vector2(163.5f, -359.7f), new Vector2(160.8f, -358.4f), new Vector2(157.3f, -355.3f), new Vector2(153.6f, -349.9f), new Vector2(152.6f, -346.7f), new Vector2(151.2f, -339.4f), new Vector2(152.5f, -337.9f), new Vector2(152.5f, -335.9f), new Vector2(154.2f, -332.5f), new Vector2(159f, -326.4f), new Vector2(160.5f, -325.1f), new Vector2(164.2f, -323.6f) }])));
            b.Oid(0xF83u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 4116u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x10DBu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xF85u], priority: 10));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 3972u, dropActionId: 0u, moveHintLength: 4f));
            ActivatePersistentComponent(new KnockbackComponent(this, 4116u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new CleaveComponent(this, 4117u, HazardShape.Cone, 13.4f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
