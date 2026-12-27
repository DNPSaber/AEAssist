using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M03nbrutebomber;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 989 for duty 'm03nbrutebomber' (Territory 1229).
/// </summary>
public sealed class M03nbrutebomberEncounterScript : EcsEncounterModule
{
    public const string Key = "m03nbrutebomber";
    public const uint MapTerritoryId = 1229u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M03nbrutebomberEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M03NBruteBomber/M3NBruteBomber.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f));
        b.Oid(0x42C2u, 10, isBoss: true);
        b.SimpleAoe(37813u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38541u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39638u, HazardShape.Rect, 50f, 17f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39639u, HazardShape.Rect, 50f, 17f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37846u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 37929u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 37845u, iconId: 0u));
    }
}
