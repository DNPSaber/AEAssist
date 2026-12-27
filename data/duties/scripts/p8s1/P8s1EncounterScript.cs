using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P8s1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 884 for duty 'p8s1' (Territory 1088).
/// </summary>
public sealed class P8s1EncounterScript : MultiBossEncounterScript
{
    public const string Key = "p8s1";
    public const uint MapTerritoryId = 1088u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P8s1EncounterScript()
    {
        RegisterBoss(new P8S1Module(), [0x3AC9u]);
        RegisterBoss(new P8S2Module(), [0x3AE5u]);
    }

    private sealed class P8S1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P8S1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P8S1Hephaistos/P8S1.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x3AC9u, 10, isBoss: true);
            b.SimpleAoe(31015u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30995u, HazardShape.Rect, 14f, 21f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30994u, HazardShape.Rect, 42f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31059u, HazardShape.Rect, 14f, 42f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31058u, HazardShape.Rect, 42f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31060u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 30993u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 30992u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }
    }

    private sealed class P8S2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P8S2Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P8S2Hephaistos/P8S2.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x3AE5u, 10, isBoss: true);
            b.SimpleAoe(31370u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31368u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }
}
