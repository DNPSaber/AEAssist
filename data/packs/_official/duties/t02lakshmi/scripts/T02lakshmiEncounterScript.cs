using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T02lakshmi;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 263 for duty 't02lakshmi' (Territory 719).
/// </summary>
public sealed class T02lakshmiEncounterScript : EcsEncounterModule
{
    public const string Key = "t02lakshmi";
    public const uint MapTerritoryId = 719u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T02lakshmiEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Trial/T02Lakshmi/T02Lakshmi.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1E20u, 10, isBoss: true);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 9363u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 9362u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9374u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9026u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9347u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2008940u, dropActionId: 0u));
        ActivatePersistentComponent(new StackWithCastComponent(this, 9361u, 7f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new KnockbackComponent(this, 9349u, 6.5f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new Gaze(this, 9613u, invertLookAt: false));
        ActivatePersistentComponent(new CleaveComponent(this, 9612u, HazardShape.Cone, 7f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x1E22u], originAtTarget: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1E22u], priority: 10));
    }
}
