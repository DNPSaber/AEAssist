using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestAncelAndMahaud;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69608 for duty 'quest_ancel_and_mahaud' (Territory 0).
/// </summary>
public sealed class QuestAncelAndMahaudEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ancel_and_mahaud";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestAncelAndMahaudEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(224.8f, -855.8f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/Job/Sage/LifeEphemeralPathEternal/AncelAndMahaud.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(224.8f, -855.8f), 19.5f));
        b.Oid(0x35C5u, 10, isBoss: true);
        b.SimpleAoe(26850u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26849u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26836u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26837u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26839u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 26842u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26848u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 26847u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new TowerComponent(this, 26844u, defaultRadiusYalms: 6f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
    }
}
