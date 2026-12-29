using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T09seiryu;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 637 for duty 't09seiryu' (Territory 824).
/// </summary>
public sealed class T09seiryuEncounterScript : EcsEncounterModule
{
    public const string Key = "t09seiryu";
    public const uint MapTerritoryId = 824u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T09seiryuEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Trial/T09Seiryu/T09Seiryu.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19.5f));
        b.Oid(0x25F4u, 10, isBoss: true);
        b.SimpleAoe(14345u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14355u, HazardShape.Rect, 62.7f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15391u, HazardShape.Cone, 44f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14342u, HazardShape.Rect, 50.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14344u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15390u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14334u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14336u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Phase2ArenaLayersComponent(this));
        ActivatePersistentComponent(new KnockbackComponent(this, 14346u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 15474u, lengthYalms: 84.4f, halfWidthYalms: 4f, durationSec: 5.2f, castActionId: 14277u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 169u, 5f, durationSec: 6f, clearActionId: 14340u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 44f, 0.524f, actionId: 15392u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 14333u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new KnockbackComponent(this, 14349u, 25f, isRadial: false, ignoreImmunity: true, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 82.6f, 2.5f, actionId: 15389u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 15388u, lengthYalms: 83f, halfWidthYalms: 2.5f, durationSec: 5.9f, castActionId: 14319u));
    }

    private sealed class Phase2ArenaLayersComponent : EncounterComponent
    {
        private const ushort ModIdPhase2 = 10;
        private const short ModPrioPhase2 = 20;
        private static readonly Vector2 ArenaCenter = new(100f, 100f);
        private static readonly ArenaBoundsSpec OuterWaterBounds = ArenaBoundsSpec.Circle(ArenaCenter, 44.5f);
        private static readonly ArenaBoundsSpec InnerPlatformBounds = ArenaBoundsSpec.Circle(ArenaCenter, 20f);
        private bool _phase2;

        public Phase2ArenaLayersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _phase2 = false;
            Module.ClearArenaModifier(ModIdPhase2);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 14334u && !_phase2)
            {
                _phase2 = true;
                Module.SetArenaModifier(ModIdPhase2, ModPrioPhase2, ArenaModifierOp.ReplaceOuter, in OuterWaterBounds);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_phase2)
                return;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = OuterWaterBounds, ElevationY = -0.8f, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = InnerPlatformBounds, ElevationY = 0f, IsWalkableNow = true });
        }
    }
}
