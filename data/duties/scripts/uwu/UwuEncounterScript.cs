using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Uwu;

/// <summary>
/// UWU dynamic cross-phase encounter script (non-compiled runtime script).
/// Tracks primal awakening bitmask/order in EncounterRunState, P3 Titan gaol priority queue,
/// and P5 Suppression sprint reservation.
/// </summary>
public sealed class UwuEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "uwu";
    public const uint MapTerritoryId = 777u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);

    public const uint SidGarudaWoken = 1525u;
    public const uint SidIfritWoken = 1526u;
    public const uint SidTitanWoken = 1527u;
    public const uint AidGraniteGaol = 11068u;
    public const uint AidSuppression = 11104u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    private readonly UwuAwakeningTracker _awakening;
    private readonly UwuGaolQueueComponent _gaols;

    public UwuEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f))
    {
        _awakening = new UwuAwakeningTracker(this);
        _gaols = new UwuGaolQueueComponent(this);
        ActivatePersistentComponent(_awakening);
        ActivatePersistentComponent(_gaols);
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    public new void ResetRun() => base.ResetRun();

    public void Update(in EncounterWorldView world)
    {
        _awakening.Update(in world);
        _gaols.Update(in world);
    }

    public void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        sink.SetArenaBounds(CurrentBounds);
        _awakening.Emit(in world, sink);
        _gaols.Emit(in world, sink);
    }

    private sealed class UwuAwakeningTracker : EncounterComponent
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UwuAwakeningTracker(EncounterModule module) : base(module) { }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            byte bit = status.StatusId switch
            {
                SidGarudaWoken => 1,
                SidIfritWoken => 2,
                SidTitanWoken => 3,
                _ => 0
            };
            if (bit == 0)
                return;

            var mask = RunState.GetInt64("uwu_awoken_mask");
            var flag = 1L << (bit - 1);
            if ((mask & flag) != 0L)
                return;

            RunState.SetInt64("uwu_awoken_mask", mask | flag);
            RunState.PushSequenceByte(0, bit);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSuppression)
                RunState.SetFloat("uwu_suppression_start_sec", nowSec);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var supStart = RunState.GetFloat("uwu_suppression_start_sec");
            if (supStart > 0f && world.NowSec < supStart + 18f)
            {
                sink.SubmitSprintWindow(new SprintWindowSpec
                {
                    WindowId = AidSuppression,
                    Priority = SprintPriority.MandatoryHard,
                    StartSec = supStart,
                    EndSec = supStart + 10f,
                    MinDistanceYalms = 20f,
                    ReasonCode = "uwu_suppression_sprint"
                });
            }
        }
    }

    private sealed class UwuGaolQueueComponent : EncounterComponent
    {
        private PartyBitMask _gaolTargets;
        private float _endSec;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UwuGaolQueueComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _gaolTargets = PartyBitMask.Empty;
            _endSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidGraniteGaol)
                return;

            _endSec = nowSec + 7.5f;
            if (caster.PartySlot >= 0)
                _gaolTargets = _gaolTargets.With(caster.PartySlot);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_gaolTargets.Bits == 0UL || world.NowSec > _endSec)
                return;

            var roleOrder = Module.ActiveStrategy.RolePriorityOrder;
            var slots = default(SlotCandidateBuffer8);
            for (var i = 0; i < 3; i++)
            {
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = ArenaCenterXZ + new Vector2(0f, -13f + (i * 5.5f)),
                    CoreRadiusYalms = 2.0f,
                    PairGroupId = 1,
                    PreferredPosition = roleOrder[Math.Min(i, roleOrder.Length - 1)],
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true,
                    UptimeAffinity = i == 0 ? SlotUptimeAffinity.MeleeMaxUptime : SlotUptimeAffinity.RangedFlex
                };
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidGraniteGaol,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = 3,
                Slots = slots,
                ResolveAtSec = _endSec,
                AllowedPartyMask = _gaolTargets
            });
        }
    }
}
