using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestArdbert;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69311 for duty 'quest_ardbert' (Territory 0).
/// </summary>
public sealed class QuestArdbertEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ardbert";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestArdbertEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-392f, 780f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/FadedMemories/Ardbert.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-392f, 780f), 20f));
        b.Oid(0x2F2Eu, 10, isBoss: true);
        b.SimpleAoe(21155u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21157u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21153u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21137u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21136u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21143u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21144u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21145u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21127u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 21149u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 21147u, 15f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 21130u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 1));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 21126u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
    }
}
