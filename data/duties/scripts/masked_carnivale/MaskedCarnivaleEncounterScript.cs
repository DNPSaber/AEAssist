using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.MaskedCarnivale;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 610 for duty 'masked_carnivale' (Territory 796).
/// </summary>
public sealed class MaskedCarnivaleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "masked_carnivale";
    public const uint MapTerritoryId = 796u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public MaskedCarnivaleEncounterScript()
    {
        RegisterBoss(new Stage27Module(), [0x2CF8u]);
        RegisterBoss(new Stage01Module(), [0x25BEu]);
        RegisterBoss(new Stage03Module(), [0x25D4u]);
        RegisterBoss(new Stage05Module(), [0x25CCu]);
        RegisterBoss(new Stage09Module(), [0x242Du]);
        RegisterBoss(new Stage10Module(), [0x2717u]);
        RegisterBoss(new Stage15Module(), [0x26F9u]);
        RegisterBoss(new Stage23Module(), [0x2732u]);
        RegisterBoss(new Stage28Module(), [0x2CD2u]);
        RegisterBoss(new Stage11Act1Module(), [0x2718u]);
        RegisterBoss(new Stage20Act1Module(), [0x272Au]);
        RegisterBoss(new Stage02Act1Module(), [0x25C0u]);
        RegisterBoss(new Stage04Act1Module(), [0x25C8u]);
        RegisterBoss(new Stage06Act1Module(), [0x25CDu]);
        RegisterBoss(new Stage07Act1Module(), [0x2703u]);
        RegisterBoss(new Stage12Act1Module(), [0x271Au]);
        RegisterBoss(new Stage13Act1Module(), [0x26F5u]);
        RegisterBoss(new Stage14Act1Module(), [0x271Du]);
        RegisterBoss(new Stage16Act1Module(), [0x26F2u]);
        RegisterBoss(new Stage17Act1Module(), [0x2720u]);
        RegisterBoss(new Stage18Act1Module(), [0x2724u]);
        RegisterBoss(new Stage19Act1Module(), [0x2727u]);
        RegisterBoss(new Stage21Act1Module(), [0x272Fu]);
        RegisterBoss(new Stage22Act1Module(), [0x26FCu]);
        RegisterBoss(new Stage24Act1Module(), [0x2735u]);
        RegisterBoss(new Stage25Act1Module(), [0x2678u]);
        RegisterBoss(new Stage08Act1Module(), [0x2708u]);
        RegisterBoss(new Stage26Act1Module(), [0x2C84u]);
        RegisterBoss(new Stage29Act1Module(), [0x2C5Bu]);
        RegisterBoss(new Stage30Act1Module(), [0x2C67u]);
        RegisterBoss(new Stage31Act1Module(), [0x30F5u]);
        RegisterBoss(new Stage32Act1Module(), [0x3FA5u]);
        RegisterBoss(new Stage11Act2Module(), [0x2719u]);
        RegisterBoss(new Stage20Act2Module(), [0x272Bu]);
        RegisterBoss(new Stage02Act2Module(), [0x25C1u]);
        RegisterBoss(new Stage04Act2Module(), [0x25D5u]);
        RegisterBoss(new Stage17Act2Module(), [0x2721u]);
        RegisterBoss(new Stage06Act2Module(), [0x26FFu]);
        RegisterBoss(new Stage07Act2Module(), [0x2705u]);
        RegisterBoss(new Stage08Act2Module(), [0x270Bu]);
        RegisterBoss(new Stage12Act2Module(), [0x271Bu]);
        RegisterBoss(new Stage13Act2Module(), [0x26F8u]);
        RegisterBoss(new Stage14Act2Module(), [0x271Eu]);
        RegisterBoss(new Stage16Act2Module(), [0x26F4u]);
        RegisterBoss(new Stage18Act2Module(), [0x2725u]);
        RegisterBoss(new Stage19Act2Module(), [0x2728u]);
        RegisterBoss(new Stage21Act2Module(), [0x2730u]);
        RegisterBoss(new Stage22Act2Module(), [0x26FEu]);
        RegisterBoss(new Stage24Act2Module(), [0x2736u]);
        RegisterBoss(new Stage25Act2Module(), [0x267Fu]);
        RegisterBoss(new Stage26Act2Module(), [0x2C58u]);
        RegisterBoss(new Stage29Act2Module(), [0x2C5Du]);
        RegisterBoss(new Stage30Act2Module(), [0x2C6Au]);
        RegisterBoss(new Stage31Act2Module(), [0x30F7u]);
        RegisterBoss(new Stage32Act2Module(), [0x3FA7u]);
        RegisterBoss(new Stage20Act3Module(), [0x272Cu]);
        RegisterBoss(new Stage07Act3Module(), [0x2706u]);
        RegisterBoss(new Stage24Act3Module(), [0x2739u]);
        RegisterBoss(new Stage25Act3Module(), [0x2680u]);
        RegisterBoss(new Stage30Act3Module(), [0x2C6Cu]);
    }

    private sealed class Stage27Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage27Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage27LockUpYourSnorters/Stage27.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2CF8u, 10, isBoss: true);
            b.SimpleAoe(19258u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 19266u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage01Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage01Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage01AllsWellThatStartsWell/Stage01.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x25BEu, 10, isBoss: true);
            b.SimpleAoe(14199u, HazardShape.Cone, 9.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage03Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage03Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage03WaitingForGolem/Stage03.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x25D4u, 10, isBoss: true);
            b.SimpleAoe(14363u, HazardShape.Cone, 14f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14365u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002922u, dropActionId: 14364u));
        }
    }

    private sealed class Stage05Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage05Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage05TheThreepennyTurtles/Stage05.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x25CCu, 10, isBoss: true);
        }
    }

    private sealed class Stage09Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage09Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage09ToKillAMockingslime/Stage09.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x242Du, 10, isBoss: true);
            b.SimpleAoe(15057u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14265u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2006173u, dropActionId: 15057u));
        }
    }

    private sealed class Stage10Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage10Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage10ALittleKnightMusic/Stage10.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2717u, 10, isBoss: true);
            b.SimpleAoe(14722u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14728u, HazardShape.Cone, 10.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14727u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14726u, HazardShape.Cone, 9.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14725u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14721u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14720u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14719u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14724u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage15Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage15Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage15TheMeNobodyNodes/Stage15.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x26F9u, 10, isBoss: true);
            b.SimpleAoe(14899u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14968u, HazardShape.Cone, 7.1f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14970u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14892u, HazardShape.Circle, 12.3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14891u, HazardShape.Rect, 32.3f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14890u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage23Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage23Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage23BehemothsAndBroomsticks/Stage23.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2732u, 10, isBoss: true);
            b.SimpleAoe(15261u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15256u, HazardShape.Cone, 55.8f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15258u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 15257u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 10035u, dropActionId: 0u));
        }
    }

    private sealed class Stage28Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage28Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage28DangerousWhenDead/Stage28.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2CD2u, 10, isBoss: true);
            b.SimpleAoe(19059u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(19064u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(19067u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(19082u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 19051u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 19057u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 19084u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 19056u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 19053u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2009594u, dropActionId: 0u));
            ActivatePersistentComponent(new ForcedMarchComponent(this, 1958u, backwardStatusId: 1959u, leftStatusId: 1960u, rightStatusId: 1961u, marchDistanceYalms: 4f));
        }
    }

    private sealed class Stage11Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage11Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage11SomeLikeItExcruciatinglyHot/Stage11Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2718u, 10, isBoss: true);
        }
    }

    private sealed class Stage20Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage20Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage20MissTyphon/Stage20Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x272Au, 10, isBoss: true);
            b.SimpleAoe(14706u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 14704u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 14704u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage02Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage02Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage02MuchAdoAboutPudding/Stage02Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x25C0u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14265u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage04Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage04Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage04GentlemanPreferSwords/Stage04Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x25C8u, 10, isBoss: true);
        }
    }

    private sealed class Stage06Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), 25f, 0f, [ArenaCutout.Rect(new Vector2(100f, 100f), 4.9f, 4.9f, 0.7853982f)]);

        public Stage06Act1Module()
            : base(BmrArena)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage06EyeSociety/Stage06Act1.cs
            b.BaseArena(BmrArena);
            b.Oid(0x25CDu, 10, isBoss: true);
            b.SimpleAoe(14692u, HazardShape.Cone, 42.53f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage07Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage07Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage07AChorusSlime/Stage07Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2703u, 10, isBoss: true);
        }
    }

    private sealed class Stage12Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage12Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage12ThePlantomOfTheOpera/Stage12Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x271Au, 10, isBoss: true);
        }
    }

    private sealed class Stage13Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage13Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage13BeautyAndABeast/Stage13Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x26F5u, 10, isBoss: true);
            b.SimpleAoe(14879u, HazardShape.Cone, 7.4f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage14Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), 25f, 0f, [ArenaCutout.Rect(new Vector2(90f, 94.75f), 5f, 0.25f), ArenaCutout.Rect(new Vector2(94.75f, 92f), 3.011341f, 0.25f, 1.5704473f), ArenaCutout.Rect(new Vector2(110f, 94.75f), 5f, 0.25f), ArenaCutout.Rect(new Vector2(105.25f, 92f), 3.011341f, 0.25f, 1.5707964f)]);

        public Stage14Act1Module()
            : base(BmrArena)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage14BlobsInTheWoods/Stage14Act1.cs
            b.BaseArena(BmrArena);
            b.Oid(0x271Du, 10, isBoss: true);
        }
    }

    private sealed class Stage16Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage16Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage16SunsetBullevard/Stage16Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x26F2u, 10, isBoss: true);
        }
    }

    private sealed class Stage17Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage17Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage17TheSwordOfMusic/Stage17Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2720u, 10, isBoss: true);
            b.SimpleAoe(14760u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14759u, HazardShape.Rect, 6f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage18Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage18Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage18MidsummerNightsExplosion/Stage18Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2724u, 10, isBoss: true);
            b.SimpleAoe(15052u, HazardShape.Cone, 15f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15050u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15051u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15054u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 4f, actionId: 15055u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class Stage19Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage19Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage19OnAClearDayYouCanSmellForever/Stage19Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2727u, 10, isBoss: true);
            b.SimpleAoe(15075u, HazardShape.Rect, 11.775f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15074u, HazardShape.Cone, 17.775f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15076u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2009593u, dropActionId: 15076u));
        }
    }

    private sealed class Stage21Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage21Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage21ChimeraOnAHotTinRoof/Stage21Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x272Fu, 10, isBoss: true);
            b.SimpleAoe(15064u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15063u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage22Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage22Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage22HereComesTheBoom/Stage22Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x26FCu, 10, isBoss: true);
        }
    }

    private sealed class Stage24Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage24Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage24AmazingTechnicolorPitFiends/Stage24Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2735u, 10, isBoss: true);
            b.SimpleAoe(15316u, HazardShape.Cone, 5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15317u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15318u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage25Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage25Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage25DirtyRottenAzulmagia/Stage25Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2678u, 10, isBoss: true);
            b.SimpleAoe(14775u, HazardShape.Donut, 30f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14774u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14765u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14764u, HazardShape.Donut, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14763u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14767u, HazardShape.Cone, 36.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14766u, HazardShape.Rect, 51.2f, 45f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage08Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage08Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage08BombedyOfErrors/Stage08Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2708u, 10, isBoss: true);
        }
    }

    private sealed class Stage26Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage26Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage26PapaMia/Stage26Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2C84u, 10, isBoss: true);
            b.SimpleAoe(18687u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18686u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 18688u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage29Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage29Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage29RedFraughtAndBlue/Stage29Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2C5Bu, 10, isBoss: true);
            b.StayMoveStatus(960u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(18699u, HazardShape.Rect, 74f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18698u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18696u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18895u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18692u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18694u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18691u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18690u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 18689u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 18689u, 50f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage30Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage30Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage30TheCatchOfTheSiegfried/Stage30Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2C67u, 10, isBoss: true);
            b.SimpleAoe(18836u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18837u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18890u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18846u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }
    }

    private sealed class Stage31Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage31Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage31AnythingGogos/Stage31Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x30F5u, 10, isBoss: true);
            b.SimpleAoe(23110u, HazardShape.Rect, 70.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23112u, HazardShape.Cone, 50f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23101u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23105u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23115u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 23114u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23113u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23097u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }
    }

    private sealed class Stage32Act1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage32Act1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage32AGoldenOpportunity/Stage32Act1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x3FA5u, 10, isBoss: true);
            b.SimpleAoe(34455u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34446u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34450u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34448u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34449u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 34589u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34453u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34451u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34460u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 34463u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 34462u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 34460u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage11Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), 25f, 0f, [ArenaCutout.Rect(new Vector2(110f, 110f), 1.9f, 1.9f, 0.7853982f), ArenaCutout.Rect(new Vector2(90f, 110f), 1.9f, 1.9f, 0.7853982f), ArenaCutout.Rect(new Vector2(110f, 90f), 1.9f, 1.9f, 0.7853982f), ArenaCutout.Rect(new Vector2(90f, 90f), 1.9f, 1.9f, 0.7853982f)]);

        public Stage11Act2Module()
            : base(BmrArena)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage11SomeLikeItExcruciatinglyHot/Stage11Act2.cs
            b.BaseArena(BmrArena);
            b.Oid(0x2719u, 10, isBoss: true);
        }
    }

    private sealed class Stage20Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage20Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage20MissTyphon/Stage20Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x272Bu, 10, isBoss: true);
            b.SimpleAoe(14717u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14713u, HazardShape.Cone, 13.1f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14714u, HazardShape.Circle, 11.1f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14718u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14712u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage02Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage02Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage02MuchAdoAboutPudding/Stage02Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x25C1u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14265u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage04Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage04Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage04GentlemanPreferSwords/Stage04Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x25D5u, 10, isBoss: true);
            b.SimpleAoe(14366u, HazardShape.Rect, 77.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14368u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14369u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage17Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage17Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage17TheSwordOfMusic/Stage17Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2721u, 10, isBoss: true);
            b.SimpleAoe(14759u, HazardShape.Rect, 6f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15047u, HazardShape.Rect, 77.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14760u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15049u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002331u, dropActionId: 15048u));
        }
    }

    private sealed class Stage06Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage06Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage06EyeSociety/Stage06Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x26FFu, 10, isBoss: true);
            b.SimpleAoe(14694u, HazardShape.Cone, 7.35f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14692u, HazardShape.Cone, 42.53f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage07Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), 25f, 0f, [ArenaCutout.Rect(new Vector2(110f, 110f), 1.9f, 1.9f, 0.7853982f), ArenaCutout.Rect(new Vector2(90f, 110f), 1.9f, 1.9f, 0.7853982f), ArenaCutout.Rect(new Vector2(110f, 90f), 1.9f, 1.9f, 0.7853982f), ArenaCutout.Rect(new Vector2(90f, 90f), 1.9f, 1.9f, 0.7853982f)]);

        public Stage07Act2Module()
            : base(BmrArena)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage07AChorusSlime/Stage07Act2.cs
            b.BaseArena(BmrArena);
            b.Oid(0x2705u, 10, isBoss: true);
        }
    }

    private sealed class Stage08Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), 25f, 0f, [ArenaCutout.Rect(new Vector2(90f, 94.75f), 5f, 0.25f), ArenaCutout.Rect(new Vector2(94.75f, 92f), 3.011341f, 0.25f, 1.5704473f), ArenaCutout.Rect(new Vector2(110f, 94.75f), 5f, 0.25f), ArenaCutout.Rect(new Vector2(105.25f, 92f), 3.011341f, 0.25f, 1.5707964f)]);

        public Stage08Act2Module()
            : base(BmrArena)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage08BombedyOfErrors/Stage08Act2.cs
            b.BaseArena(BmrArena);
            b.Oid(0x270Bu, 10, isBoss: true);
            b.SimpleAoe(14708u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14680u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage12Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage12Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage12ThePlantomOfTheOpera/Stage12Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x271Bu, 10, isBoss: true);
            b.SimpleAoe(14754u, HazardShape.Cone, 46.96f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14751u, HazardShape.Cone, 16.96f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14753u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 14752u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }
    }

    private sealed class Stage13Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage13Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage13BeautyAndABeast/Stage13Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x26F8u, 10, isBoss: true);
            b.SimpleAoe(14887u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14881u, HazardShape.Rect, 42f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14889u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14888u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14884u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14880u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14882u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15045u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 14951u, invertLookAt: false));
        }
    }

    private sealed class Stage14Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), 25f, 0f, [ArenaCutout.Rect(new Vector2(100f, 100f), 4.9f, 4.9f, 0.7853982f)]);

        public Stage14Act2Module()
            : base(BmrArena)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage14BlobsInTheWoods/Stage14Act2.cs
            b.BaseArena(BmrArena);
            b.Oid(0x271Eu, 10, isBoss: true);
        }
    }

    private sealed class Stage16Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage16Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage16SunsetBullevard/Stage16Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x26F4u, 10, isBoss: true);
            b.SimpleAoe(15268u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14871u, HazardShape.Cone, 44f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14876u, HazardShape.Cone, 44f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14872u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 14686u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 4f, actionId: 14873u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new Gaze(this, 14875u, invertLookAt: false));
        }
    }

    private sealed class Stage18Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage18Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage18MidsummerNightsExplosion/Stage18Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2725u, 10, isBoss: true);
            b.SimpleAoe(15052u, HazardShape.Cone, 15f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15050u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15051u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15054u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 4f, actionId: 15055u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class Stage19Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage19Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage19OnAClearDayYouCanSmellForever/Stage19Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2728u, 10, isBoss: true);
            b.SimpleAoe(15075u, HazardShape.Rect, 11.775f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15074u, HazardShape.Cone, 17.775f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15076u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2009593u, dropActionId: 15076u));
            ActivatePersistentComponent(new Gaze(this, 15078u, invertLookAt: false));
        }
    }

    private sealed class Stage21Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage21Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage21ChimeraOnAHotTinRoof/Stage21Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2730u, 10, isBoss: true);
            b.SimpleAoe(15079u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15080u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15064u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15081u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15063u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 2004778u, dropActionId: 15081u));
        }
    }

    private sealed class Stage22Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage22Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage22HereComesTheBoom/Stage22Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x26FEu, 10, isBoss: true);
            b.SimpleAoe(14902u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14903u, HazardShape.Cone, 11.75f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14906u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14907u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 15040u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class Stage24Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage24Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage24AmazingTechnicolorPitFiends/Stage24Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x2736u, 10, isBoss: true);
            b.SimpleAoe(15322u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15316u, HazardShape.Cone, 5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15317u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 15319u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 15320u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 15321u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class Stage25Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage25Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage25DirtyRottenAzulmagia/Stage25Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
            b.Oid(0x267Fu, 10, isBoss: true);
            b.SimpleAoe(14764u, HazardShape.Donut, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14763u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14767u, HazardShape.Cone, 36.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14766u, HazardShape.Rect, 51.2f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Stage26Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage26Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage26PapaMia/Stage26Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2C58u, 10, isBoss: true);
            b.SimpleAoe(18602u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 18601u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18603u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18604u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 11353u, dropActionId: 0u));
        }
    }

    private sealed class Stage29Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage29Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage29RedFraughtAndBlue/Stage29Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2C5Du, 10, isBoss: true);
            b.SimpleAoe(18985u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18969u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18971u, HazardShape.Cone, 39f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18984u, HazardShape.Cone, 39f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18964u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 19028u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 19022u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18965u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 18961u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 18965u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 18961u, 50f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage30Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage30Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage30TheCatchOfTheSiegfried/Stage30Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2C6Au, 10, isBoss: true);
            b.SimpleAoe(19027u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18841u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18897u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18844u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18843u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18838u, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18839u, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002331u, dropActionId: 18840u));
            ActivatePersistentComponent(new KnockbackComponent(this, 18842u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage31Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage31Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage31AnythingGogos/Stage31Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x30F7u, 10, isBoss: true);
            b.StayMoveStatus(960u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(23123u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23129u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23131u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23122u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20055u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23121u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 23117u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23126u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23124u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23128u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23130u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004612u, dropActionId: 23119u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 12537u, dropActionId: 0u));
        }
    }

    private sealed class Stage32Act2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage32Act2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage32AGoldenOpportunity/Stage32Act2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x3FA7u, 10, isBoss: true);
            b.SimpleAoe(34455u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34467u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34450u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34449u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34465u, HazardShape.Cross, 100f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 34589u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34453u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34451u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34460u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34468u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 34468u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 34460u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 34466u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
        }
    }

    private sealed class Stage20Act3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage20Act3Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage20MissTyphon/Stage20Act3.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x272Cu, 10, isBoss: true);
            b.SimpleAoe(14748u, HazardShape.Rect, 57.2f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14745u, HazardShape.Cone, 13.1f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14746u, HazardShape.Circle, 11.1f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14747u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14706u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 14704u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 14744u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 14704u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Stage07Act3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), 25f, 0f, [ArenaCutout.Rect(new Vector2(90f, 94.75f), 5f, 0.25f), ArenaCutout.Rect(new Vector2(94.75f, 92f), 3.011341f, 0.25f, 1.5704473f), ArenaCutout.Rect(new Vector2(110f, 94.75f), 5f, 0.25f), ArenaCutout.Rect(new Vector2(105.25f, 92f), 3.011341f, 0.25f, 1.5707964f)]);

        public Stage07Act3Module()
            : base(BmrArena)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage07AChorusSlime/Stage07Act3.cs
            b.BaseArena(BmrArena);
            b.Oid(0x2706u, 10, isBoss: true);
        }
    }

    private sealed class Stage24Act3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage24Act3Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage24AmazingTechnicolorPitFiends/Stage24Act3.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2739u, 10, isBoss: true);
            b.SimpleAoe(15327u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(15324u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 15326u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 15325u, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 4f, actionId: 15325u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 10043u, dropActionId: 0u));
        }
    }

    private sealed class Stage25Act3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage25Act3Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage25DirtyRottenAzulmagia/Stage25Act3.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2680u, 10, isBoss: true);
            b.SimpleAoe(14771u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14773u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14775u, HazardShape.Donut, 30f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14774u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14765u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14764u, HazardShape.Donut, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14763u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14767u, HazardShape.Cone, 36.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(14766u, HazardShape.Rect, 51.2f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 9857u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2009275u, dropActionId: 14771u));
        }
    }

    private sealed class Stage30Act3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Stage30Act3Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/MaskedCarnivale/Stage30TheCatchOfTheSiegfried/Stage30Act3.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.01379f));
            b.Oid(0x2C6Cu, 10, isBoss: true);
            b.SimpleAoe(19027u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18841u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18897u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18844u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18843u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18838u, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18839u, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18836u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18837u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18890u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 18846u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002331u, dropActionId: 18840u));
            ActivatePersistentComponent(new KnockbackComponent(this, 18842u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }
}
