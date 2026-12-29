using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon562;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 175 for duty 'deepdungeon_562' (Territory 562).
/// </summary>
public sealed class Deepdungeon562EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_562";
    public const uint MapTerritoryId = 562u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon562EncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/DeepDungeon/DD20Spurge.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x169Fu, 10, isBoss: true);
        b.SimpleAoe(6425u, HazardShape.Rect, 48.6f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6423u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6422u, HazardShape.Circle, 9.6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6424u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 6421u, HazardShape.Cone, 11.6f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1763u], priority: 10));
    }
}
