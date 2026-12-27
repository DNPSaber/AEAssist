using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestDikaiosyne;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68784 for duty 'quest_dikaiosyne' (Territory 0).
/// </summary>
public sealed class QuestDikaiosyneEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_dikaiosyne";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestDikaiosyneEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-798.6f, -40.49f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Role/ToHaveLovedAndLost.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-798.6f, -40.49f), 20f));
        b.Oid(0x2927u, 10, isBoss: true);
        b.SimpleAoe(16131u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4746u, HazardShape.Rect, 3.5f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17470u, HazardShape.Donut, 15f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17552u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17430u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17427u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4747u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 17431u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 16134u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new KnockbackComponent(this, 16132u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
