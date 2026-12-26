using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T09whorleaterh;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 72 for duty 't09whorleaterh' (Territory 281).
/// </summary>
public sealed class T09whorleaterhEncounterScript : EcsEncounterModule
{
    public const string Key = "t09whorleaterh";
    public const uint MapTerritoryId = 281u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T09whorleaterhEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 14.5f, 19.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T09WhorleaterH/T09WhorleaterH.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 14.5f, 19.5f, 0f));
        b.Oid(0xA67u, 10, isBoss: true);
        b.SimpleAoe(1873u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2003505u, dropActionId: 1865u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2003504u, dropActionId: 1864u));
    }
}
