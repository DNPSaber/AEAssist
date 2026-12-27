using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P10npandaemonium;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 938 for duty 'p10npandaemonium' (Territory 1149).
/// </summary>
public sealed class P10npandaemoniumEncounterScript : EcsEncounterModule
{
    public const string Key = "p10npandaemonium";
    public const uint MapTerritoryId = 1149u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P10npandaemoniumEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P10NPandaemonium/P10NPandaemonium.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x3F19u, 10, isBoss: true);
        b.SimpleAoe(33385u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33382u, HazardShape.Rect, 30f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33380u, HazardShape.Donut, 7f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33378u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33372u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33371u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33403u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 33393u, HazardShape.Cone, 50f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 4f, actionId: 33401u, iconId: 467u));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 33399u, lengthYalms: 50f, halfWidthYalms: 3f, durationSec: 6.2f, castActionId: 34722u));
        ActivatePersistentComponent(new KnockbackComponent(this, 33391u, 25f, isRadial: false, ignoreImmunity: true, isDrawIn: false));
        ActivatePersistentComponent(new TowerComponent(this, 33375u, defaultRadiusYalms: 2f, defaultMinSoakers: 1, defaultMaxSoakers: 2));
    }
}
