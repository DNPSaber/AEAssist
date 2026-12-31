using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T08avatar;

/// <summary>
/// Encounter script for The Second Coil of Bahamut - Turn 3 (t08avatar, Territory 357 / CFC 100).
/// Cross-checked against Cactbot t8.{ts,txt}, local CN Lumina Action/Status tables (1986-2004,
/// 2171-2173, statuses 454/457), and planmap.lgb (Central Bow square bounded by four symmetric
/// tower EventRanges at (-2.69 +/- 21.74, 105.33 +/- 21.74)).
/// Strictly excludes T6/T7/T9 and Second Coil (Savage) CFC 104 IDs (2535-2551).
/// No unverified boss or add DataIds are hardcoded.
/// </summary>
public sealed class T08avatarEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t08avatar";
    public const uint MapTerritoryId = 357u;

    private static readonly Vector2 ArenaCenter = new(-2.69f, 105.33f);
    private const float ArenaHalfWidth = 21.75f;
    private const float ArenaHalfLength = 21.75f;

    // Action IDs (CN Lumina + Cactbot t8.{ts,txt})
    private const uint AidDiffusionRay = 1986u;          // 0x7C2
    private const uint AidBrainjack = 1987u;             // 0x7C3
    private const uint AidAllaganField = 1988u;          // 0x7C4
    private const uint AidCriticalSurge = 1989u;         // 0x7C5
    private const uint AidGaseousBomb = 1990u;           // 0x7C6
    private const uint AidHomingMissile = 1991u;         // 0x7C7
    private const uint AidAtomicRay = 1992u;             // 0x7C8
    private const uint AidInertiaStream = 1993u;         // 0x7C9
    private const uint AidBallisticMissileCast = 1994u;  // 0x7CA
    private const uint AidBallisticSmall = 1995u;        // 0x7CB
    private const uint AidBallisticMedium = 1996u;       // 0x7CC
    private const uint AidBallisticLarge = 1997u;        // 0x7CD
    private const uint AidLifeDrain = 1998u;             // 0x7CE
    private const uint AidDefensiveReaction = 1999u;     // 0x7CF
    private const uint AidJammingWave = 2000u;           // 0x7D0
    private const uint AidLandmineExplosion = 2001u;     // 0x7D1
    private const uint AidLandmineWipe = 2002u;          // 0x7D2
    private const uint AidRotoswipe = 2003u;             // 0x7D3
    private const uint AidIncinerate = 2004u;            // 0x7D4
    private const uint AidBallisticOmenSmall = 2171u;    // 0x87B
    private const uint AidBallisticOmenMedium = 2172u;   // 0x87C
    private const uint AidBallisticOmenLarge = 2173u;    // 0x87D

    // Headmarker / Tether / Status IDs (Cactbot t8.ts + CN Lumina)
    private const uint IconGaseousBombStack = 17u;       // 0x0011
    private const uint TetherHomingMissile = 5u;         // 0x0005
    private const uint SidAllaganField = 454u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T08avatarEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenter, ArenaHalfWidth, ArenaHalfLength))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Gaseous Bomb (0x7C6 / HM 0x0011): 5y party stack marker.
        ActivatePersistentComponent(new StackWithIconComponent(this, IconGaseousBombStack, AidGaseousBomb, 5f, durationSec: 5f));

        // Homing Missile (0x7C7 / Tether 0x0005): interceptable tether with 8y impact AoE.
        ActivatePersistentComponent(new TetherComponent(
            this,
            TetherHomingMissile,
            TetherMechanicKind.InterceptTether,
            distanceYalms: 15f,
            durationSec: 10f,
            tanksOnlyIntercept: false,
            actionId: AidHomingMissile,
            aoeShape: HazardShape.Circle,
            aoeParam1: 8f,
            untetherGraceSec: 0.35f));

        // Ballistic Missile omen circles (0x87B/0x87C/0x87D): Lumina castSec=4.0, ta=false, range=0.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidBallisticOmenSmall, HazardShape.Circle, 1f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidBallisticOmenMedium, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidBallisticOmenLarge, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));

        ActivatePersistentComponent(new AllaganFieldComponent(this));
        ActivatePersistentComponent(new AvatarOwnershipComponent(this));

        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankSwap, ActionId = AidBrainjack, StatusId = 0u, Severity = 4, HintCode = "brainjack_swap" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidAtomicRay, StatusId = 0u, Severity = 5, HintCode = "atomic_ray" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidBallisticMissileCast, StatusId = 0u, Severity = 3, HintCode = "ballistic_missile" },
        ]));
    }

    /// <summary>Tracks Allagan Field (1988u / status 454u) until removed or resolved by Critical Surge (1989u).</summary>
    private sealed class AllaganFieldComponent(EncounterModule module) : EncounterComponent(module)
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
            sink.RegisterOwnedActionId(AidAllaganField);
            sink.RegisterOwnedActionId(AidCriticalSurge);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAllaganField || cast.TargetEntityId == 0UL)
                return;
            _targetId = cast.TargetEntityId;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 31f;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidAllaganField)
                return;
            _targetId = actor.EntityId;
            _endSec = nowSec + MathF.Max(1f, status.RemainingSec > 0f ? status.RemainingSec : 31f);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidAllaganField && actor.EntityId == _targetId)
                _targetId = 0UL;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCriticalSurge)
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
                ActionOrStatusId = SidAllaganField,
                TriggerAtSec = _endSec,
                Severity = 4,
                HintCode = "allagan_field"
            });
        }
    }

    /// <summary>Registers verified T8 action IDs not auto-registered by CombatHintsComponent or SimpleAoeComponent.</summary>
    private sealed class AvatarOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDiffusionRay);
            sink.RegisterOwnedActionId(AidBrainjack);
            sink.RegisterOwnedActionId(AidInertiaStream);
            sink.RegisterOwnedActionId(AidBallisticSmall);
            sink.RegisterOwnedActionId(AidBallisticMedium);
            sink.RegisterOwnedActionId(AidBallisticLarge);
            sink.RegisterOwnedActionId(AidLifeDrain);
            sink.RegisterOwnedActionId(AidDefensiveReaction);
            sink.RegisterOwnedActionId(AidJammingWave);
            sink.RegisterOwnedActionId(AidLandmineExplosion);
            sink.RegisterOwnedActionId(AidLandmineWipe);
            sink.RegisterOwnedActionId(AidRotoswipe);
            sink.RegisterOwnedActionId(AidIncinerate);
        }
    }
}
