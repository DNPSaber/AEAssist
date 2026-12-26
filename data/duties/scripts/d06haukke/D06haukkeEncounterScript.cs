using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D06haukke;

/// <summary>
/// Generated from BossModReborn CFC 6 for duty 'd06haukke' (Territory 1040).
/// </summary>
public sealed class D06haukkeEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d06haukke";
    public const uint MapTerritoryId = 1040u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D06haukkeEncounterScript()
    {
        RegisterBoss(new D063LadyAmandineModule(), [0x38A8u]);
        RegisterBoss(new D061ManorClavigerModule(), [0x110u]);
        RegisterBoss(new D062ManorStewardModule(), [0x112u]);
    }

    private sealed class D063LadyAmandineModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly Vector2[] ArenaVertices =
        [
            new(-22.30f, -10.50f), new(17.40f, -11.90f), new(20.50f, -3.40f), new(20.60f, 3.20f),
            new(17.20f, 20.50f), new(8.10f, 23.40f), new(-13.10f, 23.40f), new(-20.80f, 19.20f),
        ];

        public D063LadyAmandineModule()
            : base(ArenaBoundsSpec.ConvexPolygon(ArenaVertices))
        {
            RegisterComponents();
        }


        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.ConvexPolygon(ArenaVertices));
            b.SimpleAoe(28646u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 28645u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28645u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 28649u, severity: 3, hintCode: "forced_move_boss");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D06Haukke/D063LadyAmandine.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x38AAu], priority: 20, reasonCode: "handmaiden"));
            ActivatePersistentComponent(new Gaze(this, 28648u, invertLookAt: false));
        }
    }

    private sealed class D061ManorClavigerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        // Source: data/duties/flows/1040.flow.json (boss_1_d061manor_claviger, DataId 272)
        public D061ManorClavigerModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0.3f, 0.1f), 21.8f, 14.6f))
        {
            RegisterComponents();
        }


        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0.3f, 0.1f), 21.8f, 14.6f));
            b.SimpleAoe(705u, HazardShape.Circle, 9.4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(855u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D06Haukke/D061ManorClaviger.cs
            ActivatePersistentComponent(new CleaveComponent(this, 489u, HazardShape.Cone, 7.4f, 1.047f));
        }
    }

    private sealed class D062ManorStewardModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(4.0f, 0f),
            27.4f,
            19.4f,
            [
                ArenaCutout.Rect(new Vector2(27.5f, -3.45f), 3.91f, 15.95f),
            ]);

        public D062ManorStewardModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }


        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(DefaultArena);
            b.SimpleAoe(860u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D06Haukke/D062ManorSteward.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x111u], priority: 20, reasonCode: "manor_jester"));
        }
    }
}
