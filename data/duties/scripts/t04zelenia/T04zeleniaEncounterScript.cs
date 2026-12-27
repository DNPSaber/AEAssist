using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04zelenia;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1030 for duty 't04zelenia' (Territory 1270).
/// </summary>
public sealed class T04zeleniaEncounterScript : EcsEncounterModule
{
    public const string Key = "t04zelenia";
    public const uint MapTerritoryId = 1270u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04zeleniaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Trial/T04Zelenia/T04Zelenia.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16f));
        b.Oid(0x47C3u, 10, isBoss: true);
        b.SimpleAoe(43112u, HazardShape.Rect, 24f, 32f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43113u, HazardShape.Rect, 24f, 32f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 43127u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 43071u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 43479u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 43479u, 10f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43083u, HazardShape.Cone, 24f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 50f, 0.393f, actionId: 43129u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43126u, HazardShape.Cone, 24f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
    }
}
