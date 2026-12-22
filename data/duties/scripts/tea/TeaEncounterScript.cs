using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Tea;

/// <summary>
/// TEA dynamic cross-phase encounter script (non-compiled runtime script).
/// Tracks P2 Limit Cut 1-8 order and P4 Fate Calibration alpha/beta clone-to-player mapping
/// inside EncounterRunState with zero global blackboard dependencies.
/// </summary>
public sealed class TeaEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "tea";
    public const uint MapTerritoryId = 887u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);

    public const uint AidLimitCut = 18499u;
    public const uint AidWormhole = 18548u;
    public const uint IconLimitCutBase = 0x4Fu; // Icons 1..8 map to 0x4F..0x56

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    private readonly TeaLimitCutComponent _limitCut;
    private readonly TeaFateCalibrationComponent _fateCal;

    public TeaEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f))
    {
        _limitCut = new TeaLimitCutComponent(this);
        _fateCal = new TeaFateCalibrationComponent(this);
        ActivatePersistentComponent(_limitCut);
        ActivatePersistentComponent(_fateCal);
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    public new void ResetRun() => base.ResetRun();

    public void Update(in EncounterWorldView world)
    {
        _limitCut.Update(in world);
        _fateCal.Update(in world);
    }

    public void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        sink.SetArenaBounds(CurrentBounds);
        _limitCut.Emit(in world, sink);
        _fateCal.Emit(in world, sink);
    }

    private sealed class TeaLimitCutComponent : EncounterComponent
    {
        private readonly byte[] _orderBySlot = new byte[8];
        private float _endSec;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaLimitCutComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_orderBySlot, 0, _orderBySlot.Length);
            _endSec = 0f;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is < IconLimitCutBase or > (IconLimitCutBase + 7u))
                return;

            var order = (byte)(iconId - IconLimitCutBase + 1u);
            var slot = actor.PartySlot >= 0 ? actor.PartySlot : -1;
            if ((uint)slot < 8u)
            {
                _orderBySlot[slot] = order;
                _endSec = nowSec + 24f;
                RunState.SetInt64("tea_lc_slot_" + slot, order);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_endSec <= world.NowSec)
                return;

            var selfSlot = world.PlayerSlot;
            var selfOrder = (uint)selfSlot < 8u ? _orderBySlot[selfSlot] : (byte)0;
            if (selfOrder == 0)
                return;

            var isOdd = (selfOrder & 1) == 1;
            var pairIdx = (selfOrder - 1) >> 1; // 0..3
            var baseAng = isOdd ? 0f : MathF.PI;
            var spot = ArenaCenterXZ + (MechanicsMath.DirectionFromFacing(baseAng + (pairIdx * 0.45f)) * 16.5f);

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = spot,
                RadiusYalms = 1.6f,
                TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                Weight = 8.5f,
                StartSec = world.NowSec,
                EndSec = _endSec,
                IsMandatory = true
            });
        }
    }

    private sealed class TeaFateCalibrationComponent : EncounterComponent
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaFateCalibrationComponent(EncounterModule module) : base(module) { }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            if (!actor.IsPlayer && actor.DataId == 0x2C58u)
                RunState.SetEntityId("tea_clone_slot_" + actor.PartySlot, actor.EntityId);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfSlot = world.PlayerSlot;
            if ((uint)selfSlot >= 8u)
                return;

            var cloneId = RunState.GetEntityId("tea_clone_slot_" + selfSlot);
            if (cloneId == 0UL || !world.TryFindActor(cloneId, out var clone))
                return;

            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = 0x887400u + (uint)selfSlot,
                Kind = RadarMarkerKind.LineLink,
                PosXZ = world.Player.PosXZ,
                SecondaryXZ = clone.PosXZ,
                Label = "FATE-CLONE",
                ExpiresAtSec = world.NowSec + 1.0f
            });
        }
    }
}
