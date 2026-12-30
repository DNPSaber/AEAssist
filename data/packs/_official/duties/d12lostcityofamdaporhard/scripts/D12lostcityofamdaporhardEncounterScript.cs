using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D12lostcityofamdaporhard;

/// <summary>
/// Encounter script for The Lost City of Amdapor (Hard) (Territory 519, CFC 140).
/// All 3 boss arenas verified against T519 planmap.lgb LVD_maprange_02;
/// SimpleAoe durations/origins and Kuribu headmarker 74u verified against CN Lumina and FFLogs v2 (diff=10).
/// Excludes all normal The Lost City of Amdapor (d20lostcityofamdapor) IDs.
/// </summary>
public sealed class D12lostcityofamdaporhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d12lostcityofamdaporhard";
    public const uint MapTerritoryId = 519u;

    private static readonly ArenaBoundsSpec Boss1Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
        new Vector2[]
        {
            new(-220f, -259.5f), new(-212.7f, -260.9f), new(-205.1f, -266.1f), new(-201f, -272.2f),
            new(-200.7f, -286.2f), new(-201.1f, -287.9f), new(-206.1f, -294.9f), new(-211.8f, -298.7f),
            new(-220f, -300.5f), new(-228.2f, -298.7f), new(-233.9f, -294.9f), new(-235.1f, -293.6f),
            new(-238.9f, -287.9f), new(-239.1f, -274f), new(-239f, -272.2f), new(-234.9f, -266.1f),
            new(-233.5f, -264.9f), new(-227.3f, -260.9f)
        }
    ]));

    private static readonly ArenaBoundsSpec Boss2Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
        new Vector2[]
        {
            new(-272f, -204.1f), new(-268.2f, -204.5f), new(-264.6f, -205.6f), new(-261.2f, -207.3f),
            new(-258.2f, -209.6f), new(-255.8f, -212.4f), new(-253.1f, -217.2f), new(-252.1f, -220.7f),
            new(-251.8f, -224.2f), new(-252.4f, -229.5f), new(-253.4f, -232.8f), new(-255.1f, -235.8f),
            new(-258.2f, -239.8f), new(-265.4f, -244.1f), new(-272f, -245f), new(-277f, -244.5f),
            new(-280.1f, -243.5f), new(-285.9f, -239.9f), new(-288.3f, -237.4f), new(-290.9f, -232.9f),
            new(-292.1f, -229.5f), new(-292.7f, -224.2f), new(-292.3f, -220.6f), new(-291.3f, -217f),
            new(-289.6f, -213.7f), new(-287.4f, -210.6f), new(-277.7f, -204.8f)
        }
    ]));

    private static readonly ArenaBoundsSpec Boss3Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
        new Vector2[]
        {
            new(232f, 428.8f), new(236.9f, 428.3f), new(240f, 427.3f), new(243f, 425.7f),
            new(247f, 422.6f), new(250.9f, 416.9f), new(252.1f, 413.5f), new(252.8f, 408.2f),
            new(252.5f, 404.5f), new(251.5f, 400.9f), new(249.8f, 397.5f), new(246.2f, 393.1f),
            new(243f, 390.9f), new(232f, 387.8f), new(228.1f, 388f), new(224.4f, 389.1f),
            new(219.4f, 392f), new(216.7f, 394.7f), new(214.5f, 397.7f), new(212.9f, 401.1f),
            new(211.9f, 404.6f), new(211.6f, 408.2f), new(211.9f, 411.8f), new(213.5f, 416.7f),
            new(216.1f, 421.1f), new(218.4f, 423.6f), new(224f, 427.1f), new(228.7f, 428.5f)
        }
    ]));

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
            : base(Boss1Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D12LostCityOfAmdaporHard/D121Achamoth.cs
            b.BaseArena(Boss1Bounds);
            b.Oid(0x14CFu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5573u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5574u, HazardShape.Cone, 33.6f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5571u, HazardShape.Cone, 30.5f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2006848u, dropActionId: 0u));
        }
    }

    private sealed class D122WingedLionModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D122WingedLionModule()
            : base(Boss2Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D12LostCityOfAmdaporHard/D122WingedLion.cs
            b.BaseArena(Boss2Bounds);
            b.Oid(0x14D1u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5757u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5587u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5583u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x155Fu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x14D2u], priority: 10));
        }
    }

    private sealed class D123KuribuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D123KuribuModule()
            : base(Boss3Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D12LostCityOfAmdaporHard/D123Kuribu.cs
            b.BaseArena(Boss3Bounds);
            b.Oid(0x14D3u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5600u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5604u, HazardShape.Cone, 42.7f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2006868u, dropActionId: 5597u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x14D4u, 0x14D5u], priority: 10));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 74u, 10f, durationSec: 3.5f, clearActionId: 5595u));
        }
    }
}
