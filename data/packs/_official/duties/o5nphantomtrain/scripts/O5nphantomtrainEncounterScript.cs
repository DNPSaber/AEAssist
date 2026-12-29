using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O5nphantomtrain;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 286 for duty 'o5nphantomtrain' (Territory 748).
/// </summary>
public sealed class O5nphantomtrainEncounterScript : EcsEncounterModule
{
    public const string Key = "o5nphantomtrain";
    public const uint MapTerritoryId = 748u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O5nphantomtrainEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 4f), 10f, 20f, 0.1f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Raid/O5NPhantomTrain/O5NPhantomTrain.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 4f), 10f, 20f, 0.1f));
        b.Oid(0x213Eu, 10, isBoss: true);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 10403u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 10427u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2174u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2148u, 0x21E8u, 0x214Du], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2140u], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 8511u, dropActionId: 0u));
    }
}
