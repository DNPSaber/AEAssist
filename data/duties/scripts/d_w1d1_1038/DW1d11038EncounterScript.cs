using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DW1d11038;

/// <summary>
/// Generated from BossModReborn CFC 3 for duty 'd_w1d1_1038' (Territory 1038).
/// </summary>
public sealed class DW1d11038EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_w1d1_1038";
    public const uint MapTerritoryId = 1038u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DW1d11038EncounterScript()
    {
        RegisterBoss(new D033GygesModule(), [0x38C9u]);
        RegisterBoss(new D031KottosModule(), [0x387Cu]);
        RegisterBoss(new D032IchorousIreModule(), [0x3870u]);
    }

    private sealed class D033GygesModule : EncounterModule
    {
        public D033GygesModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-100f, 6f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D03Copperbell/D033Gyges.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28763u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28761u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28760u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28762u, HazardShape.Donut, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 28764u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class D031KottosModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(43f, -89.8f),
            14.75f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(42.9f, -105.9f), 20f, 2f),
                ArenaCutout.Circle(new Vector2(39.5f, -74.4f), 1.5f),
                ArenaCutout.Circle(new Vector2(47.5f, -74.4f), 1.8f),
            ]);

        public D031KottosModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D03Copperbell/D031Kottos.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28546u, HazardShape.Cone, 30f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28544u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 28547u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 28545u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class D032IchorousIreModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(27f, 114f),
            19.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(37.5f, 95f), 20f, 2.4f, -25f * (MathF.PI / 180f)),
                ArenaCutout.Rect(new Vector2(6f, 112f), 20f, 1.75f, -270f * (MathF.PI / 180f)),
            ]);

        public D032IchorousIreModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D03Copperbell/D032IchorousIre.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28465u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28462u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 28461u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }
}
