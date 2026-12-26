using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07kuganecastle;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 262 for duty 'd07kuganecastle' (Territory 662).
/// </summary>
public sealed class D07kuganecastleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07kuganecastle";
    public const uint MapTerritoryId = 662u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07kuganecastleEncounterScript()
    {
        RegisterBoss(new D071ZuikoMaruModule(), [0x1A74u]);
        RegisterBoss(new D072DojunMaruModule(), [0x1A76u]);
        RegisterBoss(new D073YojimboModule(), [0x1A78u]);
    }

    private sealed class D071ZuikoMaruModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D071ZuikoMaruModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-130f, 0f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D07KuganeCastle/D071ZuikoMaru.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-130f, 0f), 19.5f));
            b.Oid(0x1A74u, 10, isBoss: true);
            b.SimpleAoe(7830u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9465u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7826u, HazardShape.Cone, 11.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7827u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1A75u], priority: 10));
            ActivatePersistentComponent(new StackWithCastComponent(this, 7828u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class D072DojunMaruModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D072DojunMaruModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(280f, 50f), 19.8f, 19.95f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D07KuganeCastle/D072DojunMaru.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(280f, 50f), 19.8f, 19.95f, 0f));
            b.Oid(0x1A76u, 10, isBoss: true);
            b.SimpleAoe(7840u, HazardShape.Rect, 62f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7832u, HazardShape.Rect, 62.8f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7839u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1A77u], priority: 10));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 95u, 8f, durationSec: 5.7f, clearActionId: 7836u));
        }
    }

    private sealed class D073YojimboModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D073YojimboModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(280f, 359.3f), 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D07KuganeCastle/D073Yojimbo.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(280f, 359.3f), 19.5f));
            b.Oid(0x1A78u, 10, isBoss: true);
            b.SimpleAoe(7851u, HazardShape.Rect, 41.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7849u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(7847u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(7842u, HazardShape.Circle, 7.8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7843u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }
}
