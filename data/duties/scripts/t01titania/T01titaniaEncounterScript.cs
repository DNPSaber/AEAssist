using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T01titania;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 657 for duty 't01titania' (Territory 845).
/// </summary>
public sealed class T01titaniaEncounterScript : EcsEncounterModule
{
    public const string Key = "t01titania";
    public const uint MapTerritoryId = 845u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T01titaniaEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Trial/T01Titania/T01Titania.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x27EDu, 10, isBoss: true);
        b.SimpleAoe(15698u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15704u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15701u, HazardShape.Cone, 50f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15875u, HazardShape.Cone, 50f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16259u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15694u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15709u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15710u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 15697u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 15700u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 15699u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 15702u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 15708u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 15705u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 15668u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 15703u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 10f, 0f, actionId: 15789u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x27F0u, 0x27F4u, 0x27EEu, 0x27F2u, 0x27EFu, 0x27F3u, 0x2878u, 0x27F1u], priority: 10));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 16927u, 8f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.654f, actionId: 15707u, iconId: 230u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 17267u, 5f, durationSec: 3f));
    }
}
