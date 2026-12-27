using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T12nabriales;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 84 for duty 't12nabriales' (Territory 426).
/// </summary>
public sealed class T12nabrialesEncounterScript : MultiBossEncounterScript
{
    public const string Key = "t12nabriales";
    public const uint MapTerritoryId = 426u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T12nabrialesEncounterScript()
    {
        RegisterBoss(new T12NabrialesModule(), [0xE41u]);
        RegisterBoss(new T12NabrialesRiftModule(), [0xE48u]);
    }

    private sealed class T12NabrialesModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T12NabrialesModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 27f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Trial/T12Nabriales/T12Nabriales.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 27f));
            b.Oid(0xE41u, 10, isBoss: true);
            b.SimpleAoe(3424u, HazardShape.Cone, 50.8f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3434u, HazardShape.Rect, 51f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3420u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3437u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 3432u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class T12NabrialesRiftModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T12NabrialesRiftModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(220f, 0f), 27f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Trial/T12Nabriales/T12Nabriales.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(220f, 0f), 27f));
            b.Oid(0xE48u, 10, isBoss: true);
        }
    }
}
