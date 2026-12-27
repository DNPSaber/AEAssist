using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P2nhippokampos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 810 for duty 'p2nhippokampos' (Territory 1004).
/// </summary>
public sealed class P2nhippokamposEncounterScript : EcsEncounterModule
{
    public const string Key = "p2nhippokampos";
    public const uint MapTerritoryId = 1004u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P2nhippokamposEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 17.5f, 22.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P2NHippokampos/P2NHippokampos.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 17.5f, 22.5f, 0f));
        b.Oid(0x3599u, 10, isBoss: true);
        b.SimpleAoe(26637u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26630u, HazardShape.Rect, 50f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26622u, HazardShape.Rect, 100f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26621u, HazardShape.Rect, 100f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26617u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26616u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26615u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26639u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26614u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 26631u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackTogetherComponent(this, 55u, statusId: 0u, radiusYalms: 3f, durationSec: 4.9f, resolveActionId: 0u));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 26626u, lengthYalms: 60f, halfWidthYalms: 3f, durationSec: 8.3f, castActionId: 27924u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 87u, 15f, durationSec: 5.8f, clearActionId: 26624u));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 26638u, iconId: 0u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26633u, 6f));
    }
}
