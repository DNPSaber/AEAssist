using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M01nbiackcat;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 985 for duty 'm01nbiackcat' (Territory 1225).
/// </summary>
public sealed class M01nbiackcatEncounterScript : EcsEncounterModule
{
    public const string Key = "m01nbiackcat";
    public const uint MapTerritoryId = 1225u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M01nbiackcatEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M01NBIackCat/M01NBIackCat.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x429Cu, 10, isBoss: true);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 37706u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37696u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 37658u, lengthYalms: 60f, halfWidthYalms: 2.5f, durationSec: 5.3f, castActionId: 26708u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 37695u, 5f));
        ActivatePersistentComponent(new KnockbackComponent(this, 37662u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAfterWall: true));
        ActivatePersistentComponent(new StackWithCastComponent(this, 37693u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
