using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D18sohmalhard;

/// <summary>
/// Encounter script for duty 'd18sohmalhard' (Sohm Al (Hard), Territory 617, CFC 221).
/// Verified against CN Lumina (T617, 7210..7245), planmap.lgb LVD_maprange_01, and BMR CFC 221.
/// Strictly isolated from normal Sohm Al 'd_d2d2_1065' (T1065).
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
        private static readonly Vector2[] Polygon =
        [
            new(154.4f, 280.3f), new(172.2f, 276.5f), new(174f, 275.1f), new(178.6f, 270f),
            new(180.9f, 265.8f), new(182.4f, 261.1f), new(182.9f, 256.2f), new(182.5f, 251.2f),
            new(181f, 246.3f), new(180.9f, 243.4f), new(167f, 231.7f), new(159.3f, 231.1f),
            new(154.4f, 231.4f), new(149.8f, 232.5f), new(145.6f, 234.4f), new(141.9f, 237f),
            new(138.7f, 240f), new(134.6f, 247.3f), new(133.5f, 251.1f), new(133f, 256.8f),
            new(133.4f, 260.5f), new(135f, 265.8f), new(137.7f, 270.4f), new(139.9f, 273.2f),
            new(147.1f, 278.6f), new(152.5f, 280.3f)
        ];

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D181LeightonwardModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_01 6779439/6783698 cylinder (157.94,256.05) r=26.5..27.5.
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])));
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
            // Scope Wild Horn cleave (7213u) to boss OID 0x1913u so adds cannot emit bogus cones.
            ActivatePersistentComponent(new CleaveComponent(
                this, 7213u, HazardShape.Cone, 16.96f, 1.047f,
                activeOnlyDuringCast: false, enemyOids: [0x1913u], originAtTarget: false));
        }
    }

    private sealed class D182GowrowModule : EcsEncounterModule
    {
        private static readonly Vector2[] Polygon =
        [
            new(290f, 144.7f), new(294.7f, 144.4f), new(308f, 136f), new(310.6f, 129.9f),
            new(310.8f, 125.6f), new(310.6f, 121.6f), new(309.2f, 116.3f), new(306.5f, 112f),
            new(301.9f, 108f), new(297.1f, 105.6f), new(290f, 104.3f), new(276.5f, 110.2f),
            new(272f, 118f), new(270.7f, 125f), new(272.3f, 132.9f), new(275.6f, 138.5f),
            new(277.7f, 139.3f), new(279.3f, 140.9f), new(283.2f, 143.2f)
        ];

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D182GowrowModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_01 6629461/6783706 cylinder (290.8,124.23) r=21.5..22.
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])));
            b.Oid(0x1916u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and origins (all ta=false -> SourceActor except 7227u).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7226u, HazardShape.Rect, 20f, 6f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7225u, HazardShape.Rect, 20f, 4f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7227u, HazardShape.Circle, 6f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7223u, HazardShape.Cone, 9.6f, 0.785f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7222u, HazardShape.Circle, 10f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7221u, HazardShape.Cone, 16.6f, 0.785f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        }
    }

    private sealed class D183LavaScorpionModule : EcsEncounterModule
    {
        private static readonly Vector2[] Polygon =
        [
            new(131.4f, -278.3f), new(136.9f, -278.3f), new(138.9f, -281.5f), new(143.3f, -284.1f),
            new(146.9f, -287.3f), new(149.9f, -291f), new(152f, -295.1f), new(153.3f, -299.3f),
            new(153.9f, -305.5f), new(153.6f, -309.5f), new(152f, -315f), new(149.3f, -319.8f),
            new(147f, -322.6f), new(143f, -326.1f), new(138.4f, -328.8f), new(131.4f, -330.7f),
            new(127.6f, -331f), new(119.7f, -329.8f), new(114f, -326.9f), new(110.5f, -324.1f),
            new(106f, -318.8f), new(103.8f, -314.4f), new(102.4f, -309.5f), new(102.1f, -304.3f),
            new(102.8f, -299.1f), new(104.5f, -294f), new(107.4f, -289.3f), new(111.1f, -285.4f),
            new(113.3f, -283.6f), new(120.5f, -279.4f), new(123.1f, -278.6f)
        ];

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D183LavaScorpionModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_01 6629606/6783712 box (127.41,-306.12) hw=28.8 hl=28.8..34.8.
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])));
            b.Oid(0x1918u, 10, isBoss: true);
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
            // CN Lumina verified durations and origins (all ta=false -> SourceActor except 7231u).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7235u, HazardShape.Cone, 11.6f, 2.356f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7236u, HazardShape.Cone, 11.6f, 2.356f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7234u, HazardShape.Donut, 13.6f, 5f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7233u, HazardShape.Circle, 6.6f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 7231u, HazardShape.Circle, 4f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));

            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2007651u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 7f, entityDataId: 2007650u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2007649u, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1919u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x12ACu], priority: 10));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 7230u, 6f, defaultDurationSec: 4.0f));
        }
    }
}
