using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E07theidolofdarkness;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 726 for duty 'e07theidolofdarkness' (Territory 904).
/// </summary>
public sealed class E07theidolofdarknessEncounterScript : EcsEncounterModule
{
    public const string Key = "e07theidolofdarkness";
    public const uint MapTerritoryId = 904u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E07theidolofdarknessEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Raid/E07TheIdolOfDarkness/E07TheIdolOfDarkness.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x2D2Du, 10, isBoss: true);
        b.SimpleAoe(19533u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19532u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19541u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 19531u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20052u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 19538u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2D30u, 0x2D31u], priority: 10));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 20093u, 6f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 19602u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 19540u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 100f, 3f, actionId: 19507u, iconId: 0u, tetherId: 37u, isTankBuster: false));
    }
}
