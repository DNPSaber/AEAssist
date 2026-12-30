using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D15wandererspalace;

/// <summary>
/// Encounter script for duty 'd15wandererspalace' (The Wanderer's Palace, Territory 159 / CFC 10).
/// Verified against CN Lumina and T159 planmap.lgb; strictly isolated from d30wandererspalacehard (Territory 188 / CFC 30).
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
        // planmap.lgb MR 4230689: c=(73.1, 9.4, -435.1) hw=32.9 hl=44.9
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Circle(new Vector2(73f, -435f), 30f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D153TonberryKingModule()
            : base(Bounds)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D15WanderersPalace/D153TonberryKing.cs
            // Ambiguous duplicate Grudge IDs (947u vs 1327u) deferred pending live combat-log-v1.
            b.BaseArena(Bounds);
            b.Oid(0x374u, 10, isBoss: true);
        }
    }

    private sealed class D151KeeperOfHalidomModule : EcsEncounterModule
    {
        // planmap.lgb MR 4230682: c=(124.7, -9.0, 129.8) hw=22.3 hl=49.9
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Rect(new Vector2(125f, 108f), 20f, 20f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D151KeeperOfHalidomModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D15WanderersPalace/D151KeeperOfHalidom.cs
            b.BaseArena(Bounds);
            b.Oid(0x41Cu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // 941u (Moldy Phlegm): Lumina CT=2, ER=6, cast=2.5s, Omen=1, targetArea=true (fixes default 4.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 941u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            // 942u (Goobbue's Grief): Lumina CT=5, ER=6, cast=0.5s, Omen=0, targetArea=false (dropped by AutoHazardSensor).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 942u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 0.5f));
            // 1090u (Moldy Sneeze): restricted to Keeper of Halidom (0x41Cu) so adds never emit an 8.85y cleave.
            ActivatePersistentComponent(new CleaveComponent(this, 1090u, HazardShape.Cone, 8.85f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x41Cu], originAtTarget: false));
        }
    }

    private sealed class D152GiantBavaroisModule : EcsEncounterModule
    {
        // planmap.lgb MR 4230687: c=(43.1, 0.0, -231.6) hw=20.3 hl=20.4
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Rect(new Vector2(43f, -232f), 20f, 20f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D152GiantBavaroisModule()
            : base(Bounds)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D15WanderersPalace/D152GiantBavarois.cs
            b.BaseArena(Bounds);
            b.Oid(0x41Du, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 1394u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }
}
