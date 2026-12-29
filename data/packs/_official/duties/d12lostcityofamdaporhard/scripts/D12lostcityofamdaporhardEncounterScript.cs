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
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-220f, -259.5f), new Vector2(-212.7f, -260.9f), new Vector2(-205.1f, -266.1f), new Vector2(-201f, -272.2f), new Vector2(-200.7f, -286.2f), new Vector2(-201.1f, -287.9f), new Vector2(-206.1f, -294.9f), new Vector2(-211.8f, -298.7f), new Vector2(-220f, -300.5f), new Vector2(-228.2f, -298.7f), new Vector2(-233.9f, -294.9f), new Vector2(-235.1f, -293.6f), new Vector2(-238.9f, -287.9f), new Vector2(-239.1f, -274f), new Vector2(-239f, -272.2f), new Vector2(-234.9f, -266.1f), new Vector2(-233.5f, -264.9f), new Vector2(-227.3f, -260.9f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D12LostCityOfAmdaporHard/D121Achamoth.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-220f, -259.5f), new Vector2(-212.7f, -260.9f), new Vector2(-205.1f, -266.1f), new Vector2(-201f, -272.2f), new Vector2(-200.7f, -286.2f), new Vector2(-201.1f, -287.9f), new Vector2(-206.1f, -294.9f), new Vector2(-211.8f, -298.7f), new Vector2(-220f, -300.5f), new Vector2(-228.2f, -298.7f), new Vector2(-233.9f, -294.9f), new Vector2(-235.1f, -293.6f), new Vector2(-238.9f, -287.9f), new Vector2(-239.1f, -274f), new Vector2(-239f, -272.2f), new Vector2(-234.9f, -266.1f), new Vector2(-233.5f, -264.9f), new Vector2(-227.3f, -260.9f) }])));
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
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-272f, -204.1f), new Vector2(-268.2f, -204.5f), new Vector2(-264.6f, -205.6f), new Vector2(-261.2f, -207.3f), new Vector2(-258.2f, -209.6f), new Vector2(-255.8f, -212.4f), new Vector2(-253.1f, -217.2f), new Vector2(-252.1f, -220.7f), new Vector2(-251.8f, -224.2f), new Vector2(-252.4f, -229.5f), new Vector2(-253.4f, -232.8f), new Vector2(-255.1f, -235.8f), new Vector2(-258.2f, -239.8f), new Vector2(-265.4f, -244.1f), new Vector2(-272f, -245f), new Vector2(-277f, -244.5f), new Vector2(-280.1f, -243.5f), new Vector2(-285.9f, -239.9f), new Vector2(-288.3f, -237.4f), new Vector2(-290.9f, -232.9f), new Vector2(-292.1f, -229.5f), new Vector2(-292.7f, -224.2f), new Vector2(-292.3f, -220.6f), new Vector2(-291.3f, -217f), new Vector2(-289.6f, -213.7f), new Vector2(-287.4f, -210.6f), new Vector2(-277.7f, -204.8f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D12LostCityOfAmdaporHard/D122WingedLion.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-272f, -204.1f), new Vector2(-268.2f, -204.5f), new Vector2(-264.6f, -205.6f), new Vector2(-261.2f, -207.3f), new Vector2(-258.2f, -209.6f), new Vector2(-255.8f, -212.4f), new Vector2(-253.1f, -217.2f), new Vector2(-252.1f, -220.7f), new Vector2(-251.8f, -224.2f), new Vector2(-252.4f, -229.5f), new Vector2(-253.4f, -232.8f), new Vector2(-255.1f, -235.8f), new Vector2(-258.2f, -239.8f), new Vector2(-265.4f, -244.1f), new Vector2(-272f, -245f), new Vector2(-277f, -244.5f), new Vector2(-280.1f, -243.5f), new Vector2(-285.9f, -239.9f), new Vector2(-288.3f, -237.4f), new Vector2(-290.9f, -232.9f), new Vector2(-292.1f, -229.5f), new Vector2(-292.7f, -224.2f), new Vector2(-292.3f, -220.6f), new Vector2(-291.3f, -217f), new Vector2(-289.6f, -213.7f), new Vector2(-287.4f, -210.6f), new Vector2(-277.7f, -204.8f) }])));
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
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(232f, 428.8f), new Vector2(236.9f, 428.3f), new Vector2(240f, 427.3f), new Vector2(243f, 425.7f), new Vector2(247f, 422.6f), new Vector2(250.9f, 416.9f), new Vector2(252.1f, 413.5f), new Vector2(252.8f, 408.2f), new Vector2(252.5f, 404.5f), new Vector2(251.5f, 400.9f), new Vector2(249.8f, 397.5f), new Vector2(246.2f, 393.1f), new Vector2(243f, 390.9f), new Vector2(232f, 387.8f), new Vector2(228.1f, 388f), new Vector2(224.4f, 389.1f), new Vector2(219.4f, 392f), new Vector2(216.7f, 394.7f), new Vector2(214.5f, 397.7f), new Vector2(212.9f, 401.1f), new Vector2(211.9f, 404.6f), new Vector2(211.6f, 408.2f), new Vector2(211.9f, 411.8f), new Vector2(213.5f, 416.7f), new Vector2(216.1f, 421.1f), new Vector2(218.4f, 423.6f), new Vector2(224f, 427.1f), new Vector2(228.7f, 428.5f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D12LostCityOfAmdaporHard/D123Kuribu.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(232f, 428.8f), new Vector2(236.9f, 428.3f), new Vector2(240f, 427.3f), new Vector2(243f, 425.7f), new Vector2(247f, 422.6f), new Vector2(250.9f, 416.9f), new Vector2(252.1f, 413.5f), new Vector2(252.8f, 408.2f), new Vector2(252.5f, 404.5f), new Vector2(251.5f, 400.9f), new Vector2(249.8f, 397.5f), new Vector2(246.2f, 393.1f), new Vector2(243f, 390.9f), new Vector2(232f, 387.8f), new Vector2(228.1f, 388f), new Vector2(224.4f, 389.1f), new Vector2(219.4f, 392f), new Vector2(216.7f, 394.7f), new Vector2(214.5f, 397.7f), new Vector2(212.9f, 401.1f), new Vector2(211.9f, 404.6f), new Vector2(211.6f, 408.2f), new Vector2(211.9f, 411.8f), new Vector2(213.5f, 416.7f), new Vector2(216.1f, 421.1f), new Vector2(218.4f, 423.6f), new Vector2(224f, 427.1f), new Vector2(228.7f, 428.5f) }])));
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
