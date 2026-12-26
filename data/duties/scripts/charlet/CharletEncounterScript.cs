using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Charlet;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 820 for duty 'charlet' (Territory 1019).
/// </summary>
public sealed class CharletEncounterScript : EcsEncounterModule
{
    public const string Key = "charlet";
    public const uint MapTerritoryId = 1019u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public CharletEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-130f, 130f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/MSQ/TheGiftOfMercy.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-130f, 130f), 20f));
        b.Oid(0x3596u, 10, isBoss: true);
        b.SimpleAoe(26698u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28320u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26682u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26683u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 28318u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26697u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 26685u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 28368u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26684u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TowerComponent(this, 26692u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new StackWithCastComponent(this, 26690u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
