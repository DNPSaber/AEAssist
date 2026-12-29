using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestAhunterTrue;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70371 for duty 'quest_ahunter_true' (Territory 0).
/// </summary>
public sealed class QuestAhunterTrueEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ahunter_true";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestAhunterTrueEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(4f, 248f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/Role/AHunterTrue.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(4f, 248f), 19.5f));
        b.Oid(0x41FEu, 10, isBoss: true);
        b.SimpleAoe(37071u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37077u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37079u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37049u, HazardShape.Cone, 70f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 38785u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37085u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37081u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 37075u, 8f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 37088u, lengthYalms: 50f, halfWidthYalms: 2.5f, durationSec: 4.9f, castActionId: 37054u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 37056u, iconId: 0u, tetherId: 8u, isTankBuster: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 37059u, 6f));
    }
}
