using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C02amrSavage;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 947 for duty 'c02amr_savage' (Territory 1156).
/// </summary>
public sealed class C02amrSavageEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c02amr_savage";
    public const uint MapTerritoryId = 1156u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C02amrSavageEncounterScript()
    {
        RegisterBoss(new C020STrash1Module(), [0x3FA2u]);
        RegisterBoss(new C021SShishioModule(), [0x3F4Du]);
        RegisterBoss(new C020STrash2Module(), [0x3F9Fu]);
        RegisterBoss(new C022SGoraiModule(), [0x3F63u]);
        RegisterBoss(new C023SMokoModule(), [0x3F8Eu]);
    }

    private sealed class C020STrash1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C020STrash1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -20f), 4.5f, 9.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C020Trash/C020Trash1.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -20f), 4.5f, 9.5f, 0f));
            b.Oid(0x3FA2u, 10, isBoss: true);
            b.SimpleAoe(34441u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34440u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34438u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34437u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34407u, HazardShape.Donut, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34408u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34409u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34389u, HazardShape.Donut, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34390u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34391u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34412u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34413u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34394u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34395u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34406u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34388u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 3.5f, actionId: 34405u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 3.5f, actionId: 34387u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 34411u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 34410u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 34393u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 34392u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class C021SShishioModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(0f, -100f);
        private const ushort ModIdArenaShape = 10;
        private const short ModPrioArenaShape = 20;

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C021SShishioModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C021Shishio/C021Shishio.cs
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 24.5f, 24.5f));
            b.Oid(0x3F4Du, 10, isBoss: true);
            b.SimpleAoe(33834u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33795u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33849u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33810u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ShishioArenaChangeComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 7f, actionId: 33858u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 7f, actionId: 33819u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33847u, 15f));
            ActivatePersistentComponent(new TowerComponent(this, 33846u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33808u, 15f));
            ActivatePersistentComponent(new TowerComponent(this, 33807u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        private sealed class ShishioArenaChangeComponent : EncounterComponent
        {
            public ShishioArenaChangeComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                if (Module is C021SShishioModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdArenaShape);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State != 0x00020001u || Module is not C021SShishioModule ecs)
                    return;

                if (mapEffect.Index == 0x34)
                {
                    var circle = ArenaBoundsSpec.Circle(ArenaCenter, 20f);
                    ecs.SetArenaModifierSynced(ModIdArenaShape, ModPrioArenaShape, ArenaModifierOp.ReplaceOuter, in circle);
                }
                else if (mapEffect.Index == 0x35)
                {
                    var square = ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f);
                    ecs.SetArenaModifierSynced(ModIdArenaShape, ModPrioArenaShape, ArenaModifierOp.ReplaceOuter, in square);
                }
            }
        }
    }

    private sealed class C020STrash2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C020STrash2Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(300f, 0f), 19.5f, 39.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C020Trash/C020Trash2.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(300f, 0f), 19.5f, 39.5f, 0f));
            b.Oid(0x3F9Fu, 10, isBoss: true);
            b.SimpleAoe(34442u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34439u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34430u, HazardShape.Rect, 40f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34422u, HazardShape.Rect, 40f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34429u, HazardShape.Rect, 40f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34404u, HazardShape.Rect, 40f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 34421u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 34420u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 34403u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 34402u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34418u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34400u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 34419u, invertLookAt: false));
            ActivatePersistentComponent(new Gaze(this, 34401u, invertLookAt: false));
        }
    }

    private sealed class C022SGoraiModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(300f, -120f);
        private const ushort ModIdArenaShrink = 10;
        private const short ModPrioArenaShrink = 20;

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C022SGoraiModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 22.5f, 22.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C022Gorai/C022Gorai.cs
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 22.5f, 22.5f));
            b.Oid(0x3F63u, 10, isBoss: true);
            b.SimpleAoe(34131u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34097u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new GoraiArenaChangeComponent(this));
            var wc_34085 = new WildChargeComponent(this, 34085u, 4f, lengthYalms: 50f, iconId: 0u);
            wc_34085.SetPlayerRole(0, WildChargePlayerRole.Target);
            wc_34085.SetPlayerRole(1, WildChargePlayerRole.Share);
            wc_34085.SetPlayerRole(2, WildChargePlayerRole.ShareNotFirst);
            ActivatePersistentComponent(wc_34085);
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.393f, actionId: 0u, iconId: 0u, tetherId: 89u, isTankBuster: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 34127u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 34092u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34113u, HazardShape.Rect, 46f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34065u, HazardShape.Rect, 46f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        private sealed class GoraiArenaChangeComponent : EncounterComponent
        {
            public GoraiArenaChangeComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                if (Module is C022SGoraiModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdArenaShrink);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x02 && mapEffect.State == 0x00020001u && Module is C022SGoraiModule ecs)
                {
                    var shrunk = ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f);
                    ecs.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in shrunk);
                }
            }
        }
    }

    private sealed class C023SMokoModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-200f, 0f);
        private const ushort ModIdArenaShrink = 10;
        private const short ModPrioArenaShrink = 20;

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C023SMokoModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C023Moko/C023Moko.cs
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 24.5f, 24.5f));
            b.Oid(0x3F8Eu, 10, isBoss: true);
            b.SimpleAoe(34304u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34257u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34305u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34258u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34307u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34260u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34308u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34261u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new MokoArenaChangeComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.785f, actionId: 34317u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.785f, actionId: 34275u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34306u, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34259u, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        private sealed class MokoArenaChangeComponent : EncounterComponent
        {
            public MokoArenaChangeComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                if (Module is C023SMokoModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdArenaShrink);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x2B && mapEffect.State == 0x00020001u && Module is C023SMokoModule ecs)
                {
                    var shrunk = ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f);
                    ecs.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in shrunk);
                }
            }
        }
    }
}
