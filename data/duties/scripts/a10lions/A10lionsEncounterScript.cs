using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A10lions;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 866 for duty 'a10lions' (Territory 1054).
/// </summary>
public sealed class A10lionsEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a10lions";
    public const uint MapTerritoryId = 1054u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A10lionsEncounterScript()
    {
        RegisterBoss(new A11ByregotModule(), [0x390Bu]);
        RegisterBoss(new A10RhalgrEmissaryModule(), [0x38FAu]);
        RegisterBoss(new A12RhalgrModule(), [0x38D6u]);
        RegisterBoss(new A10LionsModule(), [0x38DAu]);
        RegisterBoss(new A13AzeymaModule(), [0x38D1u]);
        RegisterBoss(new A14NaldthalModule(), [0x3903u]);
    }

    private sealed class A11ByregotModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A11ByregotModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 700f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A11Byregot/A11Byregot.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 700f), 24.5f, 24.5f));
            b.Oid(0x390Bu, 10, isBoss: true);
            b.SimpleAoe(29032u, HazardShape.Cone, 90f, 0.393f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(29044u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29042u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29040u, HazardShape.Rect, 50f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29274u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29031u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 29046u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 29029u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 10f, 0.785f, actionId: 29045u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new ExaflareComponent(this, 29037u, 29038u, 7f, 8.5f, 0.6f, totalExplosions: 5));
            ActivatePersistentComponent(new ExaflareComponent(this, 28749u, 28750u, 7f, 8.5f, 1.4f, totalExplosions: 2));
        }
    }

    private sealed class A10RhalgrEmissaryModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10RhalgrEmissaryModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(73.941f, 516.059f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A10RhalgrEmissary/A10RhalgrEmissary.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(73.941f, 516.059f), 20f));
            b.Oid(0x38FAu, 10, isBoss: true);
            b.SimpleAoe(28891u, HazardShape.Cone, 25f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(28893u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(28894u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(28895u, HazardShape.Donut, 30f, 20f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(28896u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28898u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 28899u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 28900u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 13f, 1.047f, actionId: 28889u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        }
    }

    private sealed class A12RhalgrModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A12RhalgrModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A12Rhalgr/A12Rhalgr.cs
            // Unbounded reason: Concave non-convex hand-shaped custom polygon arena; single bounding shape spans gaps between fingers
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x38D6u, 10, isBoss: true);
            b.SimpleAoe(28847u, HazardShape.Rect, 90f, 20f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(28848u, HazardShape.Rect, 90f, 20f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(28851u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(29147u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29152u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29149u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(28859u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28857u, HazardShape.Cone, 50f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29460u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28854u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 28837u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 28858u, 5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 28852u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new KnockbackComponent(this, 28856u, 50f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class A10LionsModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10LionsModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-677.256f, -606.256f), 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A10Lions/A10Lions.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-677.256f, -606.256f), 20f));
            b.Oid(0x38DAu, 10, isBoss: true);
            b.SimpleAoe(29134u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29135u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29375u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29136u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29141u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29376u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29138u, HazardShape.Donut, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29142u, HazardShape.Donut, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29377u, HazardShape.Donut, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 29143u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class A13AzeymaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A13AzeymaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-750f, -750f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A13Azeyma/A13Azeyma.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-750f, -750f), 29.5f));
            b.Oid(0x38D1u, 10, isBoss: true);
            b.SimpleAoe(28802u, HazardShape.Cone, 30f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28803u, HazardShape.Cone, 30f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28804u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(28811u, HazardShape.Rect, 30f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28814u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(28819u, HazardShape.DonutSector, 30f, 20f, 0.785f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28820u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(28825u, HazardShape.Circle, 40f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28823u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29166u, HazardShape.Cross, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28828u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29374u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 28833u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 28827u, 15f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 28831u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        }
    }

    private sealed class A14NaldthalModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A14NaldthalModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(750f, -750f), 29f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A14Naldthal/A14Naldthal.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(750f, -750f), 29f));
            b.Oid(0x3903u, 10, isBoss: true);
            b.SimpleAoe(28960u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(29607u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(29609u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29637u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(29638u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(29634u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(29635u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(29746u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29745u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29748u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28970u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28944u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29368u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29370u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 28904u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 28905u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 28961u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 29561u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 29562u, statusId: 0u, severity: 5, hintCode: "enrage");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x38A1u], priority: 10));
            ActivatePersistentComponent(new StackWithCastComponent(this, 28973u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 28957u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.262f, actionId: 29645u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 28955u, iconId: 0u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 28959u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 29613u, lengthYalms: 40f, halfWidthYalms: 3f, durationSec: 6f, castActionId: 29612u));
            ActivatePersistentComponent(new ChasingAoeComponent(this, 29639u, 29640u, 6f, intervalSec: 1.5f, numHits: 5, iconId: 340u));
            ActivatePersistentComponent(new KnockbackComponent(this, 29744u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 29747u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 29749u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }
}
