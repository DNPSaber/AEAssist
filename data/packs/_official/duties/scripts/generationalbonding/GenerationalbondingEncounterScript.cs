using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Generationalbonding;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 907 for duty 'generationalbonding' (Territory 1115).
/// </summary>
public sealed class GenerationalbondingEncounterScript : EcsEncounterModule
{
    public const string Key = "generationalbonding";
    public const uint MapTerritoryId = 1115u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public GenerationalbondingEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, 71f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/Hildibrand/GenerationalBonding.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-300f, 71f), 19.5f));
        b.Oid(0x3D07u, 10, isBoss: true);
        b.SimpleAoe(31412u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31414u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31418u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31417u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32619u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31405u, HazardShape.Cone, 25f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32862u, HazardShape.Cone, 25f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32633u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32632u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32631u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31401u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32711u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 31403u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3D09u, 0x3D0Au, 0x3D0Bu, 0x3E91u, 0x3E92u, 0x3E93u, 0x3E94u, 0x3E95u, 0x3E96u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3D10u], priority: 10));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 31410u, 6f));
    }
}
