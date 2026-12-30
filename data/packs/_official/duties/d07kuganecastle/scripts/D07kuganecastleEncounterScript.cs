using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07kuganecastle;

/// <summary>
/// Encounter script for duty 'd07kuganecastle' (Kugane Castle, Territory 662 / CFC 262).
/// Verified against CN Lumina, planmap.lgb LVD_maprange_01/02, and FFLogs v2 (Zone 14 / Enc 4511 / diff=10).
/// Strictly isolated from t05yojimbo (Territory 806 / CFC 595).
/// </summary>
public sealed class D07kuganecastleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07kuganecastle";
    public const uint MapTerritoryId = 662u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07kuganecastleEncounterScript()
    {
        RegisterBoss(new D071ZuikoMaruModule(), [0x1A74u]);
        RegisterBoss(new D072DojunMaruModule(), [0x1A76u]);
        RegisterBoss(new D073YojimboModule(), [0x1A78u]);
    }

    private sealed class D071ZuikoMaruModule : EcsEncounterModule
    {
        // planmap.lgb MR 6951070 / 6951131: c=(-130, 0.1, 0) hw=20 hl=20
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Circle(new Vector2(-130f, 0f), 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D071ZuikoMaruModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D07KuganeCastle/D071ZuikoMaru.cs
            b.BaseArena(Bounds);
            b.Oid(0x1A74u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7827u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7830u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 10.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9465u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 10.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7826u, HazardShape.Cone, 11.2f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1A75u], priority: 10));
            // Headmarker 62u (0x003E) verified paired with 7828u (216.7s vs 216.9s) via FFLogs w7xH2rWmVBZLMGq1#4.
            ActivatePersistentComponent(new StackWithCastComponent(this, 7828u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 62u, defaultDurationSec: 5.0f));
        }
    }

    private sealed class D072DojunMaruModule : EcsEncounterModule
    {
        // planmap.lgb MR 6951098 / 6951139: c=(280, -90.8, 50) hw=20.5 hl=20.5
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Rect(new Vector2(280f, 50f), 19.8f, 19.95f, 0f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D072DojunMaruModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D07KuganeCastle/D072DojunMaru.cs
            b.BaseArena(Bounds);
            b.Oid(0x1A76u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7839u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7840u, HazardShape.Rect, 62f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7832u, HazardShape.Rect, 62.8f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            // Action 7838u (Omen 0, CT=4, ER=42, XA=10, 3.0s) verified 8/8 casts in FFLogs.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7838u, HazardShape.Rect, 42f, 5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1A77u], priority: 10));
            // Headmarker 95u (0x005F) verified 14x paired with 7835u/7836u via FFLogs.
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 95u, 8f, durationSec: 5.7f, clearActionId: 7836u));
        }
    }

    private sealed class D073YojimboModule : EcsEncounterModule
    {
        // planmap.lgb MR 6951124 / 6951145: c=(280, -75.9, 359.3) hw=20 hl=20 (circle minus north gate cutout)
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
            new Vector2[] {
                new Vector2(299.5f, 359.3f), new Vector2(298.016f, 366.762f), new Vector2(293.789f, 373.089f), new Vector2(287.462f, 377.316f),
                new Vector2(280f, 378.8f), new Vector2(272.538f, 377.316f), new Vector2(266.211f, 373.089f), new Vector2(261.984f, 366.762f),
                new Vector2(260.5f, 359.3f), new Vector2(261.984f, 351.838f), new Vector2(266.211f, 345.511f), new Vector2(272.538f, 341.284f),
                new Vector2(280f, 339.8f), new Vector2(287.462f, 341.284f), new Vector2(293.789f, 345.511f), new Vector2(298.016f, 351.838f)
            },
            new Vector2[] {
                new Vector2(274.8f, 340.15f), new Vector2(274.8f, 344.15f), new Vector2(285.2f, 344.15f), new Vector2(285.2f, 340.15f)
            }
        ]));

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D073YojimboModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D07KuganeCastle/D073Yojimbo.cs
            b.BaseArena(Bounds);
            b.Oid(0x1A78u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7844u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7843u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Action 7850u (Omen 1, 8y circle, 3.0s) is intentionally left to AutoHazardSensor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7851u, HazardShape.Rect, 41.5f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7849u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7847u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7842u, HazardShape.Circle, 7.8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        }
    }
}
