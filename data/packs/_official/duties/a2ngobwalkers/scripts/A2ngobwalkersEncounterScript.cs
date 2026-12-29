using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A2ngobwalkers;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 113 for duty 'a2ngobwalkers' (Territory 443).
/// </summary>
public sealed class A2ngobwalkersEncounterScript : EcsEncounterModule
{
    public const string Key = "a2ngobwalkers";
    public const uint MapTerritoryId = 443u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A2ngobwalkersEncounterScript()
        : base(ArenaBoundsSpec.ConvexPolygon([new Vector2(-24f, -95f), new Vector2(24f, -95f), new Vector2(24f, -55f), new Vector2(-24f, -55f), new Vector2(-29f, -60f), new Vector2(-29f, -90f)]))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Raid/A2NGobwalkers/A2NGobwalkers.cs
        b.BaseArena(ArenaBoundsSpec.ConvexPolygon([new Vector2(-24f, -95f), new Vector2(24f, -95f), new Vector2(24f, -55f), new Vector2(-24f, -55f), new Vector2(-29f, -60f), new Vector2(-29f, -90f)]));
        b.Oid(0x11ADu, 10, isBoss: true);
        b.SimpleAoe(4911u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 4912u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 4909u, HazardShape.Cone, 8f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xF16u], originAtTarget: false));
    }
}
