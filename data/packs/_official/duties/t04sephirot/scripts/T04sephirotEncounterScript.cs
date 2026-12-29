using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04sephirot;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 134 for duty 't04sephirot' (Territory 517).
/// </summary>
public sealed class T04sephirotEncounterScript : EcsEncounterModule
{
    public const string Key = "t04sephirot";
    public const uint MapTerritoryId = 517u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04sephirotEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Trial/T04Sephirot/T04Sephirot.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x15B3u, 10, isBoss: true);
        b.SimpleAoe(5864u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5866u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5579u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5853u, HazardShape.Rect, 49.5f, 22.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 5868u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 5497u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 5851u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60.5f, 0.262f, actionId: 5863u, iconId: 40u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 5857u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new TowerComponent(this, 5859u, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new KnockbackComponent(this, 5867u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 5866u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackWithIconComponent(this, 72u, 5855u, 6f, durationSec: 5.7f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 70u, 5f, durationSec: 5.2f, clearActionId: 5854u));
        ActivatePersistentComponent(new CleaveComponent(this, 5850u, HazardShape.Cone, 18.5f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
