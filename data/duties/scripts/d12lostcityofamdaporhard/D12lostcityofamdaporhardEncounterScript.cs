using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D12lostcityofamdaporhard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 140 for duty 'd12lostcityofamdaporhard' (Territory 519).
/// </summary>
public sealed class D12lostcityofamdaporhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d12lostcityofamdaporhard";
    public const uint MapTerritoryId = 519u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D12lostcityofamdaporhardEncounterScript()
    {
        RegisterBoss(new D121AchamothModule(), [0x14CFu]);
        RegisterBoss(new D122WingedLionModule(), [0x14D1u]);
        RegisterBoss(new D123KuribuModule(), [0x14D3u]);
    }

    private sealed class D121AchamothModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D121AchamothModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-219.9f, -280f), 19.2f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D12LostCityOfAmdaporHard/D121Achamoth.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-219.9f, -280f), 19.2f));
            b.Oid(0x14CFu, 10, isBoss: true);
            b.SimpleAoe(5574u, HazardShape.Cone, 33.6f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5571u, HazardShape.Cone, 30.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5573u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2006848u, dropActionId: 0u));
        }
    }

    private sealed class D122WingedLionModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D122WingedLionModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-272.25f, -224.55f), 20.45f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D12LostCityOfAmdaporHard/D122WingedLion.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-272.25f, -224.55f), 20.45f));
            b.Oid(0x14D1u, 10, isBoss: true);
            b.SimpleAoe(5587u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5583u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5757u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x155Fu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x14D2u], priority: 10));
        }
    }

    private sealed class D123KuribuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D123KuribuModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(232.2f, 408.3f), 20.6f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D12LostCityOfAmdaporHard/D123Kuribu.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(232.2f, 408.3f), 20.6f));
            b.Oid(0x14D3u, 10, isBoss: true);
            b.SimpleAoe(5600u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5604u, HazardShape.Cone, 42.7f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2006868u, dropActionId: 5597u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x14D4u, 0x14D5u], priority: 10));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 74u, 10f, durationSec: 3.5f, clearActionId: 5595u));
        }
    }
}
