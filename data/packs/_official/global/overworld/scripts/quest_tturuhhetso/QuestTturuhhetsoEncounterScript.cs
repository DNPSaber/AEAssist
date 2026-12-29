using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestTturuhhetso;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70785 for duty 'quest_tturuhhetso' (Territory 0).
/// </summary>
public sealed class QuestTturuhhetsoEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_tturuhhetso";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestTturuhhetsoEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(395.735f, -45.365f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/MSQ/TheWarmthOfTheFamily/Tturuhhetso.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(395.735f, -45.365f), 19.5f));
        b.Oid(0x4638u, 10, isBoss: true);
        b.SimpleAoe(40579u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40566u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 40584u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 41271u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 40576u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 1, riskyWithSecondsLeft: 10f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 140u, 6f, durationSec: 4.7f, clearActionId: 40574u));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 40571u, iconId: 0u));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 40572u, lengthYalms: 50f, halfWidthYalms: 2.5f, durationSec: 6.2f, castActionId: 0u));
    }
}
