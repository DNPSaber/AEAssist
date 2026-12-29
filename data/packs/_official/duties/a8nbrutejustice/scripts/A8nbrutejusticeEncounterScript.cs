using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A8nbrutejustice;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 139 for duty 'a8nbrutejustice' (Territory 523).
/// </summary>
public sealed class A8nbrutejusticeEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a8nbrutejustice";
    public const uint MapTerritoryId = 523u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A8nbrutejusticeEncounterScript()
    {
        RegisterBoss(new A8NOnslaughterModule(), [0x15D4u]);
        RegisterBoss(new A8NBruteJusticeModule(), [0x15DDu]);
    }

    private sealed class A8NOnslaughterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A8NOnslaughterModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 23f, 23f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Raid/A8NOnslaughter/A8NOnslaughter.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 23f, 23f));
            b.Oid(0x15D4u, 10, isBoss: true);
            b.SimpleAoe(5961u, HazardShape.Rect, 72.3f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5957u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5938u, HazardShape.Rect, 76.4f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5937u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5959u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 5936u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004365u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2004364u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 8u, 5f, durationSec: 5.1f, clearActionId: 5960u));
            ActivatePersistentComponent(new KnockbackComponent(this, 5959u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 67u, 6f, durationSec: 5.2f, clearActionId: 5958u));
            ActivatePersistentComponent(new CleaveComponent(this, 5935u, HazardShape.Circle, 3f, 0f, activeOnlyDuringCast: false, originAtTarget: true));
        }
    }

    private sealed class A8NBruteJusticeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A8NBruteJusticeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 23f, 23f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Raid/A8NBruteJustice/A8NBruteJustice.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 23f, 23f));
            b.Oid(0x15DDu, 10, isBoss: true);
            b.SimpleAoe(5961u, HazardShape.Rect, 72.3f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5957u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5962u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5972u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5967u, HazardShape.Rect, 76.4f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5938u, HazardShape.Rect, 76.4f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004365u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2004364u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 8u, 5f, durationSec: 5.1f, clearActionId: 5960u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 5598u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 67u, 6f, durationSec: 5.2f, clearActionId: 5958u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 5973u, 6f, durationSec: 5.5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 10f, 0f, actionId: 5968u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 3f, actionId: 5966u, iconId: 0u));
            ActivatePersistentComponent(new CleaveComponent(this, 5965u, HazardShape.Cone, 36.4f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
