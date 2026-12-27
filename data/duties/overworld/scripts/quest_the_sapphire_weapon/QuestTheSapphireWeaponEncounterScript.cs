using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestTheSapphireWeapon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69431 for duty 'quest_the_sapphire_weapon' (Territory 0).
/// </summary>
public sealed class QuestTheSapphireWeaponEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_the_sapphire_weapon";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestTheSapphireWeaponEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 59.5f, 59.5f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/TheSorrowOfWerlyt/SleepNowInSapphire/P2SapphireWeapon.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 59.5f, 59.5f));
        b.Oid(0x2DFAu, 10, isBoss: true);
        b.SimpleAoe(20341u, HazardShape.Circle, 40f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20339u, HazardShape.Rect, 100f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20332u, HazardShape.Rect, 100f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20327u, HazardShape.Rect, 120f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20329u, HazardShape.Cone, 128f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21021u, HazardShape.Cone, 128f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20325u, HazardShape.Donut, 60f, 22f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20326u, HazardShape.Circle, 46f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20336u, HazardShape.Cone, 43f, 2.094f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 20340u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 21418u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20342u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 21489u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 20338u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }
}
