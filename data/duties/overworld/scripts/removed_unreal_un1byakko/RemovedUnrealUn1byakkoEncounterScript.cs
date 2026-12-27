using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.RemovedUnrealUn1byakko;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1007 for duty 'removed_unreal_un1byakko' (Territory 0).
/// </summary>
public sealed class RemovedUnrealUn1byakkoEncounterScript : EcsEncounterModule
{
    public const string Key = "removed_unreal_un1byakko";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public RemovedUnrealUn1byakkoEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Unreal/Un1Byakko/Un1Byakko.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f));
        b.Oid(0x4579u, 10, isBoss: true);
        b.SimpleAoe(39934u, HazardShape.Donut, 25f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39930u, HazardShape.Rect, 54.3f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39935u, HazardShape.Rect, 54.75f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39957u, HazardShape.Donut, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39954u, HazardShape.Rect, 44.75f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39932u, HazardShape.Cone, 28.3f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 17801u, dropActionId: 0u, moveHintLength: 2f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 39931u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 4u, 4f, durationSec: 5.1f, clearActionId: 39926u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2002601u, dropActionId: 0u));
        ActivatePersistentComponent(new CleaveComponent(this, 39936u, HazardShape.Cone, 17.75f, 1.047f, enemyOids: [0x4581u], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 87u, 15f, durationSec: 5.1f, clearActionId: 39962u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 39945u, iconId: 101u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 12f, entityDataId: 2009431u, dropActionId: 0u));
    }
}
