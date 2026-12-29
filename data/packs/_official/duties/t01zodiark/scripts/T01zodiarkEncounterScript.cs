using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T01zodiark;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 802 for duty 't01zodiark' (Territory 992).
/// </summary>
public sealed class T01zodiarkEncounterScript : EcsEncounterModule
{
    public const string Key = "t01zodiark";
    public const uint MapTerritoryId = 992u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T01zodiarkEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Trial/T01Zodiark/T01Zodiark.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x324Cu, 10, isBoss: true);
        b.SimpleAoe(26579u, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(25512u, HazardShape.Circle, 21f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26585u, HazardShape.Circle, 21f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26574u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27687u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27743u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 27490u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }
}
