using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D18sohmalhard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 221 for duty 'd18sohmalhard' (Territory 617).
/// </summary>
public sealed class D18sohmalhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d18sohmalhard";
    public const uint MapTerritoryId = 617u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D18sohmalhardEncounterScript()
    {
        RegisterBoss(new D181LeightonwardModule(), [0x1913u]);
        RegisterBoss(new D182GowrowModule(), [0x1916u]);
        RegisterBoss(new D183LavaScorpionModule(), [0x1918u]);
    }

    private sealed class D181LeightonwardModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D181LeightonwardModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(154.4f, 280.3f), new Vector2(172.2f, 276.5f), new Vector2(174f, 275.1f), new Vector2(178.6f, 270f), new Vector2(180.9f, 265.8f), new Vector2(182.4f, 261.1f), new Vector2(182.9f, 256.2f), new Vector2(182.5f, 251.2f), new Vector2(181f, 246.3f), new Vector2(180.9f, 243.4f), new Vector2(167f, 231.7f), new Vector2(159.3f, 231.1f), new Vector2(154.4f, 231.4f), new Vector2(149.8f, 232.5f), new Vector2(145.6f, 234.4f), new Vector2(141.9f, 237f), new Vector2(138.7f, 240f), new Vector2(134.6f, 247.3f), new Vector2(133.5f, 251.1f), new Vector2(133f, 256.8f), new Vector2(133.4f, 260.5f), new Vector2(135f, 265.8f), new Vector2(137.7f, 270.4f), new Vector2(139.9f, 273.2f), new Vector2(147.1f, 278.6f), new Vector2(152.5f, 280.3f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D18SohmAlHard/D181Leightonward.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(154.4f, 280.3f), new Vector2(172.2f, 276.5f), new Vector2(174f, 275.1f), new Vector2(178.6f, 270f), new Vector2(180.9f, 265.8f), new Vector2(182.4f, 261.1f), new Vector2(182.9f, 256.2f), new Vector2(182.5f, 251.2f), new Vector2(181f, 246.3f), new Vector2(180.9f, 243.4f), new Vector2(167f, 231.7f), new Vector2(159.3f, 231.1f), new Vector2(154.4f, 231.4f), new Vector2(149.8f, 232.5f), new Vector2(145.6f, 234.4f), new Vector2(141.9f, 237f), new Vector2(138.7f, 240f), new Vector2(134.6f, 247.3f), new Vector2(133.5f, 251.1f), new Vector2(133f, 256.8f), new Vector2(133.4f, 260.5f), new Vector2(135f, 265.8f), new Vector2(137.7f, 270.4f), new Vector2(139.9f, 273.2f), new Vector2(147.1f, 278.6f), new Vector2(152.5f, 280.3f) }])));
            b.Oid(0x1913u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7216u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 14u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 7214u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 7213u, HazardShape.Cone, 16.96f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D182GowrowModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D182GowrowModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(290f, 144.7f), new Vector2(294.7f, 144.4f), new Vector2(308f, 136f), new Vector2(310.6f, 129.9f), new Vector2(310.8f, 125.6f), new Vector2(310.6f, 121.6f), new Vector2(309.2f, 116.3f), new Vector2(306.5f, 112f), new Vector2(301.9f, 108f), new Vector2(297.1f, 105.6f), new Vector2(290f, 104.3f), new Vector2(276.5f, 110.2f), new Vector2(272f, 118f), new Vector2(270.7f, 125f), new Vector2(272.3f, 132.9f), new Vector2(275.6f, 138.5f), new Vector2(277.7f, 139.3f), new Vector2(279.3f, 140.9f), new Vector2(283.2f, 143.2f) }])))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D18SohmAlHard/D182Gowrow.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(290f, 144.7f), new Vector2(294.7f, 144.4f), new Vector2(308f, 136f), new Vector2(310.6f, 129.9f), new Vector2(310.8f, 125.6f), new Vector2(310.6f, 121.6f), new Vector2(309.2f, 116.3f), new Vector2(306.5f, 112f), new Vector2(301.9f, 108f), new Vector2(297.1f, 105.6f), new Vector2(290f, 104.3f), new Vector2(276.5f, 110.2f), new Vector2(272f, 118f), new Vector2(270.7f, 125f), new Vector2(272.3f, 132.9f), new Vector2(275.6f, 138.5f), new Vector2(277.7f, 139.3f), new Vector2(279.3f, 140.9f), new Vector2(283.2f, 143.2f) }])));
            b.Oid(0x1916u, 10, isBoss: true);
            b.SimpleAoe(7226u, HazardShape.Rect, 20f, 6f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(7225u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(7227u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7223u, HazardShape.Cone, 9.6f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7222u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7221u, HazardShape.Cone, 16.6f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class D183LavaScorpionModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D183LavaScorpionModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(131.4f, -278.3f), new Vector2(136.9f, -278.3f), new Vector2(138.9f, -281.5f), new Vector2(143.3f, -284.1f), new Vector2(146.9f, -287.3f), new Vector2(149.9f, -291f), new Vector2(152f, -295.1f), new Vector2(153.3f, -299.3f), new Vector2(153.9f, -305.5f), new Vector2(153.6f, -309.5f), new Vector2(152f, -315f), new Vector2(149.3f, -319.8f), new Vector2(147f, -322.6f), new Vector2(143f, -326.1f), new Vector2(138.4f, -328.8f), new Vector2(131.4f, -330.7f), new Vector2(127.6f, -331f), new Vector2(119.7f, -329.8f), new Vector2(114f, -326.9f), new Vector2(110.5f, -324.1f), new Vector2(106f, -318.8f), new Vector2(103.8f, -314.4f), new Vector2(102.4f, -309.5f), new Vector2(102.1f, -304.3f), new Vector2(102.8f, -299.1f), new Vector2(104.5f, -294f), new Vector2(107.4f, -289.3f), new Vector2(111.1f, -285.4f), new Vector2(113.3f, -283.6f), new Vector2(120.5f, -279.4f), new Vector2(123.1f, -278.6f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D18SohmAlHard/D183LavaScorpion.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(131.4f, -278.3f), new Vector2(136.9f, -278.3f), new Vector2(138.9f, -281.5f), new Vector2(143.3f, -284.1f), new Vector2(146.9f, -287.3f), new Vector2(149.9f, -291f), new Vector2(152f, -295.1f), new Vector2(153.3f, -299.3f), new Vector2(153.9f, -305.5f), new Vector2(153.6f, -309.5f), new Vector2(152f, -315f), new Vector2(149.3f, -319.8f), new Vector2(147f, -322.6f), new Vector2(143f, -326.1f), new Vector2(138.4f, -328.8f), new Vector2(131.4f, -330.7f), new Vector2(127.6f, -331f), new Vector2(119.7f, -329.8f), new Vector2(114f, -326.9f), new Vector2(110.5f, -324.1f), new Vector2(106f, -318.8f), new Vector2(103.8f, -314.4f), new Vector2(102.4f, -309.5f), new Vector2(102.1f, -304.3f), new Vector2(102.8f, -299.1f), new Vector2(104.5f, -294f), new Vector2(107.4f, -289.3f), new Vector2(111.1f, -285.4f), new Vector2(113.3f, -283.6f), new Vector2(120.5f, -279.4f), new Vector2(123.1f, -278.6f) }])));
            b.Oid(0x1918u, 10, isBoss: true);
            b.SimpleAoe(7235u, HazardShape.Cone, 11.6f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7236u, HazardShape.Cone, 11.6f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7234u, HazardShape.Donut, 13.6f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7233u, HazardShape.Circle, 6.6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7231u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 7240u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 7232u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2007651u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 7f, entityDataId: 2007650u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2007649u, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1919u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x12ACu], priority: 10));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 7230u, 6f));
        }
    }
}
