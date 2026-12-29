using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A10nlamebrix;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 187 for duty 'a10nlamebrix' (Territory 581).
/// </summary>
public sealed class A10nlamebrixEncounterScript : EcsEncounterModule
{
    public const string Key = "a10nlamebrix";
    public const uint MapTerritoryId = 581u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A10nlamebrixEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 9.5f, 19.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Raid/A10NLamebrix/A10NLamebrix.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 9.5f, 19.5f, 0f));
        b.Oid(0x1802u, 10, isBoss: true);
        b.SimpleAoe(6836u, HazardShape.Rect, 15.5f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6866u, HazardShape.Rect, 51.8f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 6863u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 51.8f, 2f, actionId: 0u, iconId: 0u, tetherId: 57u, isTankBuster: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1803u], priority: 10));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 25u, 4f, durationSec: 5f, clearActionId: 6861u));
    }
}
