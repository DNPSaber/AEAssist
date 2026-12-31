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
            : base(ArenaBoundsSpec.Rect(new Vector2(600f, 290f), 30f, 30f, 0.785f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A31Mustadio/A31Mustadio.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(600f, 290f), 30f, 30f, 0.785f));
            b.Oid(0x25B7u, 10, isBoss: true);
            b.SimpleAoe(14144u, HazardShape.Rect, 104.55f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14145u, HazardShape.Rect, 30f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14142u, HazardShape.Cone, 30f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14143u, HazardShape.Cone, 30f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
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
            ActivatePersistentComponent(new Gaze(this, 14135u, invertLookAt: true, forwardOffsetRad: 3.142f));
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
            b.CombatHint(CombatHintKind.Mitigation, actionId: 14420u, statusId: 0u, severity: 3, hintCode: "mitigation");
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
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-602.5f, -578.349f), new Vector2(-603.261f, -574.522f), new Vector2(-605.429f, -571.278f), new Vector2(-608.673f, -569.11f), new Vector2(-612.5f, -568.349f), new Vector2(-616.327f, -569.11f), new Vector2(-619.571f, -571.278f), new Vector2(-621.739f, -574.522f), new Vector2(-622.5f, -578.349f), new Vector2(-621.739f, -582.176f), new Vector2(-619.571f, -585.42f), new Vector2(-616.327f, -587.588f), new Vector2(-612.5f, -588.349f), new Vector2(-608.673f, -587.588f), new Vector2(-605.429f, -585.42f), new Vector2(-603.261f, -582.176f) }, new Vector2[] { new Vector2(-577.5f, -578.349f), new Vector2(-578.261f, -574.522f), new Vector2(-580.429f, -571.278f), new Vector2(-583.673f, -569.11f), new Vector2(-587.5f, -568.349f), new Vector2(-591.327f, -569.11f), new Vector2(-594.571f, -571.278f), new Vector2(-596.739f, -574.522f), new Vector2(-597.5f, -578.349f), new Vector2(-596.739f, -582.176f), new Vector2(-594.571f, -585.42f), new Vector2(-591.327f, -587.588f), new Vector2(-587.5f, -588.349f), new Vector2(-583.673f, -587.588f), new Vector2(-580.429f, -585.42f), new Vector2(-578.261f, -582.176f) }, new Vector2[] { new Vector2(-565f, -600f), new Vector2(-565.761f, -596.173f), new Vector2(-567.929f, -592.929f), new Vector2(-571.173f, -590.761f), new Vector2(-575f, -590f), new Vector2(-578.827f, -590.761f), new Vector2(-582.071f, -592.929f), new Vector2(-584.239f, -596.173f), new Vector2(-585f, -600f), new Vector2(-584.239f, -603.827f), new Vector2(-582.071f, -607.071f), new Vector2(-578.827f, -609.239f), new Vector2(-575f, -610f), new Vector2(-571.173f, -609.239f), new Vector2(-567.929f, -607.071f), new Vector2(-565.761f, -603.827f) }, new Vector2[] { new Vector2(-577.5f, -621.651f), new Vector2(-578.261f, -617.824f), new Vector2(-580.429f, -614.58f), new Vector2(-583.673f, -612.412f), new Vector2(-587.5f, -611.651f), new Vector2(-591.327f, -612.412f), new Vector2(-594.571f, -614.58f), new Vector2(-596.739f, -617.824f), new Vector2(-597.5f, -621.651f), new Vector2(-596.739f, -625.478f), new Vector2(-594.571f, -628.722f), new Vector2(-591.327f, -630.89f), new Vector2(-587.5f, -631.651f), new Vector2(-583.673f, -630.89f), new Vector2(-580.429f, -628.722f), new Vector2(-578.261f, -625.478f) }, new Vector2[] { new Vector2(-602.5f, -621.651f), new Vector2(-603.261f, -617.824f), new Vector2(-605.429f, -614.58f), new Vector2(-608.673f, -612.412f), new Vector2(-612.5f, -611.651f), new Vector2(-616.327f, -612.412f), new Vector2(-619.571f, -614.58f), new Vector2(-621.739f, -617.824f), new Vector2(-622.5f, -621.651f), new Vector2(-621.739f, -625.478f), new Vector2(-619.571f, -628.722f), new Vector2(-616.327f, -630.89f), new Vector2(-612.5f, -631.651f), new Vector2(-608.673f, -630.89f), new Vector2(-605.429f, -628.722f), new Vector2(-603.261f, -625.478f) }, new Vector2[] { new Vector2(-615f, -600f), new Vector2(-615.761f, -596.173f), new Vector2(-617.929f, -592.929f), new Vector2(-621.173f, -590.761f), new Vector2(-625f, -590f), new Vector2(-628.827f, -590.761f), new Vector2(-632.071f, -592.929f), new Vector2(-634.239f, -596.173f), new Vector2(-635f, -600f), new Vector2(-634.239f, -603.827f), new Vector2(-632.071f, -607.071f), new Vector2(-628.827f, -609.239f), new Vector2(-625f, -610f), new Vector2(-621.173f, -609.239f), new Vector2(-617.929f, -607.071f), new Vector2(-615.761f, -603.827f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A33ThunderGod/A33ThunderGod.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-602.5f, -578.349f), new Vector2(-603.261f, -574.522f), new Vector2(-605.429f, -571.278f), new Vector2(-608.673f, -569.11f), new Vector2(-612.5f, -568.349f), new Vector2(-616.327f, -569.11f), new Vector2(-619.571f, -571.278f), new Vector2(-621.739f, -574.522f), new Vector2(-622.5f, -578.349f), new Vector2(-621.739f, -582.176f), new Vector2(-619.571f, -585.42f), new Vector2(-616.327f, -587.588f), new Vector2(-612.5f, -588.349f), new Vector2(-608.673f, -587.588f), new Vector2(-605.429f, -585.42f), new Vector2(-603.261f, -582.176f) }, new Vector2[] { new Vector2(-577.5f, -578.349f), new Vector2(-578.261f, -574.522f), new Vector2(-580.429f, -571.278f), new Vector2(-583.673f, -569.11f), new Vector2(-587.5f, -568.349f), new Vector2(-591.327f, -569.11f), new Vector2(-594.571f, -571.278f), new Vector2(-596.739f, -574.522f), new Vector2(-597.5f, -578.349f), new Vector2(-596.739f, -582.176f), new Vector2(-594.571f, -585.42f), new Vector2(-591.327f, -587.588f), new Vector2(-587.5f, -588.349f), new Vector2(-583.673f, -587.588f), new Vector2(-580.429f, -585.42f), new Vector2(-578.261f, -582.176f) }, new Vector2[] { new Vector2(-565f, -600f), new Vector2(-565.761f, -596.173f), new Vector2(-567.929f, -592.929f), new Vector2(-571.173f, -590.761f), new Vector2(-575f, -590f), new Vector2(-578.827f, -590.761f), new Vector2(-582.071f, -592.929f), new Vector2(-584.239f, -596.173f), new Vector2(-585f, -600f), new Vector2(-584.239f, -603.827f), new Vector2(-582.071f, -607.071f), new Vector2(-578.827f, -609.239f), new Vector2(-575f, -610f), new Vector2(-571.173f, -609.239f), new Vector2(-567.929f, -607.071f), new Vector2(-565.761f, -603.827f) }, new Vector2[] { new Vector2(-577.5f, -621.651f), new Vector2(-578.261f, -617.824f), new Vector2(-580.429f, -614.58f), new Vector2(-583.673f, -612.412f), new Vector2(-587.5f, -611.651f), new Vector2(-591.327f, -612.412f), new Vector2(-594.571f, -614.58f), new Vector2(-596.739f, -617.824f), new Vector2(-597.5f, -621.651f), new Vector2(-596.739f, -625.478f), new Vector2(-594.571f, -628.722f), new Vector2(-591.327f, -630.89f), new Vector2(-587.5f, -631.651f), new Vector2(-583.673f, -630.89f), new Vector2(-580.429f, -628.722f), new Vector2(-578.261f, -625.478f) }, new Vector2[] { new Vector2(-602.5f, -621.651f), new Vector2(-603.261f, -617.824f), new Vector2(-605.429f, -614.58f), new Vector2(-608.673f, -612.412f), new Vector2(-612.5f, -611.651f), new Vector2(-616.327f, -612.412f), new Vector2(-619.571f, -614.58f), new Vector2(-621.739f, -617.824f), new Vector2(-622.5f, -621.651f), new Vector2(-621.739f, -625.478f), new Vector2(-619.571f, -628.722f), new Vector2(-616.327f, -630.89f), new Vector2(-612.5f, -631.651f), new Vector2(-608.673f, -630.89f), new Vector2(-605.429f, -628.722f), new Vector2(-603.261f, -625.478f) }, new Vector2[] { new Vector2(-615f, -600f), new Vector2(-615.761f, -596.173f), new Vector2(-617.929f, -592.929f), new Vector2(-621.173f, -590.761f), new Vector2(-625f, -590f), new Vector2(-628.827f, -590.761f), new Vector2(-632.071f, -592.929f), new Vector2(-634.239f, -596.173f), new Vector2(-635f, -600f), new Vector2(-634.239f, -603.827f), new Vector2(-632.071f, -607.071f), new Vector2(-628.827f, -609.239f), new Vector2(-625f, -610f), new Vector2(-621.173f, -609.239f), new Vector2(-617.929f, -607.071f), new Vector2(-615.761f, -603.827f) }])));
            b.Oid(0x25D7u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14172u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14161u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14187u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x25D8u, 0x25D9u], priority: 10));
            ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.InterceptTether,
                actionId: 14169u, tanksOnlyIntercept: false)
            { InterceptBlockedStatusId = 695u });
            ActivatePersistentComponent(new ChasingAoeComponent(this, 14166u, 14167u, 6f, intervalSec: 0.75f, numHits: 4, iconId: 197u, tetherId: 0u, initialDelaySec: 0f, moveDistanceYalms: 5f, shape: HazardShape.Circle, param2: 0f));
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
            b.SimpleAoe(14555u, HazardShape.Rect, 60f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14554u, HazardShape.Rect, 60f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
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
            ActivatePersistentComponent(new StackTogetherComponent(this, 55u, statusId: 0u, radiusYalms: 3f, durationSec: 5.1f, resolveActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 9781u, dropActionId: 0u, moveHintLength: 6f));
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
            ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.InterceptTether,
                actionId: 14523u, tanksOnlyIntercept: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 9646u, dropActionId: 0u, moveHintLength: 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 14493u, 15f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 14491u, 6f));
        }
    }
}
