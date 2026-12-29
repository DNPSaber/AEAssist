using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P7nagdistis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 876 for duty 'p7nagdistis' (Territory 1085).
/// </summary>
public sealed class P7nagdistisEncounterScript : EcsEncounterModule
{
    public const string Key = "p7nagdistis";
    public const uint MapTerritoryId = 1085u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P7nagdistisEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P7NAgdistis/P7NAgdistis.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3A28u, 10, isBoss: true);
        b.SimpleAoe(30723u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30722u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30719u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30717u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30714u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31226u, HazardShape.Donut, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30712u, HazardShape.Donut, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30710u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30731u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: 30730u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30728u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 30717u, 60f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
    }
}
