using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex2lakshmi;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 264 for duty 'ex2lakshmi' (Territory 720).
/// </summary>
public sealed class Ex2lakshmiEncounterScript : EcsEncounterModule
{
    public const string Key = "ex2lakshmi";
    public const uint MapTerritoryId = 720u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex2lakshmiEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Extreme/Ex2Lakshmi/Ex2LakshmiStates.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1C8Eu, 10, isBoss: true);
        b.SimpleAoe(9613u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8521u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 8540u, 7f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new Gaze(this, 9613u, invertLookAt: false));
    }
}
