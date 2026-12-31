using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P3sphoinix;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 807 for duty 'p3sphoinix' (Territory 1007).
/// </summary>
public sealed class P3sphoinixEncounterScript : EcsEncounterModule
{
    public const string Key = "p3sphoinix";
    public const uint MapTerritoryId = 1007u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P3sphoinixEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P3SPhoinix/P3S.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x353Fu, 10, isBoss: true);
        b.SimpleAoe(26371u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26370u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26373u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26365u, HazardShape.Rect, 40f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26362u, HazardShape.Donut, 20f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TetherComponent(this, 89u, TetherMechanicKind.TankbusterTether,
            actionId: 26369u, aoeShape: HazardShape.Circle, aoeParam1: 6f, untetherGraceSec: 0.35f)
        { AcceptPlayerSource = true });
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3545u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3541u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3543u], priority: 10));
        ActivatePersistentComponent(new KnockbackComponent(this, 26361u, 17f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
    }
}
