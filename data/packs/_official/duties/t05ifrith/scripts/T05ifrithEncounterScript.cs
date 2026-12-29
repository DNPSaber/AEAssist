using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T05ifrith;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 59 for duty 't05ifrith' (Territory 292).
/// </summary>
public sealed class T05ifrithEncounterScript : EcsEncounterModule
{
    public const string Key = "t05ifrith";
    public const uint MapTerritoryId = 292u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T05ifrithEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T05IfritH/T05IfritH.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0xD1u, 10, isBoss: true);
        b.SimpleAoe(1359u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1358u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 1353u, HazardShape.Cone, 15f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
