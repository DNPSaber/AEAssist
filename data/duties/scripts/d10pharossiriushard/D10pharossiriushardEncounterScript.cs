using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D10pharossiriushard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 40 for duty 'd10pharossiriushard' (Territory 510).
/// </summary>
public sealed class D10pharossiriushardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d10pharossiriushard";
    public const uint MapTerritoryId = 510u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D10pharossiriushardEncounterScript()
    {
        RegisterBoss(new D101GhrahLuminaryModule(), [0x143Cu]);
        RegisterBoss(new D102BeGuModule(), [0x1441u]);
        RegisterBoss(new D103ProgenitrixModule(), [0x1447u]);
    }

    private sealed class D101GhrahLuminaryModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D101GhrahLuminaryModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.32f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D10PharosSiriusHard/D101GhrahLuminary.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.32f));
            b.Oid(0x143Cu, 10, isBoss: true);
            b.SimpleAoe(5310u, HazardShape.Rect, 7f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5309u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5312u, HazardShape.Cone, 7f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5307u, HazardShape.Cone, 8.3f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 2006551u, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x143Du, 0x143Eu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x143Bu], priority: 10));
        }
    }

    private sealed class D102BeGuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D102BeGuModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(42.05f, -56.05f), 19.75f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D10PharosSiriusHard/D102BeGu.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(42.05f, -56.05f), 19.75f));
            b.Oid(0x1441u, 10, isBoss: true);
            b.SimpleAoe(5314u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5320u, HazardShape.Circle, 7.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5319u, HazardShape.Rect, 6.5f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(5317u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5318u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1443u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1444u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1445u], priority: 10));
        }
    }

    private sealed class D103ProgenitrixModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D103ProgenitrixModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-95.4f, -291.75f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D10PharosSiriusHard/D103Progenitrix.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-95.4f, -291.75f), 20f));
            b.Oid(0x1447u, 10, isBoss: true);
            b.Oid(0x1448u, 10, isBoss: true);
            b.SimpleAoe(5327u, HazardShape.Circle, 6.9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5323u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5322u, HazardShape.Cone, 11.75f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5329u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5326u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5331u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x144Au, 0x14C9u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x144Bu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x144Cu], priority: 10));
        }
    }
}
