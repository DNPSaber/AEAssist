using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D18sohmalhard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 221 for duty 'd18sohmalhard' (Territory 617).
/// </summary>
public sealed class D18sohmalhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d18sohmalhard";
    public const uint MapTerritoryId = 617u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D18sohmalhardEncounterScript()
    {
        RegisterBoss(new D181LeightonwardModule(), [0x1913u]);
        RegisterBoss(new D182GowrowModule(), [0x1916u]);
        RegisterBoss(new D183LavaScorpionModule(), [0x1918u]);
    }

    private sealed class D181LeightonwardModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D181LeightonwardModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(157.95f, 255.7f), 24.95f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D18SohmAlHard/D181Leightonward.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(157.95f, 255.7f), 24.95f));
            b.Oid(0x1913u, 10, isBoss: true);
            b.SimpleAoe(7213u, HazardShape.Cone, 16.96f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7216u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 14u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 7214u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class D182GowrowModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D182GowrowModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(290.75f, 124.5f), 20.05f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D18SohmAlHard/D182Gowrow.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(290.75f, 124.5f), 20.05f));
            b.Oid(0x1916u, 10, isBoss: true);
            b.SimpleAoe(7226u, HazardShape.Rect, 20f, 6f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(7225u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(7227u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7223u, HazardShape.Cone, 9.6f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7222u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7221u, HazardShape.Cone, 16.6f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class D183LavaScorpionModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D183LavaScorpionModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(128f, -304.65f), 25.9f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D18SohmAlHard/D183LavaScorpion.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(128f, -304.65f), 25.9f));
            b.Oid(0x1918u, 10, isBoss: true);
            b.SimpleAoe(7235u, HazardShape.Cone, 11.6f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7236u, HazardShape.Cone, 11.6f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7234u, HazardShape.Donut, 13.6f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7233u, HazardShape.Circle, 6.6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7231u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 7240u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 7232u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2007651u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 7f, entityDataId: 2007650u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2007649u, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1919u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x12ACu], priority: 10));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 7230u, 6f));
        }
    }
}
