using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07diamondweapon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 781 for duty 't07diamondweapon' (Territory 950).
/// </summary>
public sealed class T07diamondweaponEncounterScript : EcsEncounterModule
{
    public const string Key = "t07diamondweapon";
    public const uint MapTerritoryId = 950u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07diamondweaponEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Trial/T07DiamondWeapon/T07DiamondWeapon.cs
        // Unbounded reason: Disconnected 2-deck arena (BothShips): LeftShip (80,100) 11x21, RightShip (120,100) 11x21 with 18y void gap; single static ArenaBoundsSpec cannot exclude void gap
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x32DCu, 10, isBoss: true);
        b.SimpleAoe(24914u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24552u, HazardShape.Rect, 42f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24550u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24551u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24533u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 24535u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 24487u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 24549u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 24532u, lengthYalms: 40f, halfWidthYalms: 3f, durationSec: 8.4f, castActionId: 22393u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 24539u, 5f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 15f, 0f, actionId: 24544u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 24536u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }
}
