using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A3nlivingliquid;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 114 for duty 'a3nlivingliquid' (Territory 444).
/// </summary>
public sealed class A3nlivingliquidEncounterScript : EcsEncounterModule
{
    public const string Key = "a3nlivingliquid";
    public const uint MapTerritoryId = 444u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A3nlivingliquidEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(58f, -63f), 34f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Raid/A3NLivingLiquid/A3NLivingLiquid.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(58f, -63f), 34f));
        b.Oid(0x132Du, 10, isBoss: true);
        b.SimpleAoe(4852u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4848u, HazardShape.Cone, 39.5f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4849u, HazardShape.Cone, 39.5f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4846u, HazardShape.Cone, 11.5f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 4863u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 4855u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 26u, 5f, durationSec: 6f, clearActionId: 4851u));
    }
}
