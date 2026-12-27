using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntCatsEye;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_cats_eye' (Territory 0).
/// </summary>
public sealed class HuntCatsEyeEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_cats_eye";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntCatsEyeEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/CatsEye.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x4396u, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39887u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 39668u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 38515u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new Gaze(this, 38511u, invertLookAt: true));
        ActivatePersistentComponent(new Gaze(this, 38510u, invertLookAt: false));
    }
}
