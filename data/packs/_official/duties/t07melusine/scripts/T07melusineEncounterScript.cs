using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07melusine;

/// <summary>
/// Encounter script for The Second Coil of Bahamut - Turn 2 (t07melusine, Territory 356 / CFC 99).
/// Verified against Cactbot t7.{ts,txt}, local CN Lumina Action/Status tables (1960-1983, 2144-2145,
/// 2157-2158; statuses 451-452), and T356 terrain/planmap.lgb (env center (-450, 802, 0), symmetrical
/// wall boxes at x=-416.6/-483.5, mapRange hw=25.9/hl=26.35).
/// Strictly isolated from Savage T7S (CFC 103: 2507, 2510, 2511, 2514, 2516-2520, 2526).
/// </summary>
public sealed class T07melusineEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t07melusine";
    public const uint MapTerritoryId = 356u;

    // Verified against T356 env_location (-450, 802, 0), collisionBoxes midpoint (-450.05, -0.05),
    // Discipline outer ring (er=22y), and mapRange (hw=25.9y, hl=26.35y).
    private static readonly Vector2 ArenaCenterXZ = new(-450f, 0f);
    private const float ArenaRadiusYalms = 25f;

    private const uint AidTailSlap = 1960u;                // 0x7A8 (0s instant cone)
    private const uint AidRedLotusBlade = 1961u;           // 0x7A9 (0s instant)
    private const uint AidCircleOfFlames = 1962u;          // 0x7AA (0s instant circle)
    private const uint AidCircleBlade = 1963u;             // 0x7AB (2.5s CT=5 er=6 omen=1)
    private const uint AidCursedVoiceCast = 1964u;         // 0x7AC (2.0s cast)
    private const uint AidPetrifyingVoice = 1965u;         // 0x7AD (0s CT=6 er=25 cone resolve)
    private const uint AidCursedShriekCast = 1967u;        // 0x7AF (2.0s cast)
    private const uint AidPetrifyingShriek = 1968u;        // 0x7B0 (0s CT=6 er=100 resolve)
    private const uint AidPetrifaction = 1969u;            // 0x7B1 (3.0s gaze)
    private const uint AidVenomousTailCast = 1970u;        // 0x7B2 (3.0s cast)
    private const uint AidVenomousTailResolve = 1971u;     // 0x7B3 (0s CT=5 er=60 resolve)
    private const uint AidAddTailSlap = 1972u;             // 0x7B4 (0s instant)
    private const uint AidAddCircleBlade = 1973u;          // 0x7B5 (2.5s CT=5 er=6 omen=1)
    private const uint AidProsectorPetrifaction = 1979u;   // 0x7BB (3.0s gaze)
    private const uint AidDisciplineInner = 1981u;         // 0x7BD (0s er=6 floor ring)
    private const uint AidDisciplineMid = 1982u;           // 0x7BE (0s er=14 floor ring)
    private const uint AidDisciplineOuter = 1983u;         // 0x7BF (0s er=22 floor ring)
    private const uint AidRamsVoice = 2144u;               // 0x860 (4.0s CT=5 er=6 interruptible)
    private const uint AidDragonsVoice = 2145u;            // 0x861 (4.0s CT=2 er=30 interruptible)
    private const uint AidFrenzy = 2157u;                  // 0x86D (0s phase transition)
    private const uint AidSacrifice = 2158u;               // 0x86E (0s phase transition)

    private const uint SidCursedVoice = 451u;              // 0x1C3
    private const uint SidCursedShriek = 452u;             // 0x1C4

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T07melusineEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Melusine & Deathdancer Circle Blade (2.5s, 6y circle around caster).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidCircleBlade, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidAddCircleBlade, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));

        // Proto-Chimera Ram's Voice (4.0s, 6y circle around caster; interruptible).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidRamsVoice, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));

        // Petrifaction gaze attacks (Melusine 1969u & Lamia Prosector 1979u).
        ActivatePersistentComponent(new Gaze(this, AidPetrifaction, invertLookAt: false));
        ActivatePersistentComponent(new Gaze(this, AidProsectorPetrifaction, invertLookAt: false));

        // Cursed Voice (451u -> 1965u 25y ally-owned cone) and Cursed Shriek (452u -> 1968u raidwide warning).
        ActivatePersistentComponent(new CursedVoiceComponent(this));
        ActivatePersistentComponent(new CursedShriekComponent(this));

        // Combat hints for interruptible roars and Venomous Tail.
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = AidRamsVoice, StatusId = 0u, Severity = 3, HintCode = "interrupt_rams_voice" },
            new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = AidDragonsVoice, StatusId = 0u, Severity = 3, HintCode = "interrupt_dragons_voice" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidVenomousTailCast, StatusId = 0u, ResolveActionId = AidVenomousTailResolve, Severity = 3, HintCode = "venomous_tail" },
        ]));

        // Explicit ownership for instant/floor actions without cast bars.
        ActivatePersistentComponent(new T07OwnershipComponent(this));
    }

    /// <summary>Tracks Cursed Voice (451u) debuffs and emits ally-owned 25y cone warnings before Petrifying Voice (1965u).</summary>
    private sealed class CursedVoiceComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxCarriers = 8;
        private const float DefaultDurationSec = 9.0f;
        private const float SnapshotLeadSec = 1.5f;
        private const float ConeRangeYalms = 25f;
        private const float ConeHalfAngleRad = MathF.PI * 0.25f;

        private struct CarrierEntry
        {
            public ulong EntityId;
            public float EndSec;
        }

        private readonly CarrierEntry[] _carriers = new CarrierEntry[MaxCarriers];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_carriers, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCursedVoiceCast);
            sink.RegisterOwnedActionId(AidPetrifyingVoice);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidCursedVoice || actor.EntityId == 0UL)
                return;

            var duration = status.RemainingSec > 0.5f ? status.RemainingSec : DefaultDurationSec;
            var endSec = nowSec + duration;
            for (var i = 0; i < _count; i++)
            {
                if (_carriers[i].EntityId == actor.EntityId)
                {
                    _carriers[i].EndSec = endSec;
                    return;
                }
            }
            if (_count < MaxCarriers)
                _carriers[_count++] = new CarrierEntry { EntityId = actor.EntityId, EndSec = endSec };
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidCursedVoice)
                RemoveByEntity(actor.EntityId);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByEntity(actor.EntityId);
        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByEntity(actor.EntityId);

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _carriers[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var entry = ref _carriers[i];
                if (entry.EntityId == selfId)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.PersonalDamage,
                        TargetEntityId = selfId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                        ActionOrStatusId = AidPetrifyingVoice,
                        TriggerAtSec = entry.EndSec,
                        Severity = 3,
                        HintCode = "cursed_voice_self"
                    });
                    continue;
                }

                if (!world.TryFindActor(entry.EntityId, out var carrier) || carrier.IsDead)
                    continue;

                var startSec = MathF.Max(world.NowSec, entry.EndSec - SnapshotLeadSec);
                var endSec = MathF.Max(entry.EndSec, world.NowSec + 0.1f);
                sink.SubmitHazard(HazardSpec.Cone(
                    carrier.PosXZ,
                    carrier.FacingRad,
                    ConeRangeYalms,
                    ConeHalfAngleRad,
                    startSec,
                    endSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: carrier.EntityId,
                    id: AidPetrifyingVoice ^ (uint)(i + 1),
                    dangerWeight: 2f,
                    actionId: AidPetrifyingVoice));
            }
        }

        private void RemoveByEntity(ulong entityId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_carriers[i].EntityId == entityId)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_carriers, index + 1, _carriers, index, remaining);
            _carriers[--_count] = default;
        }
    }

    /// <summary>Tracks Cursed Shriek (452u) debuffs and emits raidwide warning hints before Petrifying Shriek (1968u).</summary>
    private sealed class CursedShriekComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float DefaultDurationSec = 11.0f;

        private bool _active;
        private ulong _targetId;
        private float _endSec;

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCursedShriekCast);
            sink.RegisterOwnedActionId(AidPetrifyingShriek);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidCursedShriek || actor.EntityId == 0UL)
                return;

            _active = true;
            _targetId = actor.EntityId;
            _endSec = nowSec + (status.RemainingSec > 0.5f ? status.RemainingSec : DefaultDurationSec);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidCursedShriek && actor.EntityId == _targetId)
                Reset();
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (actor.EntityId == _targetId)
                Reset();
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.EntityId == _targetId)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                TargetEntityId = _targetId,
                TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = AidPetrifyingShriek,
                TriggerAtSec = _endSec,
                Severity = 4,
                HintCode = "cursed_shriek"
            });
        }
    }

    /// <summary>Registers instant and floor-ring T7 Normal action IDs that have no active cast bar.</summary>
    private sealed class T07OwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        private static readonly uint[] OwnedInstantActions =
        [
            AidTailSlap,
            AidRedLotusBlade,
            AidCircleOfFlames,
            AidVenomousTailResolve,
            AidAddTailSlap,
            AidDisciplineInner,
            AidDisciplineMid,
            AidDisciplineOuter,
            AidFrenzy,
            AidSacrifice
        ];

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedInstantActions.Length; i++)
                sink.RegisterOwnedActionId(OwnedInstantActions[i]);
        }
    }
}
