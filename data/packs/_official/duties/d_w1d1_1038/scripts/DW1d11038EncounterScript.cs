using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DW1d11038;

/// <summary>
/// Encounter script for Copperbell Mines (6.1 rework, Territory 1038, CFC 3).
/// All 3 boss arenas verified against flow.json and planmap.lgb;
/// SimpleAoe durations and origins verified against CN Lumina.
/// Excludes all Copperbell Mines (Hard) (d18copperbell_mines_hard) IDs.
/// </summary>
public sealed class DW1d11038EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_w1d1_1038";
    public const uint MapTerritoryId = 1038u;

    private static readonly ArenaBoundsSpec Boss1Bounds = ArenaBoundsSpec.Circle(new Vector2(43f, -89.8f), 14.75f);
    private static readonly ArenaBoundsSpec Boss2Bounds = ArenaBoundsSpec.Circle(new Vector2(27f, 114f), 19.5f);
    private static readonly ArenaBoundsSpec Boss3Bounds = ArenaBoundsSpec.Circle(new Vector2(-100f, 6f), 19.5f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DW1d11038EncounterScript()
    {
        RegisterBoss(new D033GygesModule(), [0x38C9u]);
        RegisterBoss(new D031KottosModule(), [0x387Cu]);
        RegisterBoss(new D032IchorousIreModule(), [0x3870u]);
    }

    private sealed class D033GygesModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D033GygesModule()
            : base(Boss3Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D03Copperbell/D033Gyges.cs
            b.BaseArena(Boss3Bounds);
            b.Oid(0x38C9u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28764u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28763u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28761u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28760u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28762u, HazardShape.Donut, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
        }
    }

    private sealed class D031KottosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D031KottosModule()
            : base(Boss1Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D03Copperbell/D031Kottos.cs
            b.BaseArena(Boss1Bounds);
            b.Oid(0x387Cu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28547u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28545u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28546u, HazardShape.Cone, 30f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28544u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 9f));
        }
    }

    private sealed class D032IchorousIreModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D032IchorousIreModule()
            : base(Boss2Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D03Copperbell/D032IchorousIre.cs
            b.BaseArena(Boss2Bounds);
            b.Oid(0x3870u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28461u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28465u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28462u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }
}
