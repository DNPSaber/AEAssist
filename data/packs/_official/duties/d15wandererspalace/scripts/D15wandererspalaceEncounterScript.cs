using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D15wandererspalace;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 10 for duty 'd15wandererspalace' (Territory 159).
/// </summary>
public sealed class D15wandererspalaceEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d15wandererspalace";
    public const uint MapTerritoryId = 159u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D15wandererspalaceEncounterScript()
    {
        RegisterBoss(new D153TonberryKingModule(), [0x374u]);
        RegisterBoss(new D151KeeperOfHalidomModule(), [0x41Cu]);
        RegisterBoss(new D152GiantBavaroisModule(), [0x41Du]);
    }

    private sealed class D153TonberryKingModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D153TonberryKingModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(73f, -435f), 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D15WanderersPalace/D153TonberryKing.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(73f, -435f), 30f));
            b.Oid(0x374u, 10, isBoss: true);
        }
    }

    private sealed class D151KeeperOfHalidomModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D151KeeperOfHalidomModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(125f, 108f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D15WanderersPalace/D151KeeperOfHalidom.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(125f, 108f), 20f, 20f));
            b.Oid(0x41Cu, 10, isBoss: true);
            b.SimpleAoe(941u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 1090u, HazardShape.Cone, 8.85f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D152GiantBavaroisModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D152GiantBavaroisModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(43f, -232f), 20f, 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D15WanderersPalace/D152GiantBavarois.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(43f, -232f), 20f, 20f));
            b.Oid(0x41Du, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 1394u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }
}
