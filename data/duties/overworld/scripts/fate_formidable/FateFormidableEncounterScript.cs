using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.FateFormidable;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1464 for duty 'fate_formidable' (Territory 0).
/// </summary>
public sealed class FateFormidableEncounterScript : EcsEncounterModule
{
    public const string Key = "fate_formidable";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public FateFormidableEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/FATE/Formidable.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x294Du, 10, isBoss: true);
        b.StayMoveStatus(1269u, StatusFactPolarity.Pyretic);
        b.SimpleAoe(17411u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17397u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17408u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17393u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 17394u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2A74u], priority: 10));
        ActivatePersistentComponent(new StackWithCastComponent(this, 17401u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
