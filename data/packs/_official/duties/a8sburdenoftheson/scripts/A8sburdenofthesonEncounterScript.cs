using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A8sburdenoftheson;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 150 for duty 'a8sburdenoftheson' (Territory 532).
/// </summary>
public sealed class A8sburdenofthesonEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a8sburdenoftheson";
    public const uint MapTerritoryId = 532u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A8sburdenofthesonEncounterScript()
    {
        RegisterBoss(new A8SOnslaughterModule(), [0x1525u]);
        RegisterBoss(new A8SBruteJusticeModule(), [0x1531u]);
    }

    private sealed class A8SOnslaughterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A8SOnslaughterModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 24f, 24f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Savage/A8SBurdenOfTheSon/A8SOnslaughter.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 24f, 24f));
            b.Oid(0x1525u, 10, isBoss: true);
            b.SimpleAoe(5713u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5721u, HazardShape.Rect, 72.25f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5678u, HazardShape.Rect, 76.4f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5677u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 5715u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 5714u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 5718u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5719u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5758u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5706u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5689u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 5689u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 5675u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2004366u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004365u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004364u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 67u, 6f, durationSec: 5.1f, clearActionId: 5717u));
            ActivatePersistentComponent(new KnockbackComponent(this, 5719u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 8u, 5f, durationSec: 5.1f, clearActionId: 5720u));
        }
    }

    private sealed class A8SBruteJusticeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A8SBruteJusticeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 24f, 24f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Savage/A8SBurdenOfTheSon/A8SBruteJustice.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 24f, 24f));
            b.Oid(0x1531u, 10, isBoss: true);
            b.SimpleAoe(5724u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5726u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5713u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5716u, HazardShape.Rect, 73f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5721u, HazardShape.Rect, 72.25f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5738u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5677u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5678u, HazardShape.Rect, 76.4f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5732u, HazardShape.Rect, 75.4f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 5900u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 5744u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 5718u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackTogetherComponent(this, 0u, statusId: 1023u, radiusYalms: 8f, durationSec: 5f, resolveActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 5428u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2004366u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004365u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004364u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 67u, 6f, durationSec: 5.1f, clearActionId: 5717u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 8u, 5f, durationSec: 5.1f, clearActionId: 5720u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 5740u, 6f, durationSec: 5.2f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 30u, 6f, durationSec: 5.2f, clearActionId: 5739u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 10f, 0f, actionId: 5733u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 5731u, iconId: 0u));
            ActivatePersistentComponent(new CleaveComponent(this, 5730u, HazardShape.Cone, 36.4f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
