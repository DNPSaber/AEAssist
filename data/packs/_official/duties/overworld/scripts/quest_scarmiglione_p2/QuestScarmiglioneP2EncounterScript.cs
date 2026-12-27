using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestScarmiglioneP2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70130 for duty 'quest_scarmiglione_p2' (Territory 0).
/// </summary>
public sealed class QuestScarmiglioneP2EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_scarmiglione_p2";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestScarmiglioneP2EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, -148f), 19.426f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/MSQ/WhereEverythingBegins/P2.cs
        // BMR arena: 36-gon r=19.5*cos(pi/36) centered at (0,-148) plus two small door tabs at z=-129.2/-166.8.
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -148f), 19.426f));
        b.Oid(0x39B7u, 10, isBoss: true);
        b.SimpleAoe(30031u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30046u, HazardShape.Cross, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30044u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30032u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30052u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30049u, HazardShape.Cone, 30f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31259u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30034u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 31242u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30035u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30026u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 30025u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30056u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 30033u, 5f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
