using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A31mustadio;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 636 for duty 'a31mustadio' (Territory 826).
/// </summary>
public sealed class A31mustadioEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a31mustadio";
    public const uint MapTerritoryId = 826u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A31mustadioEncounterScript()
    {
        RegisterBoss(new A31MustadioModule(), [0x25B7u]);
        RegisterBoss(new A32AgriasModule(), [0x261Fu]);
        RegisterBoss(new A33ThunderGodModule(), [0x25D7u]);
        RegisterBoss(new A34UltimaP1Module(), [0x2604u]);
        RegisterBoss(new A35UltimaP2Module(), [0x25A9u]);
    }

    private sealed class A31MustadioModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A31MustadioModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(600f, 290f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A31Mustadio/A31Mustadio.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(600f, 290f), 30f, 30f));
            b.Oid(0x25B7u, 10, isBoss: true);
            b.SimpleAoe(14144u, HazardShape.Rect, 104.55f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14145u, HazardShape.Rect, 30f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 14137u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14139u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 14147u, 6f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2009696u, dropActionId: 0u));
        }
    }

    private sealed class A32AgriasModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A32AgriasModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(600f, -54f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A32Agrias/A32Agrias.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(600f, -54f), 30f));
            b.Oid(0x261Fu, 10, isBoss: true);
            b.SimpleAoe(14430u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14419u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14438u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14423u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14433u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14439u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2623u, 0x2624u, 0x2625u, 0x2626u], priority: 10));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: 14425u, iconId: 0u, tetherId: 2u, isTankBuster: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 14437u, 6f));
        }
    }

    private sealed class A33ThunderGodModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A33ThunderGodModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-600f, -600f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A33ThunderGod/A33ThunderGod.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-600f, -600f), 20f));
            b.Oid(0x25D7u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14172u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14161u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x25D8u, 0x25D9u], priority: 10));
            ActivatePersistentComponent(new TetherComponent(this, 14169u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 170u, 5f, durationSec: 8f, clearActionId: 14174u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 70f, 3f, actionId: 14180u, iconId: 0u, tetherId: 50u, isTankBuster: false));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 14184u, 6f, durationSec: 5.1f));
        }
    }

    private sealed class A34UltimaP1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A34UltimaP1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(600f, -600f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A34UltimaP1/A34UltimaP1.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(600f, -600f), 30f, 30f));
            b.Oid(0x2604u, 10, isBoss: true);
            b.SimpleAoe(14549u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14539u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15480u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14544u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14545u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14509u, HazardShape.Rect, 15f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14487u, HazardShape.Rect, 70f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14488u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14490u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14548u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x263Au], priority: 10));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 9781u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 14491u, 6f));
        }
    }

    private sealed class A35UltimaP2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A35UltimaP2Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(600f, -600f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A35UltimaP2/A35UltimaP2.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(600f, -600f), 30f, 30f));
            b.Oid(0x25A9u, 10, isBoss: true);
            b.StayMoveStatus(1072u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(14509u, HazardShape.Rect, 15f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14507u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14521u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14526u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14505u, HazardShape.Rect, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14504u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14490u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 14506u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 14523u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 9646u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 14493u, 15f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 14491u, 6f));
        }
    }
}
