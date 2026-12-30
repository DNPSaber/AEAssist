using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D06haukke;

/// <summary>
/// Encounter script for Haukke Manor (d06haukke, Territory 1040, CFC 6, Patch 6.1 Duty Support version).
/// Verified against CN Lumina (489/705/855/860 and 6.1 Lady Amandine 28640..28649), read-only flow.json,
/// planmap.lgb LVD_MapRange_01, and BMR CFC 6.
/// Strictly isolated from hard mode d19haukkemanorhard (T350 / C19).
/// </summary>
public sealed class D06haukkeEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d06haukke";
    public const uint MapTerritoryId = 1040u;

    public const uint OidManorClaviger = 0x110u;   // 272 Boss 1
    public const uint OidManorSteward = 0x112u;    // 274 Boss 2
    public const uint OidLadyAmandine = 0x38A8u;   // 14504 Boss 3 (6.1 rework)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D06haukkeEncounterScript()
    {
        RegisterBoss(new D063LadyAmandineModule(), [OidLadyAmandine]);
        RegisterBoss(new D061ManorClavigerModule(), [OidManorClaviger]);
        RegisterBoss(new D062ManorStewardModule(), [OidManorSteward]);
    }

    private sealed class D063LadyAmandineModule : EcsEncounterModule
    {
        // Verified against flow.json boss_3 (Rect((-0.85, 5.75), 21.45, 17.65)) and planmap.lgb MR 3683307.
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(20.5f, -3.4f), new Vector2(17.4f, -11.9f), new Vector2(-15.9f, -11.1f), new Vector2(-22.3f, -10.5f), new Vector2(-20.8f, 19.2f), new Vector2(-15f, 18.2f), new Vector2(-13.1f, 23.4f), new Vector2(8.1f, 23.4f), new Vector2(8.5f, 21.4f), new Vector2(17.2f, 20.5f), new Vector2(16.7f, 8.7f), new Vector2(20.6f, 3.2f) }]));

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D063LadyAmandineModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D06Haukke/D063LadyAmandine.cs
            b.BaseArena(BaseBounds);
            b.Oid(OidLadyAmandine, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 28645u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28645u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 28649u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina: 28646u Dark Mist cast=4.0s CT=2 er=9 ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28646u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new Gaze(this, 28648u, invertLookAt: false));
            ActivatePersistentComponent(new LadyAmandineOwnershipComponent(this));
        }

        /// <summary>
        /// Manually owns Mitigation action 28649u (CombatHintsComponent does not auto-register Mitigation IDs)
        /// and its paired instant raidwide resolve 28643u (Beguiling Mist, CT=2, er=100).
        /// </summary>
        private sealed class LadyAmandineOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(28649u);
                sink.RegisterOwnedActionId(28643u);
            }
        }
    }

    private sealed class D061ManorClavigerModule : EcsEncounterModule
    {
        // Verified against flow.json boss_1 (Rect((0.3, 0.1), 21.8, 14.6)) and planmap.lgb MR 3683294.
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-21.5f, 3f), new Vector2(-14f, 9.2f), new Vector2(-14.1f, 14f), new Vector2(8.2f, 14.7f), new Vector2(16.5f, 12.3f), new Vector2(16.5f, 7f), new Vector2(22.1f, 7f), new Vector2(21.5f, -9.4f), new Vector2(12.6f, -14.5f), new Vector2(-15.9f, -13.1f), new Vector2(-16.1f, -10f), new Vector2(-20.3f, -10f) }]));

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D061ManorClavigerModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D06Haukke/D061ManorClaviger.cs
            b.BaseArena(BaseBounds);
            b.Oid(OidManorClaviger, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina: 705u cast=4.0s CT=5 ta=false -> SourceActor; 855u cast=3.0s CT=2 ta=true -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 705u, HazardShape.Circle, 9.4f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 855u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            // Scoped Sweet Steel (489u) cleave to OidManorClaviger so adds cannot emit fake 7.4y cones.
            ActivatePersistentComponent(new CleaveComponent(this, 489u, HazardShape.Cone, 7.4f, 1.047f, activeOnlyDuringCast: false, enemyOids: [OidManorClaviger], originAtTarget: false));
        }
    }

    private sealed class D062ManorStewardModule : EcsEncounterModule
    {
        // Verified against flow.json boss_2 (Rect((4, 0), 27.4, 19.4)) and planmap.lgb MR 3683246.
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(23.47f, -16.88f), new Vector2(23.57f, -14.91f), new Vector2(23.59f, 10.51f), new Vector2(23.47f, 11.24f), new Vector2(23.28f, 11.88f), new Vector2(23.74f, 12.41f), new Vector2(31.4f, 12.5f), new Vector2(31.4f, 17.69f), new Vector2(31.22f, 18.41f), new Vector2(30.7f, 18.47f), new Vector2(30.4f, 18.89f), new Vector2(30.4f, 19.39f), new Vector2(25.75f, 19.39f), new Vector2(25.29f, 18.5f), new Vector2(22.97f, 18.49f), new Vector2(22.44f, 19.24f), new Vector2(22.37f, 18.62f), new Vector2(22.5f, 17.99f), new Vector2(22.44f, 17.41f), new Vector2(22.23f, 16.83f), new Vector2(21.82f, 16.31f), new Vector2(21.28f, 15.95f), new Vector2(20.67f, 15.83f), new Vector2(20.08f, 15.88f), new Vector2(19.5f, 16.09f), new Vector2(18.97f, 16.51f), new Vector2(18.62f, 17.01f), new Vector2(18.51f, 17.61f), new Vector2(18.54f, 18.24f), new Vector2(18.77f, 18.85f), new Vector2(18.88f, 19.4f), new Vector2(13.56f, 19.37f), new Vector2(13.45f, 18.69f), new Vector2(11.25f, 18.5f), new Vector2(10.68f, 18.56f), new Vector2(10.5f, 19.28f), new Vector2(9.94f, 19.4f), new Vector2(9.78f, 18.68f), new Vector2(9.94f, 17.29f), new Vector2(9.88f, 16.72f), new Vector2(9.39f, 16.56f), new Vector2(6.62f, 16.22f), new Vector2(6.04f, 16.34f), new Vector2(5.41f, 16.23f), new Vector2(2.71f, 16.35f), new Vector2(2.16f, 16.3f), new Vector2(2.13f, 16.81f), new Vector2(2.15f, 17.45f), new Vector2(2.06f, 18.03f), new Vector2(2.17f, 18.65f), new Vector2(2.46f, 19.27f), new Vector2(1.72f, 19.38f), new Vector2(1.65f, 18.82f), new Vector2(1.14f, 18.49f), new Vector2(-0.15f, 18.38f), new Vector2(-0.75f, 18.43f), new Vector2(-1.34f, 18.57f), new Vector2(-1.51f, 19.4f), new Vector2(-3.87f, 19.39f), new Vector2(-4.5f, 19.16f), new Vector2(-4.61f, 18.51f), new Vector2(-4.64f, 17.19f), new Vector2(-4.51f, 15.85f), new Vector2(-4.76f, 15.33f), new Vector2(-5.44f, 15.16f), new Vector2(-10.2f, 15.33f), new Vector2(-10.49f, 15.82f), new Vector2(-10.42f, 18.67f), new Vector2(-10.91f, 18.5f), new Vector2(-13.11f, 18.49f), new Vector2(-13.51f, 18.97f), new Vector2(-22.05f, 19.4f), new Vector2(-22.36f, 18.83f), new Vector2(-22.7f, 18.46f), new Vector2(-23.4f, 18.44f), new Vector2(-23.4f, 10.79f), new Vector2(-22.98f, 10.51f), new Vector2(-21.89f, 10.16f), new Vector2(-21.79f, 9.64f), new Vector2(-21.96f, 7.63f), new Vector2(-22.44f, 7.23f), new Vector2(-23.07f, 7.34f), new Vector2(-23.39f, 6.78f), new Vector2(-23.39f, 5.59f), new Vector2(-22.85f, 5.58f), new Vector2(-22.5f, 4.17f), new Vector2(-22.66f, 3.62f), new Vector2(-23.14f, 3.27f), new Vector2(-23.14f, -3.46f), new Vector2(-22.56f, -3.72f), new Vector2(-22.5f, -5.14f), new Vector2(-22.94f, -5.59f), new Vector2(-23.4f, -6.75f), new Vector2(-23.29f, -7.47f), new Vector2(-22.65f, -7.58f), new Vector2(-22.5f, -9.19f), new Vector2(-22.5f, -10.06f), new Vector2(-22.74f, -10.5f), new Vector2(-23.4f, -10.73f), new Vector2(-23.4f, -18.31f), new Vector2(-22.83f, -18.35f), new Vector2(-22.42f, -18.74f), new Vector2(-22.24f, -19.4f), new Vector2(-13.85f, -19.39f), new Vector2(-13.48f, -18.78f), new Vector2(-13.09f, -18.47f), new Vector2(-11.59f, -18.47f), new Vector2(-11.23f, -17.9f), new Vector2(-11.06f, -17.36f), new Vector2(-10.67f, -16.92f), new Vector2(-10.12f, -16.71f), new Vector2(-9.53f, -16.74f), new Vector2(-9.37f, -19.25f), new Vector2(-8.77f, -19.24f), new Vector2(-8.36f, -18.78f), new Vector2(-6.35f, -18.65f), new Vector2(-6.17f, -18.16f), new Vector2(-6.28f, -16.82f), new Vector2(-5.86f, -16.54f), new Vector2(-3.05f, -16.22f), new Vector2(-2.5f, -16.25f), new Vector2(-2.3f, -16.74f), new Vector2(-2.08f, -18.65f), new Vector2(1.01f, -17.23f), new Vector2(1.12f, -15.39f), new Vector2(1.7f, -15.13f), new Vector2(5.91f, -15.34f), new Vector2(6.54f, -15.3f), new Vector2(6.9f, -15.67f), new Vector2(6.8f, -17.54f) }]));

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D062ManorStewardModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D06Haukke/D062ManorSteward.cs
            b.BaseArena(BaseBounds);
            b.Oid(OidManorSteward, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina: 860u Soul Drain cast=4.0s CT=5 er=8 ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 860u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
        }
    }
}
