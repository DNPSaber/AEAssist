using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex6sophia;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 184 for duty 'ex6sophia' (Territory 577).
/// </summary>
public sealed class Ex6sophiaEncounterScript : EcsEncounterModule
{
    public const string Key = "ex6sophia";
    public const uint MapTerritoryId = 577u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex6sophiaEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 15f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Extreme/Ex6Sophia/Ex6Sophia.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 15f, 0f));
        b.Oid(0x1791u, 10, isBoss: true);
        b.SimpleAoe(6576u, HazardShape.Cone, 20f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6572u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6574u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6577u, HazardShape.Cone, 20f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6575u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6573u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6591u, HazardShape.Rect, 55f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6585u, HazardShape.Rect, 20.75f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6584u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6790u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6791u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6593u, HazardShape.Rect, 55f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6592u, HazardShape.Rect, 55f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 6594u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new DirectionalParryComponent(this, 680u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2007449u, dropActionId: 6586u));
        ActivatePersistentComponent(new Gaze(this, 6582u, invertLookAt: false));
    }
}
