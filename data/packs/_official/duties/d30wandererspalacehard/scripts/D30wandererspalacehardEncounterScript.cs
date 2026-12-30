using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D30wandererspalacehard;

/// <summary>
/// Encounter script for duty 'd30wandererspalacehard' (The Wanderer's Palace (Hard), Territory 188, CFC 30).
/// Verified against CN Lumina (T188, 3208..3240), planmap.lgb LVD_MapRange_02, and BMR CFC 30.
/// Strictly isolated from normal Wanderer's Palace 'd15wandererspalace' (T159).
/// </summary>
public sealed class D30wandererspalacehardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d30wandererspalacehard";
    public const uint MapTerritoryId = 188u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D30wandererspalacehardEncounterScript()
    {
        RegisterBoss(new D301FrumiousKoheelJaModule(), [0xDCAu]);
        RegisterBoss(new D302SlithyZoloolJaModule(), [0xDCCu]);
        RegisterBoss(new D303ManxomeMolaaJaJaModule(), [0xDCEu]);
    }

    private sealed class D301FrumiousKoheelJaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D301FrumiousKoheelJaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(125f, 107.75f), 19f, 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_MapRange_02 4898141 (124.69,129.85).
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(125f, 107.75f), 19f, 19f));
            b.Oid(0xDCAu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified: 3214u (CT=2 ER=5 ta=true cast=2.5s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 3214u, HazardShape.Circle, 5f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xDCBu], priority: 10));
            // Scope cleave 3211u to boss OID 0xDCAu so add 0xDCBu cannot emit bogus cones.
            ActivatePersistentComponent(new CleaveComponent(
                this, 3211u, HazardShape.Cone, 8.6f, 0.785f,
                activeOnlyDuringCast: false, enemyOids: [0xDCAu], originAtTarget: false));
        }
    }

    private sealed class D302SlithyZoloolJaModule : EcsEncounterModule
    {
        private static readonly Vector2[] Polygon =
        [
            new(29.5f, -252f), new(56.5f, -252f), new(62f, -247f), new(62f, -216.5f),
            new(57.5f, -212f), new(28f, -212f), new(24f, -216.5f), new(24f, -247.5f)
        ];

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D302SlithyZoloolJaModule()
            : base(ArenaBoundsSpec.ConvexPolygon(Polygon))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_MapRange_02 4898145 (43.09,-231.71) hw=20.3 hl=21.8.
            b.BaseArena(ArenaBoundsSpec.ConvexPolygon(Polygon));
            b.Oid(0xDCCu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 3219u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 3217u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
        }
    }

    private sealed class D303ManxomeMolaaJaJaModule : EcsEncounterModule
    {
        private static readonly Vector2[] Polygon =
        [
            new(64f, -465f), new(82f, -465f), new(92f, -460f), new(98.5f, -453.5f),
            new(104f, -439f), new(103.5f, -427.5f), new(98.5f, -417f), new(93f, -412f),
            new(53f, -412f), new(47.5f, -417f), new(41.5f, -435f), new(47.5f, -453.5f),
            new(54f, -460f)
        ];

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D303ManxomeMolaaJaJaModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_MapRange_02 4898146 (73.13,-435.13) hw=32.9 hl=44.9.
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])));
            b.Oid(0xDCEu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and SourceActor origins (both ta=false).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 3229u, HazardShape.Cone, 42.2f, 1.047f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 3228u, HazardShape.Circle, 6f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xDD0u, 0xDCFu, 0xDD1u], priority: 10));
            ActivatePersistentComponent(new Gaze(this, 3230u, invertLookAt: false));
        }
    }
}
