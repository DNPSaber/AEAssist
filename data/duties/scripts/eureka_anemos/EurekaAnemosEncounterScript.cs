using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.EurekaAnemos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 283 for duty 'eureka_anemos' (Territory 732).
/// </summary>
public sealed class EurekaAnemosEncounterScript : MultiBossEncounterScript
{
    public const string Key = "eureka_anemos";
    public const uint MapTerritoryId = 732u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public EurekaAnemosEncounterScript()
    {
        RegisterBoss(new SabotenderCorridoModule(), [0x2163u]);
        RegisterBoss(new LordOfAnemosModule(), [0x2127u]);
        RegisterBoss(new TelesModule(), [0x2164u]);
        RegisterBoss(new EmperorOfAnemosModule(), [0x2126u]);
        RegisterBoss(new CallistoModule(), [0x2180u]);
        RegisterBoss(new NumberModule(), [0x217Eu]);
        RegisterBoss(new JahannamModule(), [0x217Du]);
        RegisterBoss(new AmemetModule(), [0x2165u]);
        RegisterBoss(new CaymModule(), [0x2021u]);
        RegisterBoss(new BombadeelModule(), [0x2022u]);
        RegisterBoss(new SerketModule(), [0x2124u]);
        RegisterBoss(new PolyphemusModule(), [0x2166u]);
        RegisterBoss(new SimurghsStriderModule(), [0x2123u]);
        RegisterBoss(new KingHazmatModule(), [0x2177u]);
        RegisterBoss(new FafnirModule(), [0x2125u]);
        RegisterBoss(new PazuzuModule(), [0x205Fu]);
    }

    private sealed class SabotenderCorridoModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SabotenderCorridoModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/SabotenderCorrido.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2163u, 10, isBoss: true);
            b.SimpleAoe(10876u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 10730u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class LordOfAnemosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public LordOfAnemosModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/LordOfAnemos.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2127u, 10, isBoss: true);
            b.SimpleAoe(10976u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 10972u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 10974u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
        }
    }

    private sealed class TelesModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public TelesModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Teles.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2164u, 10, isBoss: true);
            b.SimpleAoe(10740u, HazardShape.Donut, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10738u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 10741u, 6f));
        }
    }

    private sealed class EmperorOfAnemosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public EmperorOfAnemosModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/EmperorOfAnemos.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2126u, 10, isBoss: true);
            b.SimpleAoe(10842u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10841u, HazardShape.Cone, 11.8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class CallistoModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public CallistoModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Callisto.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2180u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 10869u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class NumberModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public NumberModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Number.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x217Eu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x217Fu, 0x21EDu, 0x21EEu, 0x21ECu], priority: 10));
        }
    }

    private sealed class JahannamModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public JahannamModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Jahannam.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x217Du, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 10968u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10967u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 10967u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class AmemetModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AmemetModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Amemet.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2165u, 10, isBoss: true);
            b.SimpleAoe(10846u, HazardShape.Cone, 44.9f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10848u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class CaymModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public CaymModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Caym.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2021u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 10852u, invertLookAt: false));
        }
    }

    private sealed class BombadeelModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public BombadeelModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Bombadeel.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2022u, 10, isBoss: true);
            b.SimpleAoe(10860u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class SerketModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SerketModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Serket.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2124u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 10700u, 5f));
        }
    }

    private sealed class PolyphemusModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public PolyphemusModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Polyphemus.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2166u, 10, isBoss: true);
            b.SimpleAoe(10866u, HazardShape.Rect, 19f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10865u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10862u, HazardShape.Circle, 26f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class SimurghsStriderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SimurghsStriderModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/SimurghsStrider.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2123u, 10, isBoss: true);
            b.SimpleAoe(10751u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class KingHazmatModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public KingHazmatModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/KingHazmat.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2177u, 10, isBoss: true);
            b.SimpleAoe(10747u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2178u], priority: 10));
        }
    }

    private sealed class FafnirModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public FafnirModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Fafnir.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2125u, 10, isBoss: true);
            b.SimpleAoe(10681u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10677u, HazardShape.Cone, 31.84f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10679u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 10885u, 6f));
        }
    }

    private sealed class PazuzuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public PazuzuModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Foray/Anemos/Pazuzu.cs
            // Unbounded reason: Open-world Eureka Anemos NM (BMR AnemosNM : SimpleBossModule)
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x205Fu, 10, isBoss: true);
            b.SimpleAoe(10729u, HazardShape.Circle, 8.08f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10727u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10726u, HazardShape.Cone, 11f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10400u, HazardShape.Cone, 12.75f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10398u, HazardShape.Rect, 41f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10391u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10390u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 10399u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10393u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x216Fu, 0x2170u], priority: 10));
        }
    }
}
