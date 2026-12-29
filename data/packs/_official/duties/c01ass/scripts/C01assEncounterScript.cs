using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C01ass;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 878 for duty 'c01ass' (Territory 1075).
/// </summary>
public sealed class C01assEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c01ass";
    public const uint MapTerritoryId = 1075u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C01assEncounterScript()
    {
        RegisterBoss(new C010NTrash1Module(), [0x3AD3u]);
        RegisterBoss(new C011NSilkieModule(), [0x39F2u]);
        RegisterBoss(new C010NTrash2Module(), [0x3AD7u]);
        RegisterBoss(new C012NGladiatorModule(), [0x39A5u]);
        RegisterBoss(new C013NShadowcasterModule(), [0x39AAu]);
    }

    private sealed class C010NTrash1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C010NTrash1Module()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C010Trash/C010Trash1.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x3AD3u, 10, isBoss: true);
            b.SimpleAoe(31095u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31093u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31092u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31091u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31071u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31069u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31068u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31067u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31101u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31100u, HazardShape.Cone, 30f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31099u, HazardShape.Cone, 30f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31077u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31076u, HazardShape.Cone, 30f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31075u, HazardShape.Cone, 30f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31090u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31089u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31088u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31087u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31066u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31065u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31064u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31063u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31096u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31072u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 31098u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 31074u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 31097u, invertLookAt: false));
            ActivatePersistentComponent(new Gaze(this, 31073u, invertLookAt: false));
        }
    }

    private sealed class C011NSilkieModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C011NSilkieModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-335f, -155f), 29.5f, 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C011Silkie/C011Silkie.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-335f, -155f), 29.5f, 29.5f));
            b.Oid(0x39F2u, 10, isBoss: true);
            b.SimpleAoe(30605u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30604u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30603u, HazardShape.Cross, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30570u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30569u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30568u, HazardShape.Cross, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30592u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30557u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30585u, HazardShape.Cone, 60f, 1.963f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30584u, HazardShape.Cone, 60f, 1.963f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30550u, HazardShape.Cone, 60f, 1.963f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30549u, HazardShape.Cone, 60f, 1.963f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 30607u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 30572u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class C010NTrash2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C010NTrash2Module()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-68.827f, -219.903f), new Vector2(-68.827f, -177.047f), new Vector2(-1.047f, -177.047f), new Vector2(-1.047f, -219.903f) }, new Vector2[] { new Vector2(-40.261f, -220.322f), new Vector2(-40.261f, -218.078f), new Vector2(-29.739f, -218.078f), new Vector2(-29.739f, -220.322f) }])))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C010Trash/C010Trash2.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-68.827f, -219.903f), new Vector2(-68.827f, -177.047f), new Vector2(-1.047f, -177.047f), new Vector2(-1.047f, -219.903f) }, new Vector2[] { new Vector2(-40.261f, -220.322f), new Vector2(-40.261f, -218.078f), new Vector2(-29.739f, -218.078f), new Vector2(-29.739f, -220.322f) }])));
            b.Oid(0x3AD7u, 10, isBoss: true);
            b.SimpleAoe(31102u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31078u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31106u, HazardShape.Cone, 12f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31082u, HazardShape.Cone, 12f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31105u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 31104u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31081u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 31080u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 31108u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31107u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 31084u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31083u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class C012NGladiatorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C012NGladiatorModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-35f, -271f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C012Gladiator/C012Gladiator.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-35f, -271f), 19.5f, 19.5f));
            b.Oid(0x39A5u, 10, isBoss: true);
            b.SimpleAoe(30621u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30299u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30622u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30300u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30625u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30624u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30623u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30303u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30302u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30301u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30628u, HazardShape.Donut, 30f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30627u, HazardShape.Donut, 30f, 13f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30626u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30306u, HazardShape.Donut, 30f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30305u, HazardShape.Donut, 30f, 13f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30304u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new WildChargeComponent(this, 30638u, 4f, lengthYalms: 50f, iconId: 0u));
            ActivatePersistentComponent(new WildChargeComponent(this, 30316u, 4f, lengthYalms: 50f, iconId: 0u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30630u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30308u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 30653u, 8f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 30348u, 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30634u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30312u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
        }
    }

    private sealed class C013NShadowcasterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C013NShadowcasterModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C013Shadowcaster/C013Shadowcaster.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x39AAu, 10, isBoss: true);
            b.SimpleAoe(30399u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29857u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 30404u, HazardShape.Cone, 40f, 0.524f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 29869u, HazardShape.Cone, 40f, 0.524f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
