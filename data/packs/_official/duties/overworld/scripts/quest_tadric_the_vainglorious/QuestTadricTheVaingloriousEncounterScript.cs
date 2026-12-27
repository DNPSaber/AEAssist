using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestTadricTheVainglorious;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68783 for duty 'quest_tadric_the_vainglorious' (Territory 0).
/// </summary>
public sealed class QuestTadricTheVaingloriousEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_tadric_the_vainglorious";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestTadricTheVaingloriousEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Role/TheHardenedHeart.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x2919u, 10, isBoss: true);
        b.SimpleAoe(15540u, HazardShape.Cone, 10.3f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15539u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 13637u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 18090u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
