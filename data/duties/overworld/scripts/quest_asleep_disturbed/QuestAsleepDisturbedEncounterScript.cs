using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestAsleepDisturbed;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69301 for duty 'quest_asleep_disturbed' (Territory 0).
/// </summary>
public sealed class QuestAsleepDisturbedEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_asleep_disturbed";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestAsleepDisturbedEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/ASleepDisturbed.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f));
        b.Oid(0x2D3Cu, 10, isBoss: true);
        b.SimpleAoe(19627u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19629u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19618u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 19617u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 2f, actionId: 0u, iconId: 0u, tetherId: 84u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 2f, actionId: 0u, iconId: 0u, tetherId: 1u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 19615u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 19613u, 8f));
    }
}
