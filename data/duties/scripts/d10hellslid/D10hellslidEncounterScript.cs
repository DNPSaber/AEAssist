using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D10hellslid;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 284 for duty 'd10hellslid' (Territory 742).
/// </summary>
public sealed class D10hellslidEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d10hellslid";
    public const uint MapTerritoryId = 742u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D10hellslidEncounterScript()
    {
        RegisterBoss(new D101OtakeMaruModule(), [0x20BCu]);
        RegisterBoss(new D102KamaitachiModule(), [0x20BDu]);
        RegisterBoss(new D103GenbuModule(), [0x20BFu]);
    }

    private sealed class D101OtakeMaruModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D101OtakeMaruModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-71.48f, 129.62f), 20.67f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D10HellsLid/D101OtakeMaru.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-71.48f, 129.62f), 20.67f));
            b.Oid(0x20BCu, 10, isBoss: true);
            b.SimpleAoe(10181u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10178u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10175u, HazardShape.Cone, 45.6f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10174u, HazardShape.Circle, 13.6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class D102KamaitachiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D102KamaitachiModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(59f, -120f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D10HellsLid/D102Kamaitachi.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(59f, -120f), 19.5f));
            b.Oid(0x20BDu, 10, isBoss: true);
            b.SimpleAoe(9342u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10599u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10185u, HazardShape.Rect, 84.2f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10184u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10183u, HazardShape.Cone, 44.2f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10187u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 8434u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 8433u, dropActionId: 0u));
        }
    }

    private sealed class D103GenbuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D103GenbuModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(62f, -475f), 19.25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D10HellsLid/D103Genbu.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(62f, -475f), 19.25f));
            b.Oid(0x20BFu, 10, isBoss: true);
            b.SimpleAoe(10192u, HazardShape.Cross, 50f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10195u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10878u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 10195u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 10878u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 43u, 8f, durationSec: 3.1f, clearActionId: 10194u));
        }
    }
}
