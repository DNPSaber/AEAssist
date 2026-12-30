using System.Collections.Generic;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A30shantoto;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1117 for duty 'a30shantoto' (Territory 1368).
/// </summary>
public sealed class A30shantotoEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a30shantoto";
    public const uint MapTerritoryId = 1368u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A30shantotoEncounterScript()
    {
        RegisterBoss(new A32AlexanderModule(), [0x4D5Cu]);
        RegisterBoss(new A35ShinryuParadoxModule(), [0x4D92u]);
        RegisterBoss(new A30ShantotoModule(), [0x4D9Fu]);
        RegisterBoss(new A34PromathiaModule(), [0x4DEEu]);
        RegisterBoss(new A31AlZahbiModule(), [0x4DA6u]);
        RegisterBoss(new A33AwaernModule(), [0x4DB6u]);
    }

    private sealed class A32AlexanderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A32AlexanderModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 360f), 25f, 25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A32Alexander/A32Alexander.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 360f), 25f, 25f));
            b.Oid(0x4D5Cu, 10, isBoss: true);
            b.SimpleAoe(50130u, HazardShape.Cone, 45f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50478u, HazardShape.Cone, 45f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50132u, HazardShape.Donut, 23f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50133u, HazardShape.Donut, 36f, 23f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50135u, HazardShape.Donut, 23f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50136u, HazardShape.Donut, 36f, 23f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50141u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50156u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(50169u, HazardShape.Donut, 18f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50152u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50150u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50219u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50143u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50146u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50147u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50165u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50137u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50138u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50134u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50131u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50153u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50161u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: 50849u, iconId: 471u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new StackWithIconComponent(this, 590u, 50158u, 6f, durationSec: 7f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 50163u, 6f));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 5377u));
        }
    }

    private sealed class A35ShinryuParadoxModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A35ShinryuParadoxModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(820f, -820f), 30f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A35ShinryuParadox/A35ShinryuParadox.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(820f, -820f), 30f, 20f));
            b.Oid(0x4D92u, 10, isBoss: true);
            b.SimpleAoe(49107u, HazardShape.Rect, 50f, 35f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49110u, HazardShape.Rect, 50f, 35f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49130u, HazardShape.Rect, 50f, 35f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49165u, HazardShape.Rect, 60f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49168u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49169u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49178u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49175u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49176u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49162u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49160u, HazardShape.Cone, 35f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49159u, HazardShape.DonutSector, 60f, 20f, 0.785f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49155u, HazardShape.Rect, 70f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49156u, HazardShape.Rect, 70f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49153u, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49154u, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49126u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49127u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49113u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49128u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49133u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49179u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithIconComponent(this, 305u, 49183u, 6f, durationSec: 6.1f));
            ActivatePersistentComponent(new TowerComponent(this, 49140u, defaultRadiusYalms: 2f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 49136u, iconId: 344u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [49171u, 49172u, 49173u], [0f, 10f, 20f], [10f, 20f, 30f], intervalSec: 2f));
        }
    }

    private sealed class A30ShantotoModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A30ShantotoModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -720f), 24f, 30f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A30Shantoto/A30Shantoto.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -720f), 24f, 30f, 0f));
            b.Oid(0x4D9Fu, 10, isBoss: true);
            b.SimpleAoe(50201u, HazardShape.Donut, 70f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50202u, HazardShape.Donut, 70f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50190u, HazardShape.Rect, 25f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50188u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50189u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50191u, HazardShape.Rect, 35f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50186u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50184u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50203u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50196u, HazardShape.Rect, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50194u, HazardShape.Rect, 21f, 6.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50208u, HazardShape.Rect, 80f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50187u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50193u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50215u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SuperiorStoneIIArenaComponent(this));
            ActivatePersistentComponent(new StackWithCastComponent(this, 50185u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 50211u, 6f, repeatActionId: 50212u, repeatCount: 3));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 50204u, 5f));
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 50214u, iconId: 0u));
        }

        private sealed class SuperiorStoneIIArenaComponent : EncounterComponent
        {
            private const ushort ModIdCutoffs = 10;
            private const short ModPrioCutoffs = 20;
            private const uint AidSuperiorStoneIITelegraph = 50194u;
            private const uint AidSuperiorStoneII = 50193u;
            private const uint AidGroundbreakingQuake1 = 50196u;
            private static readonly Vector2[] BaseRect =
            [
                new Vector2(-24f, -750f),
                new Vector2(24f, -750f),
                new Vector2(24f, -690f),
                new Vector2(-24f, -690f)
            ];
            private readonly List<Vector2[]> _cutoffs = new(8);
            private bool _arenaActive;

            public SuperiorStoneIIArenaComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _arenaActive = false;
                _cutoffs.Clear();
                Module.ClearArenaModifier(ModIdCutoffs);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSuperiorStoneIITelegraph)
                    return;
                var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                var center = caster.PosXZ + (dir * 10.5f);
                var right = new Vector2(-dir.Y, dir.X) * 6.1f;
                var fwd = dir * 10.5f;
                _cutoffs.Add([center - right - fwd, center + right - fwd, center + right + fwd, center - right + fwd]);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSuperiorStoneII && _cutoffs.Count > 0)
                {
                    _arenaActive = true;
                    var bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([BaseRect], _cutoffs));
                    Module.SetArenaModifier(ModIdCutoffs, ModPrioCutoffs, ArenaModifierOp.ReplaceOuter, in bounds);
                }
                else if (cast.ActionId == AidGroundbreakingQuake1)
                {
                    _arenaActive = false;
                    _cutoffs.Clear();
                    Module.ClearArenaModifier(ModIdCutoffs);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_arenaActive && (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead || !world.Player.InCombat))
                {
                    _arenaActive = false;
                    _cutoffs.Clear();
                    Module.ClearArenaModifier(ModIdCutoffs);
                }
            }
        }
    }

    private sealed class A34PromathiaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A34PromathiaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-820f, -820f), 25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A34Promathia/A34Promathia.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-820f, -820f), 25f));
            b.Oid(0x4DEEu, 10, isBoss: true);
            b.SimpleAoe(50321u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(50323u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(50322u, HazardShape.Donut, 50f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(50324u, HazardShape.Donut, 50f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50353u, HazardShape.Rect, 16f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50354u, HazardShape.Rect, 16f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50565u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50332u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50329u, HazardShape.Rect, 50f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50328u, HazardShape.Cone, 40f, 0.201f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50355u, HazardShape.Rect, 7f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50351u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50331u, HazardShape.Rect, 50f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50320u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50343u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50344u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50347u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50694u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50317u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 466u, 6f, durationSec: 5f, clearActionId: 50341u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 50340u, 6f));
            ActivatePersistentComponent(new TowerComponent(this, 50335u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
            ActivatePersistentComponent(new KnockbackComponent(this, 50349u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4DF0u], priority: 10));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 344u, 6f, durationSec: 4f, clearActionId: 50338u));
        }
    }

    private sealed class A31AlZahbiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A31AlZahbiModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(721f, 720f), 25f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A31AlZahbi/A31AlZahbi.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(721f, 720f), 25f, 20f, 0f));
            b.Oid(0x4DA6u, 10, isBoss: true);
            b.SimpleAoe(50101u, HazardShape.Rect, 55f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50098u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50099u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50091u, HazardShape.Rect, 40f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50094u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50659u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50482u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50086u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50085u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50100u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50103u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50092u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 50102u, invertLookAt: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 13f, 0f, actionId: 50090u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new KnockbackComponent(this, 50481u, 22f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new ExaflareComponent(this, 50096u, 50097u, 7f, 8f, 2f, totalExplosions: 3));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4DA4u, 0x4DB5u, 0x4DA3u, 0x4DB4u, 0x4DA5u, 0x4DA7u, 0x4DA6u, 0x4DA9u, 0x4DA8u, 0x4DAAu, 0x4DABu], priority: 10));
        }
    }

    private sealed class A33AwaernModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A33AwaernModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-720f, 720f), 30f, 24f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A33Awaern/A33Awaern.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-720f, 720f), 30f, 24f, 0f));
            b.Oid(0x4DB6u, 10, isBoss: true);
            b.SimpleAoe(50487u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50105u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50106u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50486u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 50502u, 6f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4DB7u], priority: 10));
        }
    }
}
