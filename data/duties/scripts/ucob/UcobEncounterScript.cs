using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ucob;

/// <summary>
/// UCOB dynamic cross-phase encounter script (non-compiled runtime script).
/// Tracks P1/P4 neurolink landmarks in EncounterRunState, P2 Nael quote sequence,
/// and P3 Fellruin clockwise/counter-clockwise neurolink assignment.
/// </summary>
public sealed class UcobEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "ucob";
    public const uint MapTerritoryId = 733u;
    public const string NeurolinkTag = "neurolink";
    public const int QuoteSequenceLane = 0;

    public const uint OidTwintania = 0x1FDFu;
    public const uint OidNeurolink = 0x1E88FFu;
    public const uint OidBahamutPrime = 0x1FE8u;
    public const uint AidFellruinTrio = 9955u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    private readonly UcobNeurolinkTracker _neurolinks;
    private readonly UcobNaelQuoteTracker _naelQuotes;
    private readonly UcobFellruinAssigner _fellruin;

    public UcobEncounterScript()
        : base(ArenaBoundsSpec.Circle(Vector2.Zero, 22f))
    {
        _neurolinks = new UcobNeurolinkTracker(this);
        _naelQuotes = new UcobNaelQuoteTracker(this);
        _fellruin = new UcobFellruinAssigner(this);
        ActivatePersistentComponent(_neurolinks);
        ActivatePersistentComponent(_naelQuotes);
        ActivatePersistentComponent(_fellruin);
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    public new void ResetRun() => base.ResetRun();

    public void Update(in EncounterWorldView world)
    {
        _neurolinks.Update(in world);
        _naelQuotes.Update(in world);
        _fellruin.Update(in world);
    }

    public void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        sink.SetArenaBounds(CurrentBounds);
        _neurolinks.Emit(in world, sink);
        _naelQuotes.Emit(in world, sink);
        _fellruin.Emit(in world, sink);
    }

    private sealed class UcobNeurolinkTracker : EncounterComponent
    {
        private static readonly string[] Labels = ["NL-1", "NL-2", "NL-3"];
        private readonly PersistedSpatialMarker[] _markerBuf = new PersistedSpatialMarker[4];
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobNeurolinkTracker(EncounterModule module) : base(module) { }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidNeurolink)
                return;

            var count = RunState.GetSpatialsByTag(NeurolinkTag, _markerBuf);
            if (count >= 3)
                return;

            RunState.RecordSpatial(
                NeurolinkTag,
                actor.EntityId,
                actor.DataId,
                actor.PosXZ,
                actor.FacingRad,
                "P1",
                nowSec,
                flags: 0u,
                exposeToRadar: true,
                radarLabel: Labels[Math.Clamp(count, 0, Labels.Length - 1)]);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var count = RunState.GetSpatialsByTag(NeurolinkTag, _markerBuf);
            for (var i = 0; i < count; i++)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x733100u + (uint)i,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = _markerBuf[i].PosXZ,
                    RadiusYalms = 2.0f,
                    Label = _markerBuf[i].RadarLabel,
                    ExpiresAtSec = 0f
                });
            }
        }
    }

    private sealed class UcobNaelQuoteTracker : EncounterComponent
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobNaelQuoteTracker(EncounterModule module) : base(module) { }

        public override void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
        {
            if (yellId is < 6492 or > 6508)
                return;

            RunState.SetInt64("ucob_last_quote_yell", yellId);
            RunState.PushSequenceByte(QuoteSequenceLane, (byte)(yellId - 6490));
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var last = RunState.GetInt64("ucob_last_quote_yell");
            if (last == 0L)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                ActionOrStatusId = (uint)last,
                TargetPartyMask = PartyBitMask.All8,
                TriggerAtSec = world.NowSec + 3.0f,
                Severity = 3,
                HintCode = "ucob_nael_quote_active"
            });
        }
    }

    private sealed class UcobFellruinAssigner : EncounterComponent
    {
        private readonly PersistedSpatialMarker[] _markerBuf = new PersistedSpatialMarker[4];
        private bool _active;
        private float _resolveSec;
        private Vector2 _refNorthXZ = MechanicsMath.TrueNorthXZ;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobFellruinAssigner(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _resolveSec = 0f;
            _refNorthXZ = MechanicsMath.TrueNorthXZ;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFellruinTrio)
                return;

            _active = true;
            _resolveSec = nowSec + 18f;
            if (caster.PosXZ.LengthSquared() > 1f)
            {
                _refNorthXZ = MechanicsMath.NormalizeOrDefault(caster.PosXZ, MechanicsMath.TrueNorthXZ);
                RunState.SetVector2("ucob_fellruin_ref_north", _refNorthXZ);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || world.NowSec > _resolveSec)
                return;

            Span<PersistedSpatialMarker> raw = _markerBuf;
            var count = RunState.GetSpatialsByTag(NeurolinkTag, raw);
            if (count < 3)
                return;

            var rule = Module.ActiveStrategy.GetOption("fellruin.neurolink_rule", "cn_cw_ot_party_mt");
            var ccw = string.Equals(rule, "jp_ccw", StringComparison.OrdinalIgnoreCase);

            Span<float> angles = stackalloc float[3];
            Span<int> order = stackalloc int[3] { 0, 1, 2 };
            for (var i = 0; i < 3; i++)
            {
                var ang = MechanicsMath.ClockwiseAngleAround(Vector2.Zero, _refNorthXZ, raw[i].PosXZ);
                angles[i] = ccw ? -ang : ang;
            }
            for (var i = 0; i < 2; i++)
            {
                for (var j = i + 1; j < 3; j++)
                {
                    if (angles[order[j]] < angles[order[i]])
                        (order[i], order[j]) = (order[j], order[i]);
                }
            }

            // [0]=ST, [1]=Party, [2]=MT
            var assigned = world.Player.PartyPosition switch
            {
                PartyPosition.ST => raw[order[0]].PosXZ,
                PartyPosition.MT => raw[order[2]].PosXZ,
                _ => raw[order[1]].PosXZ
            };

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = assigned,
                RadiusYalms = 1.8f,
                TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                Weight = 9.0f,
                StartSec = world.NowSec,
                EndSec = _resolveSec,
                IsMandatory = true
            });
        }
    }
}
