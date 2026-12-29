using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A9nrefurbisher0;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 186 for duty 'a9nrefurbisher0' (Territory 580).
/// </summary>
public sealed class A9nrefurbisher0EncounterScript : EcsEncounterModule
{
    public const string Key = "a9nrefurbisher0";
    public const uint MapTerritoryId = 580u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A9nrefurbisher0EncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, -250f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Raid/A9NRefurbisher0/A9NRefurbisher0.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -250f), 19.5f, 19.5f));
        b.Oid(0x18CDu, 10, isBoss: true);
        b.SimpleAoe(7173u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6928u, HazardShape.Cone, 38.4f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 6924u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6929u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new LineOfSightAoeComponent(this, 6926u, 50f, [0x18D1u], mode: LineOfSightMode.Radial));
        ActivatePersistentComponent(new CleaveComponent(this, 7174u, HazardShape.Cone, 8.5f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x18D2u], originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 6925u, HazardShape.Rect, 38.4f, 4f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
