using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P11sthemis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 941 for duty 'p11sthemis' (Territory 1152).
/// </summary>
public sealed class P11sthemisEncounterScript : EcsEncounterModule
{
    public const string Key = "p11sthemis";
    public const uint MapTerritoryId = 1152u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P11sthemisEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P11SThemis/P11SThemis.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3EF2u, 10, isBoss: true);
        b.SimpleAoe(33259u, HazardShape.Donut, 9f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33258u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33271u, HazardShape.Donut, 50f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33270u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34697u, HazardShape.Donut, 50f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34696u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33317u, HazardShape.Donut, 50f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33316u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33322u, 6f));
    }
}
