using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E12edenspromise;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 758 for duty 'e12edenspromise' (Territory 945).
/// </summary>
public sealed class E12edenspromiseEncounterScript : EcsEncounterModule
{
    public const string Key = "e12edenspromise";
    public const uint MapTerritoryId = 945u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E12edenspromiseEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(71.305f, -23.178f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Raid/E12EdensPromise/E12EdensPromise.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(71.305f, -23.178f), 20f));
        b.Oid(0x308Du, 10, isBoss: true);
        b.SimpleAoe(22630u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22639u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22637u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22648u, HazardShape.Cone, 40f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22647u, HazardShape.Cone, 40f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22622u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20015u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22621u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20014u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22620u, HazardShape.Rect, 40f, 40f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20013u, HazardShape.Rect, 40f, 40f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22623u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20016u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 22628u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 22634u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 22655u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 22643u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 22642u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3091u, 0x3092u, 0x3093u], priority: 10));
        ActivatePersistentComponent(new StackWithCastComponent(this, 22632u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 22633u, 5f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 22631u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 22640u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new KnockbackComponent(this, 22667u, 12f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 22665u, 15f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.262f, actionId: 22661u, iconId: 40u, tetherId: 0u, isTankBuster: false));
    }
}
