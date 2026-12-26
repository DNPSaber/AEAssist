using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D24tamtaradeepcrofthard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 24 for duty 'd24tamtaradeepcrofthard' (Territory 373).
/// </summary>
public sealed class D24tamtaradeepcrofthardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d24tamtaradeepcrofthard";
    public const uint MapTerritoryId = 373u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D24tamtaradeepcrofthardEncounterScript()
    {
        RegisterBoss(new D241LiavinneModule(), [0xBEAu]);
        RegisterBoss(new D242SpareBodyModule(), [0xBEDu]);
        RegisterBoss(new D243AvereBravearmModule(), [0xBF3u]);
    }

    private sealed class D241LiavinneModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D241LiavinneModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(33.185f, 90.48f), 27.415f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D24TamTaraDeepcroftHard/D241Liavinne.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(33.185f, 90.48f), 27.415f));
            b.Oid(0xBEAu, 10, isBoss: true);
            b.SimpleAoe(2389u, HazardShape.Cone, 8.5f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2393u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class D242SpareBodyModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D242SpareBodyModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(88.1f, -41.2f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D24TamTaraDeepcroftHard/D242SpareBody.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(88.1f, -41.2f), 19.5f));
            b.Oid(0xBEDu, 10, isBoss: true);
            b.SimpleAoe(2397u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2396u, HazardShape.Cone, 9.5f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2398u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2004541u, dropActionId: 0u));
        }
    }

    private sealed class D243AvereBravearmModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D243AvereBravearmModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-50.95f, -12.13f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D24TamTaraDeepcroftHard/D243AvereBravearm.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-50.95f, -12.13f), 19.5f));
            b.Oid(0xBF3u, 10, isBoss: true);
            b.SimpleAoe(2407u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2406u, HazardShape.Rect, 57.3f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2403u, HazardShape.Cone, 7.8f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xBF0u], priority: 10));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5.5f, entityDataId: 2004542u, dropActionId: 0u));
        }
    }
}
