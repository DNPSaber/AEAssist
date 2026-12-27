using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestBalamQuitz;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68812 for duty 'quest_balam_quitz' (Territory 0).
/// </summary>
public sealed class QuestBalamQuitzEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_balam_quitz";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestBalamQuitzEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-247.11f, 688.33f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Role/TheHuntersLegacy.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-247.11f, 688.33f), 19.5f));
        b.Oid(0x29EEu, 10, isBoss: true);
        b.SimpleAoe(17150u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17147u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17148u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17135u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17126u, HazardShape.Cone, 16.05f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17137u, HazardShape.Cone, 38.05f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17138u, HazardShape.Cone, 38.05f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 17140u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 17134u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
