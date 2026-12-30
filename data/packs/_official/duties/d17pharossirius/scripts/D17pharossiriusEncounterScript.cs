using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D17pharossirius;

/// <summary>
/// Encounter script for duty 'd17pharossirius' (Pharos Sirius, Territory 160 / CFC 17).
/// Verified against CN Lumina and T160 planmap.lgb/bg.lgb; strictly isolated from d10pharossiriushard (Territory 510).
/// </summary>
public sealed class D17pharossiriusEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d17pharossirius";
    public const uint MapTerritoryId = 160u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D17pharossiriusEncounterScript()
    {
        RegisterBoss(new D171SymondTheUnsinkableModule(), [0x8FBu]);
        RegisterBoss(new D172ZuModule(), [0x8F4u]);
        RegisterBoss(new D173TyrantModule(), [0x918u]);
        RegisterBoss(new D174SirenModule(), [0x8EFu]);
    }

    private sealed class D171SymondTheUnsinkableModule : EcsEncounterModule
    {
        // planmap.lgb MR 4404418: c=(42, 36, -56) hw=20 hl=20
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Circle(new Vector2(42f, -56f), 20f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D171SymondTheUnsinkableModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D17PharosSirius/D171SymondTheUnsinkable.cs
            b.BaseArena(Bounds);
            b.Oid(0x8FBu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1502u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1542u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1499u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 1.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1498u, HazardShape.Rect, 50f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.2f));
            ActivatePersistentComponent(new KnockbackComponent(this, 1502u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 15f, entityDataId: 2003034u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 12f, entityDataId: 2003033u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 2003032u, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8FCu], priority: 10));
        }
    }

    private sealed class D172ZuModule : EcsEncounterModule
    {
        // planmap.lgb MR 4404442: c=(0, 96, 0) hw=22 hl=22 (conservatively inset 1y to r=21f)
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D172ZuModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D17PharosSirius/D172Zu.cs
            b.BaseArena(Bounds);
            b.Oid(0x8F4u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1491u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1543u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1494u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 1.2f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8F7u], priority: -1, kind: PriorityTargetKind.Forbidden, reasonCode: "pointless_add"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8F8u], priority: -1, kind: PriorityTargetKind.Forbidden, reasonCode: "pointless_add"));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2296u, dropActionId: 0u, entityDataIds: [0x8F8u, 0x8F7u]));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8F5u, 0x8F6u], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 1488u, HazardShape.Cone, 9f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x8F4u], originAtTarget: false));
        }
    }

    private sealed class D173TyrantModule : EcsEncounterModule
    {
        // planmap.lgb MR 4404445: c=(0, 144, 0) hw=22 hl=22 (conservatively inset 1y to r=21f)
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D173TyrantModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D17PharosSirius/D173Tyrant.cs
            b.BaseArena(Bounds);
            b.Oid(0x918u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1672u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1674u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x91Au], priority: 10));
        }
    }

    private sealed class D174SirenModule : EcsEncounterModule
    {
        // planmap.lgb MR 4404452: c=(0, 200, 0) hw=26 hl=26, ER 4378136 gate X=23.7, bgCol maxR=23.0
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D174SirenModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D17PharosSirius/D174Siren.cs
            b.BaseArena(Bounds);
            b.Oid(0x8EFu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1485u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 1486u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 1483u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1658u, HazardShape.Rect, 3f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1484u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1487u, HazardShape.Donut, 30f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SirenVisualOwnershipComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8F1u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8F0u], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 1482u, HazardShape.Cone, 7f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x8EFu], originAtTarget: false));
        }

        private sealed class SirenVisualOwnershipComponent : EncounterComponent
        {
            private const uint AidSongOfTheBanished = 1483u;
            private const uint AidSongOfTorment = 1486u;

            public SirenVisualOwnershipComponent(EncounterModule module) : base(module) { }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSongOfTheBanished);
                sink.RegisterOwnedActionId(AidSongOfTorment);
            }
        }
    }
}
