using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestGuildivain;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69608 for duty 'quest_guildivain' (Territory 0).
/// </summary>
public sealed class QuestGuildivainEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_guildivain";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestGuildivainEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/Job/Sage/LifeEphemeralPathEternal/Guildivain.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35C6u, 10, isBoss: true);
        b.SimpleAoe(26858u, HazardShape.Cone, 20f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26857u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26855u, HazardShape.Cone, 15f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26856u, HazardShape.Cone, 15f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26862u, HazardShape.Cone, 15f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26863u, HazardShape.Cone, 15f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26864u, HazardShape.Cone, 15f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26865u, HazardShape.Cone, 15f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26854u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 28386u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26861u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26867u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 26860u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 2f, actionId: 0u, iconId: 0u, tetherId: 17u, isTankBuster: false));
    }
}
