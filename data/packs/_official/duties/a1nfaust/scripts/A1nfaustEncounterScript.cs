using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A1nfaust;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 112 for duty 'a1nfaust' (Territory 442).
/// </summary>
public sealed class A1nfaustEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a1nfaust";
    public const uint MapTerritoryId = 442u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A1nfaustEncounterScript()
    {
        RegisterBoss(new A1NFaustModule(), [0x1160u]);
        RegisterBoss(new A1NOppressorModule(), [0x1162u]);
    }

    private sealed class A1NFaustModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A1NFaustModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -58.25f), 11f, 17f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Raid/A1NFaust/A1NFaust.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -58.25f), 11f, 17f, 0f));
            b.Oid(0x1160u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1161u], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 4372u, HazardShape.Cone, 7f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x1161u], originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 4370u, HazardShape.Cone, 7.5f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class A1NOppressorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A1NOppressorModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -160.75f), 19f, 22.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Raid/A1NOppressor/A1NOppressor.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -160.75f), 19f, 22.5f, 0f));
            b.Oid(0x1162u, 10, isBoss: true);
            b.SimpleAoe(4391u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(4381u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(4376u, HazardShape.Rect, 64.5f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 4383u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1164u], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 4374u, HazardShape.Cone, 21.5f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
