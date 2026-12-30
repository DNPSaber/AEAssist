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
            b.SimpleAoe(29032u, HazardShape.Cone, 90f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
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
            b.SimpleAoe(28891u, HazardShape.Cone, 25f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28893u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(28894u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28895u, HazardShape.Donut, 30f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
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

        private static readonly ArenaBoundsSpec HandArena = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.FromPolygon(
        [
            new Vector2(-29.125f, 235.5f), new Vector2(-31.371f, 237.971f), new Vector2(-34.382f, 241.552f), new Vector2(-36.774f, 244.204f), new Vector2(-39.093f, 246.871f),
            new Vector2(-41.312f, 249.545f), new Vector2(-43.397f, 252.207f), new Vector2(-45.088f, 254.989f), new Vector2(-46.635f, 257.715f), new Vector2(-47.844f, 260.435f),
            new Vector2(-49.105f, 263.13f), new Vector2(-50.266f, 265.694f), new Vector2(-51.346f, 268.28f), new Vector2(-52.387f, 270.504f), new Vector2(-53.368f, 272.296f), new Vector2(-53.588f, 273.264f),
            new Vector2(-53.49f, 273.623f), new Vector2(-53.285f, 273.95f), new Vector2(-52.64f, 274.2f), new Vector2(-51.759f, 273.843f), new Vector2(-49.168f, 274.097f),
            new Vector2(-47.83f, 274.666f), new Vector2(-46.29f, 276.04f), new Vector2(-45.676f, 275.29f), new Vector2(-44.942f, 274.517f),
            new Vector2(-43.739f, 272.79f), new Vector2(-42.3f, 271.298f), new Vector2(-41.363f, 270.882f), new Vector2(-40.425f, 270.466f), new Vector2(-39.896f, 270.657f),
            new Vector2(-39.101f, 270.943f), new Vector2(-38.426f, 271.834f), new Vector2(-38.353f, 272.41f), new Vector2(-38.281f, 272.986f), new Vector2(-38.19f, 273.697f),
            new Vector2(-38.194f, 274.646f), new Vector2(-38.289f, 275.662f), new Vector2(-38.475f, 276.74f), new Vector2(-38.884f, 277.892f), new Vector2(-39.317f, 279.053f),
            new Vector2(-39.826f, 280.478f), new Vector2(-40.546f, 282.257f), new Vector2(-41.621f, 284.198f), new Vector2(-42.967f, 286.181f), new Vector2(-44.362f, 288.169f),
            new Vector2(-45.526f, 290.215f), new Vector2(-46.469f, 292.028f), new Vector2(-47.312f, 293.499f), new Vector2(-48.077f, 294.8f), new Vector2(-48.832f, 296.152f),
            new Vector2(-49.39f, 296.73f), new Vector2(-40.96f, 300.2f), new Vector2(-39.523f, 297.835f), new Vector2(-38.114f, 295.081f), new Vector2(-37.071f, 293.169f),
            new Vector2(-36.038f, 291.811f), new Vector2(-35.144f, 290.715f), new Vector2(-34.375f, 290.474f), new Vector2(-33.606f, 290.234f),
            new Vector2(-32.93f, 290.14f), new Vector2(-32.27f, 290.119f), new Vector2(-31.439f, 290.269f), new Vector2(-30.393f, 291.399f), new Vector2(-30.324f, 292.351f),
            new Vector2(-30.256f, 293.302f), new Vector2(-30.437f, 295.104f), new Vector2(-30.639f, 297.222f), new Vector2(-30.8f, 299.232f), new Vector2(-30.91f, 300.924f),
            new Vector2(-31.001f, 302.312f), new Vector2(-31.128f, 303.684f), new Vector2(-31.3f, 304.94f), new Vector2(-22.35f, 306.16f),
            new Vector2(-22.438f, 305.682f), new Vector2(-22.206f, 304.537f), new Vector2(-22.03f, 303.366f), new Vector2(-21.831f, 302.302f), new Vector2(-21.539f, 301.155f),
            new Vector2(-21.189f, 299.72f), new Vector2(-20.87f, 297.251f), new Vector2(-20.486f, 294.652f), new Vector2(-20.175f, 292.81f), new Vector2(-20.119f, 291.293f),
            new Vector2(-19.906f, 290.194f), new Vector2(-19.32f, 289.086f), new Vector2(-18.25f, 288.535f), new Vector2(-17.259f, 288.489f), new Vector2(-16.21f, 289.062f),
            new Vector2(-15.08f, 289.642f), new Vector2(-14.139f, 290.287f), new Vector2(-13.639f, 290.967f), new Vector2(-13.306f, 291.935f), new Vector2(-13.34f, 293.547f),
            new Vector2(-13.578f, 295.56f), new Vector2(-13.77f, 297.547f), new Vector2(-13.747f, 300.133f), new Vector2(-13.751f, 302.166f), new Vector2(-13.9f, 303.98f),
            new Vector2(-6.23f, 304.72f), new Vector2(-6.136f, 304.301f), new Vector2(-6.065f, 303.345f), new Vector2(-5.978f, 301.849f), new Vector2(-5.886f, 299.967f),
            new Vector2(-5.734f, 297.595f), new Vector2(-5.378f, 294.621f), new Vector2(-4.985f, 291.704f), new Vector2(-4.586f, 288.637f), new Vector2(-4.305f, 287.21f),
            new Vector2(-3.465f, 286.755f), new Vector2(-2.47f, 287.028f), new Vector2(-1.673f, 287.454f), new Vector2(-0.847f, 287.98f), new Vector2(0.102f, 289.346f),
            new Vector2(1.097f, 291.413f), new Vector2(2.189f, 294.027f), new Vector2(2.917f, 295.808f), new Vector2(3.31f, 297.2f), new Vector2(9.09f, 293.91f), new Vector2(8.214f, 291.819f),
            new Vector2(7.376f, 289.885f), new Vector2(6.691f, 288.32f), new Vector2(6.213f, 287.016f), new Vector2(5.972f, 285.837f), new Vector2(5.898f, 284.628f),
            new Vector2(6.015f, 283.377f), new Vector2(6.226f, 282.071f), new Vector2(6.563f, 280.707f), new Vector2(6.892f, 279.282f), new Vector2(7.125f, 277.429f),
            new Vector2(7.238f, 274.778f), new Vector2(7.331f, 271.638f), new Vector2(7.405f, 268.327f), new Vector2(7.395f, 264.881f), new Vector2(7.238f, 261.338f),
            new Vector2(6.999f, 257.713f), new Vector2(6.745f, 254.024f), new Vector2(6.497f, 250.338f), new Vector2(5.606f, 246.607f), new Vector2(4.541f, 242.959f),
            new Vector2(3.557f, 239.602f), new Vector2(2.737f, 236.809f), new Vector2(2.375f, 235.5f)
        ]));

        public A12RhalgrModule()
            : base(HandArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A12Rhalgr/A12Rhalgr.cs
            // Concave hand-shaped custom polygon arena via ComplexPolygonArena
            b.BaseArena(HandArena);
            b.Oid(0x38D6u, 10, isBoss: true);
            b.SimpleAoe(28847u, HazardShape.Rect, 90f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28848u, HazardShape.Rect, 90f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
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
            b.SimpleAoe(28960u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(29607u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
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
