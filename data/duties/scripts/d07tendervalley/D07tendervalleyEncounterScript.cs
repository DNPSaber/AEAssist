using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07tendervalley;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 834 for duty 'd07tendervalley' (Territory 1203).
/// </summary>
public sealed class D07tendervalleyEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07tendervalley";
    public const uint MapTerritoryId = 1203u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07tendervalleyEncounterScript()
    {
        RegisterBoss(new D074GreatestSerpentOfTuralModule(), [0x4164u]);
        RegisterBoss(new D073YokHuyAttestantModule(), [0x4253u]);
        RegisterBoss(new D072AnthraciteModule(), [0x41BEu]);
        RegisterBoss(new D071BarreltenderModule(), [0x4234u]);
    }

    private sealed class D074GreatestSerpentOfTuralModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D074GreatestSerpentOfTuralModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-130f, -554f), 14.5f, 14.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D07TenderValley/D074GreatestSerpentOfTural.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-130f, -554f), 14.5f, 14.5f));
            b.Oid(0x4164u, 10, isBoss: true);
            b.SimpleAoe(36750u, HazardShape.Rect, 52f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(36749u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36748u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36745u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36756u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 36755u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36754u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 10));
            ActivatePersistentComponent(new KnockbackComponent(this, 36756u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2013832u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2013831u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2013830u, dropActionId: 0u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 543u, 39981u, 4f, durationSec: 4.6f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 542u, 39982u, 5f, durationSec: 4.6f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 39983u, 6f, durationSec: 4.6f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 36757u, iconId: 341u, tetherId: 0u, isTankBuster: true));
        }
    }

    private sealed class D073YokHuyAttestantModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D073YokHuyAttestantModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D07TenderValley/D073YokHuyAttestant.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x4253u, 10, isBoss: true);
            b.SimpleAoe(39221u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38539u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 38540u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class D072AnthraciteModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D072AnthraciteModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-130f, -51f), 18f, 18f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D07TenderValley/D072Anthracite.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-130f, -51f), 18f, 18f));
            b.Oid(0x41BEu, 10, isBoss: true);
            b.SimpleAoe(36545u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(36551u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(36401u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(36402u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36557u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 38468u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithCastComponent(this, 36555u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36553u, 6f));
        }
    }

    private sealed class D071BarreltenderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D071BarreltenderModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-65f, 470f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D07TenderValley/D071Barreltender.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-65f, 470f), 24.5f, 24.5f));
            b.Oid(0x4234u, 10, isBoss: true);
            b.SimpleAoe(39154u, HazardShape.Cone, 36f, 2.88f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(39155u, HazardShape.Cone, 36f, 2.88f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(37386u, HazardShape.Cone, 36f, 0.436f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 37392u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 39242u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithCastComponent(this, 37391u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 37390u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }
}
