using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestVergiliaVanCorculum;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69919 for duty 'quest_vergilia_van_corculum' (Territory 0).
/// </summary>
public sealed class QuestVergiliaVanCorculumEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_vergilia_van_corculum";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestVergiliaVanCorculumEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-0.07f, -79f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/MSQ/FrostyReception.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-0.07f, -79f), 19.5f));
        b.Oid(0x3646u, 10, isBoss: true);
        b.SimpleAoe(27459u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27444u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27443u, HazardShape.Cross, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27464u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27441u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27440u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 27457u, 6f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 27449u, 5f));
    }
}
