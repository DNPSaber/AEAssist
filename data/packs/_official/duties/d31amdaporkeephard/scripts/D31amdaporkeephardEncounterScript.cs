using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D31amdaporkeephard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 29 for duty 'd31amdaporkeephard' (Territory 189).
/// </summary>
public sealed class D31amdaporkeephardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d31amdaporkeephard";
    public const uint MapTerritoryId = 189u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D31amdaporkeephardEncounterScript()
    {
        RegisterBoss(new D311AnchagModule(), [0xD60u]);
        RegisterBoss(new D312BoogymanModule(), [0xD62u]);
        RegisterBoss(new D313FerdiadModule(), [0xD68u]);
    }

    private sealed class D311AnchagModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D311AnchagModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-124.2f, -0.25f), 19f, 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D31AmdaporKeepHard/D311Anchag.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-124.2f, -0.25f), 19f, 19f));
            b.Oid(0xD60u, 10, isBoss: true);
            b.SimpleAoe(3166u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 3f, actionId: 3167u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new CleaveComponent(this, 3165u, HazardShape.Cone, 8.5f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 3164u, HazardShape.Cone, 10.5f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D312BoogymanModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D312BoogymanModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, -150f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D31AmdaporKeepHard/D312Boogyman.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, -150f), 20f, 20f));
            b.Oid(0xD62u, 10, isBoss: true);
            b.SimpleAoe(3173u, HazardShape.Cone, 61.8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3179u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3170u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD65u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD67u], priority: 10));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 3169u, 3f));
        }
    }

    private sealed class D313FerdiadModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D313FerdiadModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(200f, 230f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D31AmdaporKeepHard/D313Ferdiad.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(200f, 230f), 19.5f));
            b.Oid(0xD68u, 10, isBoss: true);
            b.SimpleAoe(3188u, HazardShape.Rect, 46f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3186u, HazardShape.Cone, 14.6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 3183u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3182u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 3433u, dropActionId: 3184u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD6Bu, 0xD6Cu, 0xD6Du, 0xD6Eu], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 3180u, HazardShape.Cone, 10.6f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
