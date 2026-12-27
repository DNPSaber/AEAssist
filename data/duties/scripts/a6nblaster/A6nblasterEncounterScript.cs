using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A6nblaster;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 137 for duty 'a6nblaster' (Territory 521).
/// </summary>
public sealed class A6nblasterEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a6nblaster";
    public const uint MapTerritoryId = 521u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A6nblasterEncounterScript()
    {
        RegisterBoss(new A6NBlasterModule(), [0x15CBu]);
        RegisterBoss(new A6NBrawlerModule(), [0x15CEu]);
        RegisterBoss(new A6NSwindlerModule(), [0x15CFu]);
        RegisterBoss(new A6NVortexerModule(), [0x15D0u]);
    }

    private sealed class A6NBlasterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A6NBlasterModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -120f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Raid/A6NBlaster/A6NBlaster.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -120f), 19.5f));
            b.Oid(0x15CBu, 10, isBoss: true);
            b.SimpleAoe(5907u, HazardShape.Rect, 72.3f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5901u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 8u, 5f, durationSec: 5.1f, clearActionId: 5906u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 5581u, dropActionId: 0u));
        }
    }

    private sealed class A6NBrawlerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A6NBrawlerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -184f), 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Raid/A6NBrawler/A6NBrawler.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -184f), 19.5f));
            b.Oid(0x15CEu, 10, isBoss: true);
        }
    }

    private sealed class A6NSwindlerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A6NSwindlerModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -248f), 19f, 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Raid/A6NSwindler/A6NSwindler.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -248f), 19f, 19f));
            b.Oid(0x15CFu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5919u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithIconComponent(this, 66u, 5918u, 5f, durationSec: 5.1f));
        }
    }

    private sealed class A6NVortexerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A6NVortexerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -312f), 24f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Raid/A6NVortexer/A6NVortexer.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -312f), 24f));
            b.Oid(0x15D0u, 10, isBoss: true);
            b.SimpleAoe(5926u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5928u, statusId: 0u, severity: 3, hintCode: "raidwide");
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
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 5922u, 80f, [0x15D1u], mode: LineOfSightMode.Radial));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 67u, 6f, durationSec: 5.2f, clearActionId: 5927u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 68u, 5924u, 8f, durationSec: 21f));
            ActivatePersistentComponent(new KnockbackComponent(this, 5928u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }
}
