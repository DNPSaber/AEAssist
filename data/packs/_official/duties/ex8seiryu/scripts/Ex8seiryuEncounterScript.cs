using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex8seiryu;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 638 for duty 'ex8seiryu' (Territory 825).
/// </summary>
public sealed class Ex8seiryuEncounterScript : EcsEncounterModule
{
    public const string Key = "ex8seiryu";
    public const uint MapTerritoryId = 825u;

    // Shared bgPath ex2/02_est_e3/fld/e3fg/level/e3fg (Map 516) with t09seiryu (P1 r=19.5, P2 r=44.5).
    private const uint AidOnmyoSigil = 14275u;
    private static readonly Vector2 ArenaCenter = new(100f, 100f);
    private static readonly ArenaBoundsSpec Phase1Arena = ArenaBoundsSpec.Circle(ArenaCenter, 19.5f);
    private static readonly ArenaBoundsSpec Phase2Arena = ArenaBoundsSpec.Circle(ArenaCenter, 44.5f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex8seiryuEncounterScript()
        : base(Phase1Arena)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Extreme/Ex8Seiryu/Ex8Seiryu.cs
        b.BaseArena(Phase1Arena);
        b.Oid(0x25ECu, 10, isBoss: true);
        b.SimpleAoe(14328u, HazardShape.DonutSector, 45f, 20f, 0.262f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14317u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15393u, HazardShape.Rect, 62.7f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14312u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14314u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14302u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14275u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14291u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 14324u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14281u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Phase2ArenaComponent(this));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 169u, 5f, durationSec: 6.1f, clearActionId: 14301u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 82.6f, 2.5f, actionId: 14321u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new TetherComponent(this, 57u, TetherMechanicKind.StretchTether, distanceYalms: 25f));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 14320u, lengthYalms: 83f, halfWidthYalms: 2.5f, durationSec: 5.9f, castActionId: 14319u));
        ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.TankbusterTether,
            actionId: 14318u, durationSec: 6.2f, aoeShape: HazardShape.Cone,
            aoeParam1: 44f, aoeParam2: MathF.PI / 6f, untetherGraceSec: 0.35f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x25F1u, 0x25F2u], priority: 10));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 14306u, HazardShape.Rect, 50.5f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 9, riskyWithSecondsLeft: 18f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 14307u, HazardShape.Rect, 50.5f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 9, riskyWithSecondsLeft: 18f));
    }

    private sealed class Phase2ArenaComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const ushort ModIdPhase2 = 10;
        private const short ModPrioPhase2 = 20;
        private bool _phase2;

        public override void Reset()
        {
            _phase2 = false;
            Module.ClearArenaModifier(ModIdPhase2);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidOnmyoSigil && !_phase2)
            {
                _phase2 = true;
                Module.SetArenaModifier(ModIdPhase2, ModPrioPhase2, ArenaModifierOp.ReplaceOuter, in Phase2Arena);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_phase2 && (!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead)))
                Reset();
        }
    }
}
