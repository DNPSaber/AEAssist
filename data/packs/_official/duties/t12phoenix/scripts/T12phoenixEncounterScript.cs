using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T12phoenix;

/// <summary>
/// Encounter script for The Final Coil of Bahamut - Turn 3 (t12phoenix, Territory 195 / CFC 109).
/// Cross-checked against Cactbot t12.{ts,txt}, local CN Lumina Action/Status tables (2951-2980,
/// 3208, statuses 588-595), and planmap.lgb (MapRange cylinder r=24 + 4 symmetric EventRange lines
/// halfLength=23.5 centered at (0, -160)).
/// Strictly excludes T1-T5 (1220-1258), T6-T9 (1943-2049), and T11 (2945-2950) action IDs.
/// No unverified boss or add DataIds are hardcoded.
/// </summary>
public sealed class T12phoenixEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t12phoenix";
    public const uint MapTerritoryId = 195u;

    private static readonly Vector2 ArenaCenter = new(0f, -160f);
    private const float ArenaRadius = 23.5f;

    // Action IDs (CN Lumina + Cactbot t12.{ts,txt})
    private const uint AidRevelation = 2951u;              // 0xB87
    private const uint AidBrandOfPurgatory = 2952u;        // 0xB88
    private const uint AidChainDetonate = 2953u;           // 0xB89
    private const uint AidChainSpread = 2954u;             // 0xB8A
    private const uint AidFlamesOfUnforgiveness = 2955u;   // 0xB8B
    private const uint AidBlackfire = 2956u;               // 0xB8C
    private const uint AidBlackfireBlaze = 2957u;          // 0xB8D
    private const uint AidBlackfireHeatwave = 2958u;       // 0xB8E
    private const uint AidWhitefirePrep = 2959u;           // 0xB8F
    private const uint AidWhitefire = 2960u;               // 0xB90
    private const uint AidBluefirePrep = 2961u;            // 0xB91
    private const uint AidBluefire = 2962u;                // 0xB92
    private const uint AidRedfire = 2963u;                 // 0xB93
    private const uint AidRedfireFury = 2964u;             // 0xB94
    private const uint AidRedfireFlare = 2965u;            // 0xB95
    private const uint AidPhase3Jump = 2966u;              // 0xB96
    private const uint AidPhase3Land = 2967u;              // 0xB97
    private const uint AidFlamesOfRebirthInstant = 2968u;  // 0xB98
    private const uint AidFlamesOfRebirth12s = 2969u;      // 0xB99
    private const uint AidFlamesOfRebirth4s = 2970u;       // 0xB9A
    private const uint AidFlamesOfRebirth3s = 2971u;       // 0xB9B
    private const uint AidFountainOfFire = 2972u;          // 0xB9C
    private const uint AidFountainBreath = 2973u;          // 0xB9D
    private const uint AidFountainPulse = 2974u;           // 0xB9E
    private const uint AidSummon = 2975u;                  // 0xB9F
    private const uint AidScorchedPinionCast = 2976u;      // 0xBA0
    private const uint AidScorchedPinionResolve = 2977u;   // 0xBA1
    private const uint AidRedfirePlumePrep = 2978u;        // 0xBA2
    private const uint AidRedfirePlume = 2979u;            // 0xBA3
    private const uint AidReignite = 2980u;                // 0xBA4
    private const uint AidRebirth = 3208u;                 // 0xC88

    // Headmarker / Status IDs (Cactbot t12.ts + CN Lumina)
    private const uint IconWhitefire = 32u;                // 0x0020
    private const uint IconBluefire = 33u;                 // 0x0021
    private const uint SidChainOfPurgatory = 589u;         // 0x024D

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T12phoenixEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenter, ArenaRadius))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Whitefire (HM 0x0020 -> 2960u, er=6) and Bluefire marker (HM 0x0021 -> 2961u prep, er=8).
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconWhitefire, 6f, durationSec: 5f, clearActionId: AidWhitefire));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconBluefire, 8f, durationSec: 4.5f, clearActionId: AidBluefirePrep));

        // Bluefire puddle (2962u: castSec=3.0, ta=true, range=100, er=8, omen=62).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidBluefire, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));

        // Redfire (2963u: castSec=2.0, range=100, er=10).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidRedfire, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2f));

        // Scorched Pinion line (2976u: CT=8 charge-style line, castSec=3.0, range=100, width=6 -> hw=3, resolve 2977u er=55).
        // CT=8 CastLocation is the destination endpoint, so anchor origin at SourceActor.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidScorchedPinionCast, HazardShape.Rect, 55f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));

        // Redfire Plume (2979u: castSec=4.0, ta=true, range=100, er=8).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidRedfirePlume, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));

        ActivatePersistentComponent(new ChainOfPurgatoryComponent(this));
        ActivatePersistentComponent(new PhoenixOwnershipComponent(this));

        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidRevelation, StatusId = 0u, Severity = 4, HintCode = "revelation" },
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidBrandOfPurgatory, StatusId = 0u, Severity = 4, HintCode = "brand_of_purgatory" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidFlamesOfUnforgiveness, StatusId = 0u, Severity = 4, HintCode = "flames_of_unforgiveness" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidBlackfire, StatusId = 0u, Severity = 3, HintCode = "blackfire" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidFlamesOfRebirth12s, StatusId = 0u, Severity = 3, HintCode = "flames_of_rebirth" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidFlamesOfRebirth4s, StatusId = 0u, Severity = 3, HintCode = "flames_of_rebirth" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidFlamesOfRebirth3s, StatusId = 0u, Severity = 3, HintCode = "flames_of_rebirth" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidRebirth, StatusId = 0u, Severity = 4, HintCode = "rebirth" },
        ]));
    }

    /// <summary>Tracks Chain of Purgatory (status 589u / 0x24D) until removed or Flames of Unforgiveness hits.</summary>
    private sealed class ChainOfPurgatoryComponent(EncounterModule module) : EncounterComponent(module)
    {
        private ulong _targetId;
        private float _endSec;

        public override void Reset()
        {
            _targetId = 0UL;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChainDetonate);
            sink.RegisterOwnedActionId(AidChainSpread);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidChainOfPurgatory)
                return;
            _targetId = actor.EntityId;
            _endSec = nowSec + MathF.Max(1f, status.RemainingSec > 0f ? status.RemainingSec : 15f);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidChainOfPurgatory && actor.EntityId == _targetId)
                _targetId = 0UL;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFlamesOfUnforgiveness)
                _targetId = 0UL;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_targetId != 0UL && world.NowSec > _endSec + 1f)
                _targetId = 0UL;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_targetId == 0UL)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.HealCheck,
                TargetEntityId = _targetId,
                ActionOrStatusId = SidChainOfPurgatory,
                TriggerAtSec = _endSec,
                Severity = 4,
                HintCode = "chain_of_purgatory"
            });
        }
    }

    /// <summary>Registers verified T12 instant and transition action IDs not auto-registered elsewhere.</summary>
    private sealed class PhoenixOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBlackfireBlaze);
            sink.RegisterOwnedActionId(AidBlackfireHeatwave);
            sink.RegisterOwnedActionId(AidWhitefirePrep);
            sink.RegisterOwnedActionId(AidRedfireFury);
            sink.RegisterOwnedActionId(AidRedfireFlare);
            sink.RegisterOwnedActionId(AidPhase3Jump);
            sink.RegisterOwnedActionId(AidPhase3Land);
            sink.RegisterOwnedActionId(AidFlamesOfRebirthInstant);
            sink.RegisterOwnedActionId(AidFountainOfFire);
            sink.RegisterOwnedActionId(AidFountainBreath);
            sink.RegisterOwnedActionId(AidFountainPulse);
            sink.RegisterOwnedActionId(AidSummon);
            sink.RegisterOwnedActionId(AidScorchedPinionResolve);
            sink.RegisterOwnedActionId(AidRedfirePlumePrep);
            sink.RegisterOwnedActionId(AidReignite);
        }
    }
}
