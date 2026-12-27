using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.RemovedUnrealUn3sophia;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 926 for duty 'removed_unreal_un3sophia' (Territory 0).
/// </summary>
public sealed class RemovedUnrealUn3sophiaEncounterScript : EcsEncounterModule
{
    public const string Key = "removed_unreal_un3sophia";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public RemovedUnrealUn3sophiaEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 15f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Unreal/Un3Sophia/Un3Sophia.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 15f, 0f));
        b.Oid(0x3E14u, 10, isBoss: true);
        b.SimpleAoe(32170u, HazardShape.Cone, 20f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32166u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32168u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32171u, HazardShape.Cone, 20f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32169u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32167u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32185u, HazardShape.Rect, 55f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32179u, HazardShape.Rect, 20.75f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32178u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32194u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32193u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32187u, HazardShape.Rect, 55f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32186u, HazardShape.Rect, 55f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 32188u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new DirectionalParryComponent(this, 680u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2007449u, dropActionId: 32180u));
        ActivatePersistentComponent(new Gaze(this, 32176u, invertLookAt: false));
    }
}
