using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D31amdaporkeephard;

/// <summary>
/// Encounter script for duty 'd31amdaporkeephard' (Amdapor Keep (Hard), Territory 189, CFC 29).
/// Verified against CN Lumina (T189, 3160..3195), planmap.lgb LVD_maprange_01, and BMR CFC 29.
/// Strictly isolated from normal Amdapor Keep 'd16amdapor' (T167).
/// </summary>
public sealed class D31amdaporkeephardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d31amdaporkeephard";
    public const uint MapTerritoryId = 189u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D31amdaporkeephardEncounterScript()
    {
        RegisterBoss(new D311AnchagModule(), [0xD60u]);
        RegisterBoss(new D312BoogymanModule(), [0xD62u]);
        RegisterBoss(new D313FerdiadModule(), [0xD68u]);
    }

    private sealed class D311AnchagModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D311AnchagModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-124.2f, -0.25f), 19f, 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_01 4902561 (-123.93,1.08) hw=21.05 hl=21.3.
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-124.2f, -0.25f), 19f, 19f));
            b.Oid(0xD60u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified: 3166u (CT=2 ER=8 ta=true cast=3.0s), 3167u (CT=8 XA=6 cast=3.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 3166u, HazardShape.Circle, 8f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new BaitAwayComponent(
                this, HazardShape.Rect, 20f, 3f,
                actionId: 3167u, iconId: 0u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 3.0f));
            // Scope cleaves 3165u/3164u to boss OID 0xD60u.
            ActivatePersistentComponent(new CleaveComponent(
                this, 3165u, HazardShape.Cone, 8.5f, 1.047f,
                activeOnlyDuringCast: false, enemyOids: [0xD60u], originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(
                this, 3164u, HazardShape.Cone, 10.5f, 1.047f,
                activeOnlyDuringCast: false, enemyOids: [0xD60u], originAtTarget: false));
        }
    }

    private sealed class D312BoogymanModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D312BoogymanModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, -150f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_01 4902572 (200.12,-151.15) hw=20.35 hl=20.05.
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, -150f), 20f, 20f));
            b.Oid(0xD62u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3179u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3170u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified: 3173u (CT=3 ER=60 ta=false cast=2.5s), 3169u (CT=2 ER=3 cast=3.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 3173u, HazardShape.Cone, 61.8f, 1.047f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD65u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD67u], priority: 10));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 3169u, 3f, defaultDurationSec: 3.0f));
        }
    }

    private sealed class D313FerdiadModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D313FerdiadModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(200f, 230f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_01 4902579 (200.27,229.77) r=20.8.
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(200f, 230f), 19.5f));
            b.Oid(0xD68u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 3183u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3182u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified: 3188u (3.0s SA), 3186u (9.0s SA, fixed 5.0s truncation from default 4.0f).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 3188u, HazardShape.Rect, 46f, 2f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 3186u, HazardShape.Cone, 14.6f, 1.047f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 9.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 3433u, dropActionId: 3184u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD6Bu, 0xD6Cu, 0xD6Du, 0xD6Eu], priority: 10));
            // Scope cleave 3180u to boss OID 0xD68u so adds cannot emit bogus cones.
            ActivatePersistentComponent(new CleaveComponent(
                this, 3180u, HazardShape.Cone, 10.6f, 0.785f,
                activeOnlyDuringCast: false, enemyOids: [0xD68u], originAtTarget: false));
        }
    }
}
