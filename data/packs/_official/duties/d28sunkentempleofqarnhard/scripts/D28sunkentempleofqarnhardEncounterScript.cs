using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D28sunkentempleofqarnhard;

/// <summary>
/// Encounter script for duty 'd28sunkentempleofqarnhard' (The Sunken Temple of Qarn (Hard), Territory 367, CFC 26).
/// Verified against CN Lumina (T367, 2897..2899 / 3104..3110), planmap.lgb LVD_maprange_01, and BMR CFC 26.
/// Strictly isolated from normal Qarn 'd_w1d3_1267' (T1267).
/// </summary>
public sealed class D28sunkentempleofqarnhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d28sunkentempleofqarnhard";
    public const uint MapTerritoryId = 367u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D28sunkentempleofqarnhardEncounterScript()
    {
        RegisterBoss(new D281DamagedAdjudicatorModule(), [0xCD4u]);
        RegisterBoss(new D282SabotenderEmperatrizModule(), [0xD14u]);
        RegisterBoss(new D283VicegerentToTheWardenModule(), [0xD15u]);
    }

    private sealed class D281DamagedAdjudicatorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D281DamagedAdjudicatorModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-44.5f, -0.75f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_01 5476910 (-45.08,0.07) hw=20.55 hl=20.65.
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-44.5f, -0.75f), 19f));
            b.Oid(0xCD4u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified: 2898u (CT=4 ER=40 XA=4 ta=false cast=2.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 2898u, HazardShape.Rect, 41.35f, 2f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 3324u, dropActionId: 0u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 9f, 0f, actionId: 2899u, iconId: 22u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xCFDu], priority: 10));
            // Scope cleave 2897u to boss OID 0xCD4u so add 0xCFDu cannot emit bogus cones.
            ActivatePersistentComponent(new CleaveComponent(
                this, 2897u, HazardShape.Cone, 9.35f, 0.524f,
                activeOnlyDuringCast: false, enemyOids: [0xCD4u], originAtTarget: false));
        }
    }

    private sealed class D282SabotenderEmperatrizModule : EcsEncounterModule
    {
        private static readonly Vector2[] Polygon =
        [
            new(238f, -19.5f), new(247.5f, -17f), new(253f, -12.5f), new(255.5f, -8.5f),
            new(255f, 9.5f), new(247.5f, 17f), new(242f, 19f), new(234f, 19f),
            new(228.5f, 17f), new(223f, 12.5f), new(220.5f, 8.5f), new(221f, -9.5f),
            new(228.5f, -17f)
        ];

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D282SabotenderEmperatrizModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_01 5485941 (237.98,-1.54) hw=19.05 hl=25.05.
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])));
            b.Oid(0xD14u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 3105u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified: 3106u (CT=2 ta=true cast=3.0s), 3104u (CT=5 ta=false cast=4.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 3106u, HazardShape.Circle, 8f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 3104u, HazardShape.Circle, 10.8f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD13u, 0xD12u, 0xD11u], priority: 10));
        }
    }

    private sealed class D283VicegerentToTheWardenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D283VicegerentToTheWardenModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(115f, 0f), 19f, 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_01 4890791 (114.94,-0.03) hw=21.25 hl=21.4.
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(115f, 0f), 19f, 19f));
            b.Oid(0xD15u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified: 3110u (CT=4 ER=40 XA=4 ta=false cast=2.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 3110u, HazardShape.Rect, 44.6f, 2f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 1.5f, entityDataId: 3386u, dropActionId: 0u, moveHintLength: 4f));
        }
    }
}
