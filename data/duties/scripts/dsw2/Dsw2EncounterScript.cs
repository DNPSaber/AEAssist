using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Dsw2;

/// <summary>
/// DSW2 dynamic cross-phase encounter script (non-compiled runtime script).
/// Includes BUG FIX: Dsw2P2SanctityMeteorComponent now actively consumes _preyMask in Emit()
/// to separate prey meteor drop slots from safe non-prey slots and emit prey hazard markers.
/// </summary>
public sealed class Dsw2EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "dsw2";
    public const uint MapTerritoryId = 968u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);

    public const uint AidSanctityOfTheWard = 25569u;
    public const uint IconPrey = 0x004Au;
    public const uint SidPrey = 0x0B7Eu;
    public const uint SidMortalVow = 0xB50u;
    public const uint SidMortalAtonement = 0xB51u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    private readonly Dsw2P2SanctityMeteorComponent _p2SanctityMeteor;
    private readonly Dsw2P6MortalVowTracker _p6MortalVow;

    public Dsw2EncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 21f))
    {
        _p2SanctityMeteor = new Dsw2P2SanctityMeteorComponent(this);
        _p6MortalVow = new Dsw2P6MortalVowTracker(this);
        ActivatePersistentComponent(_p2SanctityMeteor);
        ActivatePersistentComponent(_p6MortalVow);
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    public new void ResetRun() => base.ResetRun();

    public void Update(in EncounterWorldView world)
    {
        _p2SanctityMeteor.Update(in world);
        _p6MortalVow.Update(in world);
    }

    public void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        sink.SetArenaBounds(CurrentBounds);
        _p2SanctityMeteor.Emit(in world, sink);
        _p6MortalVow.Emit(in world, sink);
    }

    /// <summary>
    /// BUG FIXED: _preyMask is now actively consumed in Emit() to split prey vs non-prey slot masks
    /// and emit explicit hazard/radar markers for prey-marked players.
    /// </summary>
    private sealed class Dsw2P2SanctityMeteorComponent : EncounterComponent
    {
        private bool _active;
        private float _endSec;
        private PartyBitMask _preyMask;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P2SanctityMeteorComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _endSec = 0f;
            _preyMask = PartyBitMask.Empty;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSanctityOfTheWard)
            {
                _active = true;
                _endSec = nowSec + 18.0f;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconPrey)
                return;

            _active = true;
            _endSec = nowSec + 12.0f;
            var slot = actor.PartySlot >= 0 ? actor.PartySlot : (actor.IsPlayer ? 0 : -1);
            if ((uint)slot < 8u)
                _preyMask = _preyMask.With(slot);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidPrey)
                return;

            _active = true;
            _endSec = nowSec + MathF.Max(8.0f, status.RemainingSec);
            var slot = actor.PartySlot >= 0 ? actor.PartySlot : (actor.IsPlayer ? 0 : -1);
            if ((uint)slot < 8u)
                _preyMask = _preyMask.With(slot);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.2f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var strategy = Module.ActiveStrategy;
            var rule = strategy.GetOption("p2.sanctity_meteor", "CnWild_Clockwise");
            var isGame8 = string.Equals(rule, "Game8_FixedRole", StringComparison.OrdinalIgnoreCase);
            var isCcw = string.Equals(rule, "NaPf_CounterClockwise", StringComparison.OrdinalIgnoreCase);
            var roleOrder = strategy.RolePriorityOrder;
            var cwSign = isCcw ? -1f : 1f;
            var basePhaseOffset = isGame8 ? 0f : (MathF.PI * 0.25f * cwSign);
            var hasPrey = _preyMask.Bits != 0UL;

            // Emit outer cardinal meteor drop slots specifically for prey-marked players.
            if (hasPrey)
            {
                var preySlots = default(SlotCandidateBuffer8);
                byte preyCount = 0;
                for (var i = 0; i < 4; i++)
                {
                    var ang = basePhaseOffset + (i * MathF.PI * 0.5f * cwSign);
                    preySlots[preyCount++] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = ArenaCenterXZ + (MechanicsMath.DirectionFromFacing(ang) * 18.0f),
                        CoreRadiusYalms = 2.0f,
                        PairGroupId = (byte)i,
                        PreferredPosition = roleOrder[Math.Min(i, roleOrder.Length - 1)],
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true,
                        UptimeAffinity = SlotUptimeAffinity.OuterBait
                    };
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidSanctityOfTheWard + 1u,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = preyCount,
                    Slots = preySlots,
                    ResolveAtSec = _endSec,
                    AllowedPartyMask = _preyMask
                });

                for (var s = 0; s < 8; s++)
                {
                    if (((_preyMask.Bits >> s) & 1UL) == 0UL)
                        continue;
                    if (!world.TryGetPartyMember(s, out var member))
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x968200u + (uint)s,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = member.PosXZ,
                        RadiusYalms = 5.0f,
                        Label = "METEOR-PREY",
                        ExpiresAtSec = _endSec
                    });
                }
            }

            // Emit inner/safe meteor slots for non-prey players (or all 8 if prey has not appeared yet).
            var safeSlots = default(SlotCandidateBuffer8);
            for (var i = 0; i < 8; i++)
            {
                var pref = roleOrder[Math.Min(i, roleOrder.Length - 1)];
                var isMeleeOrTank = pref is PartyPosition.MT or PartyPosition.ST or PartyPosition.D1 or PartyPosition.D2;
                var angle = basePhaseOffset + (i * (MathF.PI * 0.25f) * cwSign);
                var radius = isMeleeOrTank ? 11.5f : (pref == PartyPosition.D3 ? 17.0f : 14.5f);
                var affinity = isMeleeOrTank
                    ? SlotUptimeAffinity.MeleeMaxUptime
                    : (pref == PartyPosition.D3 ? SlotUptimeAffinity.OuterBait : SlotUptimeAffinity.CasterLowMove);

                safeSlots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = ArenaCenterXZ + (MechanicsMath.DirectionFromFacing(angle) * radius),
                    CoreRadiusYalms = 2.0f,
                    PairGroupId = (byte)(i & 3),
                    PreferredPosition = pref,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true,
                    UptimeAffinity = affinity
                };
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidSanctityOfTheWard,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = 8,
                Slots = safeSlots,
                ResolveAtSec = _endSec,
                AllowedPartyMask = hasPrey ? (PartyBitMask.All8 & ~_preyMask) : PartyBitMask.All8
            });
        }
    }

    private sealed class Dsw2P6MortalVowTracker : EncounterComponent
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P6MortalVowTracker(EncounterModule module) : base(module) { }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidMortalVow)
            {
                RunState.SetEntityId("dsw2_mortal_vow_holder", actor.EntityId);
                RunState.SetInt64("dsw2_mortal_vow_progress", RunState.GetInt64("dsw2_mortal_vow_progress") + 1L);
            }
            else if (status.StatusId == SidMortalAtonement && (uint)actor.PartySlot < 8u)
            {
                var mask = RunState.GetBitMask("dsw2_mortal_atonement_mask");
                RunState.SetBitMask("dsw2_mortal_atonement_mask", mask.With(actor.PartySlot));
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var holderId = RunState.GetEntityId("dsw2_mortal_vow_holder");
            if (holderId == 0UL || !world.TryFindActor(holderId, out var holder))
                return;

            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = 0x968600u,
                Kind = RadarMarkerKind.CircleRing,
                PosXZ = holder.PosXZ,
                RadiusYalms = 3.5f,
                Label = "VOW",
                ExpiresAtSec = world.NowSec + 1.0f
            });
        }
    }
}
