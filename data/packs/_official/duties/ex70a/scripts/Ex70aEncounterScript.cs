using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex70a;

/// <summary>
/// Encounter script for Ex1 Valigarmanda (CFC 833, Territory 1196).
/// Hand-translated from BossModReborn Dawntrail/Extreme/Ex1Valigarmanda.
/// Zero-alloc hot paths, full phase dispatch, dynamic bounds management, and complete ID ownership.
/// </summary>
public sealed class Ex70aEncounterScript : EcsEncounterModule
{
    public const string Key = "ex70a";
    public const uint MapTerritoryId = 1196u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfWidthYalms = 20f;
    public const float ArenaHalfLengthYalms = 15f;

    public const uint OidBoss = 0x4118u;
    public const uint OidIceBoulder = 0x4492u;
    public const uint OidScourgeOfFireVoidzone = 0x1E8D9Bu;
    public const uint OidThunderousBeacon = 0x438Du;
    public const uint OidFlameKissedBeacon = 0x438Eu;
    public const uint OidGlacialBeacon = 0x438Fu;
    public const uint OidFeatherOfRuin = 0x4119u;
    public const uint OidIceBoulderJail = 0x411Au;
    public const uint OidArcaneSphere = 0x4182u;
    public const uint OidChillingCataclysmSphere = 0x411Bu;

    public const uint SidFreezingUp = 3523u;
    public const uint SidLevitate = 3974u;

    public const uint IconCalamitysBolt = 507u;
    public const uint IconCalamitysInferno = 508u;
    public const uint IconCalamitysChill = 509u;
    public const uint IconIceTalon = 344u;

    public const uint TetherArcaneLightning = 6u;

    private const float DegToRad = MathF.PI / 180f;
    internal const ushort ModIdDynamicArena = 10;

    public Ex70aEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfWidthYalms, ArenaHalfLengthYalms, 0f))
    {
        RegisterComponents();
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfWidthYalms, ArenaHalfLengthYalms, 0f));
        b.StayMoveStatus(SidFreezingUp, StatusFactPolarity.Freezing);
    }

    internal void ClearArenaModifierSynced(ushort modifierId)
    {
        ClearArenaModifier(modifierId);
        var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
        if (idx >= 0)
        {
            MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
            MechWorld.FlushDestroyQueue();
        }
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        var thunderPlatform = new ThunderPlatformComponent(this);
        var stanceCataclysm = new StanceAndCataclysmComponent(this);
        var phaseState = new PhaseAndRaidwideComponent(this, thunderPlatform, stanceCataclysm);

        ActivatePersistentComponent(phaseState);
        ActivatePersistentComponent(thunderPlatform);
        ActivatePersistentComponent(new SpikesicleAndSphereShatterComponent(this));
        ActivatePersistentComponent(stanceCataclysm);
        ActivatePersistentComponent(new VolcanicDropAndNorthernCrossComponent(this, stanceCataclysm));
        ActivatePersistentComponent(new MountainFireComponent(this));
        ActivatePersistentComponent(new TriscourgeComponent(this, phaseState, thunderPlatform));
        ActivatePersistentComponent(new FreezingDustComponent(this));
        ActivatePersistentComponent(new HailFeathersAndThunderComponent(this, thunderPlatform));
        ActivatePersistentComponent(new RuinfallComponent(this));
        ActivatePersistentComponent(new BeaconsAndCalamitousCryComponent(this));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: OidScourgeOfFireVoidzone, dropActionId: 0u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 36859u, iconId: IconIceTalon, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.1f));
    }

    internal enum ValiPhase : byte
    {
        None = 0,
        Fire = 1,
        Ice = 2,
        Thunder = 3,
        Adds = 4
    }

    /// <summary>
    /// Tracks elemental phase transitions, resets arena bounds/platform state, and emits raidwide/enrage hints.
    /// </summary>
    private sealed class PhaseAndRaidwideComponent : EncounterComponent
    {
        private struct HintEntry
        {
            public uint ActionId;
            public float TriggerAtSec;
            public byte Severity;
            public string HintCode;
        }

        private const int MaxHints = 8;
        private readonly HintEntry[] _hints = new HintEntry[MaxHints];
        private int _hintCount;
        private readonly Ex70aEncounterScript _script;
        private readonly ThunderPlatformComponent _thunderPlatform;
        private readonly StanceAndCataclysmComponent _stanceCataclysm;

        public ValiPhase CurrentPhase { get; private set; }

        public PhaseAndRaidwideComponent(
            Ex70aEncounterScript module,
            ThunderPlatformComponent thunderPlatform,
            StanceAndCataclysmComponent stanceCataclysm)
            : base(module)
        {
            _script = module;
            _thunderPlatform = thunderPlatform;
            _stanceCataclysm = stanceCataclysm;
        }

        public override void Reset()
        {
            CurrentPhase = ValiPhase.None;
            _hintCount = 0;
            _script.ClearArenaModifierSynced(ModIdDynamicArena);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(36817u); // SkyruinIce
            sink.RegisterOwnedActionId(36818u); // SkyruinIceAOE
            sink.RegisterOwnedActionId(36819u); // SkyruinThunderAOE
            sink.RegisterOwnedActionId(36820u); // SkyruinFireAOE
            sink.RegisterOwnedActionId(36821u); // DisasterZoneIce
            sink.RegisterOwnedActionId(36822u); // DisasterZoneIceAOE
            sink.RegisterOwnedActionId(36823u); // DisasterZoneThunder
            sink.RegisterOwnedActionId(36824u); // DisasterZoneThunderAOE
            sink.RegisterOwnedActionId(36825u); // DisasterZoneFire
            sink.RegisterOwnedActionId(36826u); // DisasterZoneFireAOE
            sink.RegisterOwnedActionId(36839u); // Triscourge
            sink.RegisterOwnedActionId(36858u); // IceTalon
            sink.RegisterOwnedActionId(36871u); // WrathUnfurled
            sink.RegisterOwnedActionId(36872u); // Tulidisaster
            sink.RegisterOwnedActionId(36873u); // TulidisasterAOE3
            sink.RegisterOwnedActionId(36874u); // TulidisasterAOE1
            sink.RegisterOwnedActionId(36875u); // TulidisasterAOE2
            sink.RegisterOwnedActionId(37452u); // TulidisasterEnrage
            sink.RegisterOwnedActionId(37453u); // TulidisasterEnrageAOE3
            sink.RegisterOwnedActionId(37454u); // TulidisasterEnrageAOE1
            sink.RegisterOwnedActionId(37455u); // TulidisasterEnrageAOE2
            sink.RegisterOwnedActionId(38339u); // SkyruinThunder
            sink.RegisterOwnedActionId(38340u); // SkyruinFire
            sink.RegisterOwnedActionId(38546u); // RuinForetold
            sink.RegisterOwnedActionId(39237u); // WrathUnfurledAOE
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            switch (cast.ActionId)
            {
                case 38340u: // SkyruinFire
                case 36820u: // SkyruinFireAOE
                    EnterPhase(ValiPhase.Fire);
                    AddHint(cast.ActionId, end, 4, "skyruin_fire");
                    break;
                case 36817u: // SkyruinIce
                case 36818u: // SkyruinIceAOE
                    EnterPhase(ValiPhase.Ice);
                    AddHint(cast.ActionId, end, 4, "skyruin_ice");
                    break;
                case 38339u: // SkyruinThunder
                case 36819u: // SkyruinThunderAOE
                    EnterPhase(ValiPhase.Thunder);
                    AddHint(cast.ActionId, end, 4, "skyruin_thunder");
                    break;
                case 36825u: // DisasterZoneFire
                case 36826u: // DisasterZoneFireAOE
                case 36821u: // DisasterZoneIce
                case 36822u: // DisasterZoneIceAOE
                case 36823u: // DisasterZoneThunder
                case 36824u: // DisasterZoneThunderAOE
                    _thunderPlatform.ClearRequirements();
                    _script.ClearArenaModifierSynced(ModIdDynamicArena);
                    AddHint(cast.ActionId, end, 4, "disaster_zone");
                    break;
                case 36839u: // Triscourge
                    AddHint(cast.ActionId, end, 4, "triscourge");
                    break;
                case 38546u: // RuinForetold
                    EnterPhase(ValiPhase.Adds);
                    AddHint(cast.ActionId, end, 4, "ruin_foretold");
                    break;
                case 36872u: // Tulidisaster
                    AddHint(cast.ActionId, end + 3.2f, 5, "tulidisaster");
                    break;
                case 36871u: // WrathUnfurled
                case 39237u: // WrathUnfurledAOE
                    AddHint(cast.ActionId, end, 4, "wrath_unfurled");
                    break;
                case 37452u: // TulidisasterEnrage
                    AddHint(cast.ActionId, end + 3.2f, 5, "enrage");
                    break;
                case 36858u: // IceTalon
                    AddHint(cast.ActionId, end + 1f, 4, "ice_talon_tb");
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 36820u: // SkyruinFireAOE
                    EnterPhase(ValiPhase.Fire);
                    RemoveHint(38340u);
                    RemoveHint(36820u);
                    break;
                case 36818u: // SkyruinIceAOE
                    EnterPhase(ValiPhase.Ice);
                    RemoveHint(36817u);
                    RemoveHint(36818u);
                    break;
                case 36819u: // SkyruinThunderAOE
                    EnterPhase(ValiPhase.Thunder);
                    RemoveHint(38339u);
                    RemoveHint(36819u);
                    break;
                case 36826u: // DisasterZoneFireAOE
                case 36822u: // DisasterZoneIceAOE
                case 36824u: // DisasterZoneThunderAOE
                    _thunderPlatform.ClearRequirements();
                    _script.ClearArenaModifierSynced(ModIdDynamicArena);
                    RemoveHint(36825u);
                    RemoveHint(36826u);
                    RemoveHint(36821u);
                    RemoveHint(36822u);
                    RemoveHint(36823u);
                    RemoveHint(36824u);
                    break;
                case 36874u: // TulidisasterAOE1
                case 36875u: // TulidisasterAOE2
                    AddHint(cast.ActionId, nowSec + 8.0f, 5, "tulidisaster");
                    break;
                case 36873u: // TulidisasterAOE3
                    RemoveHint(36872u);
                    RemoveHint(36874u);
                    RemoveHint(36875u);
                    break;
                case 37454u: // TulidisasterEnrageAOE1
                case 37455u: // TulidisasterEnrageAOE2
                    AddHint(cast.ActionId, nowSec + 8.0f, 5, "enrage");
                    break;
                case 37453u: // TulidisasterEnrageAOE3
                    RemoveHint(37452u);
                    RemoveHint(37454u);
                    RemoveHint(37455u);
                    break;
                case 39237u: // WrathUnfurledAOE
                    RemoveHint(36871u);
                    RemoveHint(39237u);
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _hintCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _hints[i].TriggerAtSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var bossId = world.HasPrimaryBoss ? world.PrimaryBoss.EntityId : 0UL;
            for (var i = 0; i < _hintCount; i++)
            {
                ref readonly var h = ref _hints[i];
                var kind = h.ActionId == 36858u ? CombatHintKind.TankBuster : CombatHintKind.Raidwide;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = kind,
                    SourceEntityId = bossId,
                    ActionOrStatusId = h.ActionId,
                    TriggerAtSec = h.TriggerAtSec,
                    Severity = h.Severity,
                    HintCode = h.HintCode,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private void EnterPhase(ValiPhase phase)
        {
            CurrentPhase = phase;
            _stanceCataclysm.SetActivePhase(phase);
            _thunderPlatform.ClearRequirements();
            _script.ClearArenaModifierSynced(ModIdDynamicArena);
        }

        private void AddHint(uint actionId, float triggerAtSec, byte severity, string code)
        {
            for (var i = 0; i < _hintCount; i++)
            {
                if (_hints[i].ActionId == actionId)
                {
                    _hints[i].TriggerAtSec = triggerAtSec;
                    _hints[i].Severity = severity;
                    _hints[i].HintCode = code;
                    return;
                }
            }
            if (_hintCount < MaxHints)
            {
                _hints[_hintCount++] = new HintEntry
                {
                    ActionId = actionId,
                    TriggerAtSec = triggerAtSec,
                    Severity = severity,
                    HintCode = code
                };
            }
        }

        private void RemoveHint(uint actionId)
        {
            for (var i = _hintCount - 1; i >= 0; i--)
            {
                if (_hints[i].ActionId == actionId)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int idx)
        {
            var last = --_hintCount;
            if (idx < last)
                _hints[idx] = _hints[last];
        }
    }

    /// <summary>
    /// Tracks ThunderPlatform levitate vs ground 2x3 checkerboard grid (SID 3974 Levitate).
    /// </summary>
    private sealed class ThunderPlatformComponent : EncounterComponent
    {
        private PartyBitMask _levitating;
        private PartyBitMask _requireHint;
        private PartyBitMask _requireLevitating;

        public ThunderPlatformComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _levitating = PartyBitMask.Empty;
            _requireHint = PartyBitMask.Empty;
            _requireLevitating = PartyBitMask.Empty;
        }

        public void SetRequirement(int slot, bool requireLevitating)
        {
            if ((uint)slot >= 8u)
                return;
            _requireHint = _requireHint.With(slot);
            _requireLevitating = requireLevitating
                ? _requireLevitating.With(slot)
                : _requireLevitating.Without(slot);
        }

        public void SetAll(bool requireLevitating)
        {
            _requireHint = PartyBitMask.All8;
            _requireLevitating = requireLevitating ? PartyBitMask.All8 : PartyBitMask.Empty;
        }

        public void ClearRequirements()
        {
            _requireHint = PartyBitMask.Empty;
            _requireLevitating = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterStateBinding(TraversalStateMask.Levitating, SidLevitate);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidLevitate && actor.PartySlot >= 0)
                _levitating = _levitating.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidLevitate && actor.PartySlot >= 0)
                _levitating = _levitating.Without(actor.PartySlot);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var slot = world.PlayerSlot;
            if ((uint)slot >= 8u || !_requireHint.Has(slot))
                return;

            var wantLevitate = _requireLevitating.Has(slot);
            var idBase = 70100u;
            for (var x = 0; x < 2; x++)
            {
                for (var z = 0; z < 3; z++)
                {
                    var cellLevitating = ((x ^ z) & 1) != 0;
                    if (cellLevitating == wantLevitate)
                        continue;

                    var leftCenter = ArenaCenterXZ + new Vector2(-5f - 10f * x, -10f + 10f * z);
                    var rightCenter = ArenaCenterXZ + new Vector2(5f + 10f * x, -10f + 10f * z);
                    sink.SubmitHazard(HazardSpec.Rect(
                        leftCenter, 0f, 5f, 5f, world.NowSec, world.NowSec + 1.0f,
                        backLengthYalms: 5f, id: idBase++, dangerWeight: 2.5f, actionId: 36840u));
                    sink.SubmitHazard(HazardSpec.Rect(
                        rightCenter, 0f, 5f, 5f, world.NowSec, world.NowSec + 1.0f,
                        backLengthYalms: 5f, id: idBase++, dangerWeight: 2.5f, actionId: 36840u));
                }
            }
        }
    }

    /// <summary>
    /// Handles Spikesicle curved donuts/rect (MapEffect 4..13) and IceBoulder SphereShatter circles.
    /// </summary>
    private sealed class SpikesicleAndSphereShatterComponent : EncounterComponent
    {
        private struct SpikeEntry
        {
            public byte ShapeIdx;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private struct BoulderEntry
        {
            public ulong EntityId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private const int MaxSpikes = 12;
        private const int MaxBoulders = 16;

        private readonly SpikeEntry[] _spikes = new SpikeEntry[MaxSpikes];
        private int _spikeCount;
        private readonly BoulderEntry[] _boulders = new BoulderEntry[MaxBoulders];
        private int _boulderCount;
        private Vector2 _lastRealBoulderOrigin;
        private float _lastRealBoulderStartSec = -1000f;
        private Vector2 _lastBossPosXZ = ArenaCenterXZ;
        private float _lastNowSec;
        private uint _nextSeq = 1u;

        public SpikesicleAndSphereShatterComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _spikeCount = 0;
            _boulderCount = 0;
            _lastRealBoulderOrigin = Vector2.Zero;
            _lastRealBoulderStartSec = -1000f;
            _lastBossPosXZ = ArenaCenterXZ;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(36849u); // SpikesicleStart
            sink.RegisterOwnedActionId(36850u); // Spikesicle
            sink.RegisterOwnedActionId(36851u); // SpikesicleRepeat
            sink.RegisterOwnedActionId(36852u); // SpikesicleEnd
            sink.RegisterOwnedActionId(36853u); // SpikesicleAOE1
            sink.RegisterOwnedActionId(36854u); // SpikesicleAOE2
            sink.RegisterOwnedActionId(36855u); // SpikesicleAOE3
            sink.RegisterOwnedActionId(36856u); // SpikesicleAOE4
            sink.RegisterOwnedActionId(36857u); // SpikesicleAOE5
            sink.RegisterOwnedActionId(39261u); // SphereShatter
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State != 0x00020004u || mapEffect.Index < 4 || mapEffect.Index > 13)
                return;
            if (_spikeCount >= MaxSpikes)
                return;

            var idx = mapEffect.Index;
            var shapeIdx = (byte)((idx - 4) >> 1);
            var odd = (idx & 1) != 0;
            var xOffset = idx < 12 ? (odd ? -20f : 20f) : (odd ? 17f : -17f);
            var origin = _lastBossPosXZ + new Vector2(xOffset, 0f);
            var now = mapEffect.ObservedAtSec > 0f ? mapEffect.ObservedAtSec : _lastNowSec;
            var delay = 11.3f + 0.2f * _spikeCount;

            _spikes[_spikeCount++] = new SpikeEntry
            {
                ShapeIdx = shapeIdx,
                OriginXZ = origin,
                StartSec = now,
                EndSec = now + delay,
                Id = 70200u + (_nextSeq++ & 0x7Fu)
            };
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidIceBoulder || _boulderCount >= MaxBoulders)
                return;

            _boulders[_boulderCount++] = new BoulderEntry
            {
                EntityId = actor.EntityId,
                OriginXZ = actor.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + 6.5f,
                Id = 70350u + (_nextSeq++ & 0x7Fu)
            };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 36853u and <= 36857u)
            {
                var shapeIdx = (byte)(cast.ActionId - 36853u);
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _spikeCount; i++)
                {
                    if (_spikes[i].ShapeIdx == shapeIdx && Vector2.DistanceSquared(_spikes[i].OriginXZ, origin) < 9f)
                    {
                        _spikes[i].EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.7f;
                        return;
                    }
                }
                if (_spikeCount < MaxSpikes)
                {
                    _spikes[_spikeCount++] = new SpikeEntry
                    {
                        ShapeIdx = shapeIdx,
                        OriginXZ = origin,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.7f,
                        Id = 70200u + (_nextSeq++ & 0x7Fu)
                    };
                }
            }
            else if (cast.ActionId == 39261u)
            {
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.5f;
                var updated = false;
                for (var i = 0; i < _boulderCount; i++)
                {
                    if (_boulders[i].EntityId == caster.EntityId || Vector2.DistanceSquared(_boulders[i].OriginXZ, origin) < 6.25f)
                    {
                        _boulders[i].EntityId = caster.EntityId;
                        _boulders[i].OriginXZ = origin;
                        _boulders[i].EndSec = castEnd;
                        updated = true;
                        break;
                    }
                }
                if (!updated && _boulderCount < MaxBoulders)
                {
                    _boulders[_boulderCount++] = new BoulderEntry
                    {
                        EntityId = caster.EntityId,
                        OriginXZ = origin,
                        StartSec = nowSec,
                        EndSec = castEnd,
                        Id = 70350u + (_nextSeq++ & 0x7Fu)
                    };
                }

                var dt = nowSec - _lastRealBoulderStartSec;
                if (dt >= 0.8f && dt <= 1.8f)
                {
                    var step = origin - _lastRealBoulderOrigin;
                    var stepLen = step.Length();
                    if (stepLen >= 4.0f && stepLen <= 6.0f)
                    {
                        for (var k = 1; k <= 2; k++)
                        {
                            var predPos = origin + step * k;
                            if (predPos.X < 80f || predPos.X > 120f || predPos.Y < 85f || predPos.Y > 115f)
                                break;
                            var exists = false;
                            for (var i = 0; i < _boulderCount; i++)
                            {
                                if (Vector2.DistanceSquared(_boulders[i].OriginXZ, predPos) < 6.25f)
                                {
                                    exists = true;
                                    break;
                                }
                            }
                            if (!exists && _boulderCount < MaxBoulders)
                            {
                                _boulders[_boulderCount++] = new BoulderEntry
                                {
                                    EntityId = 0UL,
                                    OriginXZ = predPos,
                                    StartSec = nowSec,
                                    EndSec = castEnd + 1.2f * k,
                                    Id = 70350u + (_nextSeq++ & 0x7Fu)
                                };
                            }
                        }
                    }
                }
                _lastRealBoulderOrigin = origin;
                _lastRealBoulderStartSec = nowSec;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 36853u and <= 36857u)
            {
                var shapeIdx = (byte)(cast.ActionId - 36853u);
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _spikeCount; i++)
                {
                    if (_spikes[i].ShapeIdx == shapeIdx
                        && (Vector2.DistanceSquared(_spikes[i].OriginXZ, origin) < 9f || _spikes[i].EndSec <= nowSec + 0.15f))
                    {
                        RemoveSpikeAt(i);
                        return;
                    }
                }
            }
            else if (cast.ActionId == 39261u)
            {
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _boulderCount; i++)
                {
                    if (_boulders[i].EntityId == caster.EntityId
                        || Vector2.DistanceSquared(_boulders[i].OriginXZ, origin) < 4f
                        || _boulders[i].EndSec <= nowSec + 0.15f)
                    {
                        RemoveBoulderAt(i);
                        return;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 36853u and <= 36857u)
            {
                if (_spikeCount <= 0)
                    return;
                var shapeIdx = (byte)(cast.ActionId - 36853u);
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var remIdx = -1;
                var bestDistSq = 9f;
                for (var i = 0; i < _spikeCount; i++)
                {
                    if (_spikes[i].ShapeIdx != shapeIdx)
                        continue;
                    var dSq = Vector2.DistanceSquared(_spikes[i].OriginXZ, origin);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        remIdx = i;
                    }
                }
                if (remIdx < 0)
                {
                    for (var i = 0; i < _spikeCount; i++)
                    {
                        if (_spikes[i].ShapeIdx == shapeIdx)
                        {
                            remIdx = i;
                            break;
                        }
                    }
                }
                RemoveSpikeAt(remIdx >= 0 ? remIdx : 0);
            }
            else if (cast.ActionId == 39261u)
            {
                if (_boulderCount <= 0)
                    return;
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var remIdx = -1;
                for (var i = 0; i < _boulderCount; i++)
                {
                    if (_boulders[i].EntityId == caster.EntityId)
                    {
                        remIdx = i;
                        break;
                    }
                }
                if (remIdx < 0)
                {
                    var bestDistSq = 4f;
                    for (var i = 0; i < _boulderCount; i++)
                    {
                        var dSq = Vector2.DistanceSquared(_boulders[i].OriginXZ, origin);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            remIdx = i;
                        }
                    }
                }
                RemoveBoulderAt(remIdx >= 0 ? remIdx : 0);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            _lastNowSec = world.NowSec;
            if (world.HasPrimaryBoss)
                _lastBossPosXZ = world.PrimaryBoss.PosXZ;

            for (var i = _spikeCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _spikes[i].EndSec + 0.05f)
                    RemoveSpikeAt(i);
            }
            for (var i = _boulderCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _boulders[i].EndSec + 0.05f)
                    RemoveBoulderAt(i);
            }
            SortSpikes();
            SortBoulders();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_spikeCount > 0)
            {
                var earliestSpike = _spikes[0].EndSec;
                var spikeEmit = _spikeCount > 4 ? 4 : _spikeCount;
                for (var i = 0; i < spikeEmit; i++)
                {
                    ref readonly var s = ref _spikes[i];
                    // Expose adjacent overlapping 1.2s spike waves together so the solver avoids stepping into the next ring.
                    var isCurrentSpike = s.EndSec <= earliestSpike + 1.3f;
                    if (!isCurrentSpike && s.EndSec > earliestSpike + 2.6f)
                        continue;
                    var endSec = MathF.Max(s.EndSec, world.NowSec + 0.15f);
                    var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                    var spec = BuildSpikeHazard(in s, startSec, endSec, isCurrentSpike ? 4.0f : 2.0f);
                    if (isCurrentSpike)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }
            }

            if (_boulderCount > 0)
            {
                var earliestBoulder = _boulders[0].EndSec;
                var boulderEmit = _boulderCount > 4 ? 4 : _boulderCount;
                for (var i = 0; i < boulderEmit; i++)
                {
                    ref readonly var b = ref _boulders[i];
                    var endSec = MathF.Max(b.EndSec, world.NowSec + 0.15f);
                    var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                    var isCurrentBoulder = b.EndSec <= earliestBoulder + 2.6f;
                    var spec = HazardSpec.Circle(b.OriginXZ, 13f, startSec, endSec, id: b.Id, dangerWeight: isCurrentBoulder ? 4.0f : 2.0f, actionId: 39261u);
                    if (isCurrentBoulder)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }
            }
        }

        private void SortSpikes()
        {
            for (var i = 1; i < _spikeCount; i++)
            {
                var key = _spikes[i];
                var j = i - 1;
                while (j >= 0 && _spikes[j].EndSec > key.EndSec)
                {
                    _spikes[j + 1] = _spikes[j];
                    j--;
                }
                _spikes[j + 1] = key;
            }
        }

        private void SortBoulders()
        {
            for (var i = 1; i < _boulderCount; i++)
            {
                var key = _boulders[i];
                var j = i - 1;
                while (j >= 0 && _boulders[j].EndSec > key.EndSec)
                {
                    _boulders[j + 1] = _boulders[j];
                    j--;
                }
                _boulders[j + 1] = key;
            }
        }

        private static HazardSpec BuildSpikeHazard(in SpikeEntry s, float startSec, float endSec, float dangerWeight) => s.ShapeIdx switch
        {
            0 => HazardSpec.Donut(s.OriginXZ, 20f, 25f, startSec, endSec, id: s.Id, dangerWeight: dangerWeight, actionId: 36853u + s.ShapeIdx),
            1 => HazardSpec.Donut(s.OriginXZ, 25f, 30f, startSec, endSec, id: s.Id, dangerWeight: dangerWeight, actionId: 36853u + s.ShapeIdx),
            2 => HazardSpec.Donut(s.OriginXZ, 30f, 35f, startSec, endSec, id: s.Id, dangerWeight: dangerWeight, actionId: 36853u + s.ShapeIdx),
            3 => HazardSpec.Donut(s.OriginXZ, 35f, 40f, startSec, endSec, id: s.Id, dangerWeight: dangerWeight, actionId: 36853u + s.ShapeIdx),
            _ => HazardSpec.Rect(s.OriginXZ, 0f, 40f, 2.5f, startSec, endSec, backLengthYalms: 0f, id: s.Id, dangerWeight: dangerWeight, actionId: 36853u + s.ShapeIdx)
        };

        private void RemoveSpikeAt(int idx)
        {
            for (var i = idx; i < _spikeCount - 1; i++)
                _spikes[i] = _spikes[i + 1];
            _spikeCount--;
        }

        private void RemoveBoulderAt(int idx)
        {
            for (var i = idx; i < _boulderCount - 1; i++)
                _boulders[i] = _boulders[i + 1];
            _boulderCount--;
        }
    }

    /// <summary>
    /// Handles Stance (SusurrantBreath, SlitheringStrike, StranglingCoil), CharringCataclysm pairs,
    /// ChillingCataclysm arcane sphere crosses, and CracklingCataclysm puddles.
    /// </summary>
    private sealed class StanceAndCataclysmComponent : EncounterComponent
    {
        private struct CrossEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private struct PuddleEntry
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private const int MaxCrosses = 16;
        private const int MaxPuddles = 16;

        private bool _stanceActive;
        private uint _stanceActionId;
        private Vector2 _stanceOriginXZ;
        private float _stanceFacingRad;
        private float _stanceEndSec;

        private bool _charringActive;
        private float _charringStartSec;
        private float _charringEndSec;
        private ValiPhase _phase;

        private readonly CrossEntry[] _crosses = new CrossEntry[MaxCrosses];
        private int _crossCount;
        private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
        private int _puddleCount;
        private uint _nextSeq = 1u;

        public bool HasActiveChillingCataclysm => _crossCount > 0;

        public StanceAndCataclysmComponent(EncounterModule module) : base(module) { }

        public void SetActivePhase(ValiPhase phase) => _phase = phase;

        public override void Reset()
        {
            _stanceActive = false;
            _charringActive = false;
            _crossCount = 0;
            _puddleCount = 0;
            _phase = ValiPhase.None;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(36801u); // CracklingCataclysm
            sink.RegisterOwnedActionId(36802u); // ChillingCataclysm
            sink.RegisterOwnedActionId(36803u); // ChillingCataclysmAOE
            sink.RegisterOwnedActionId(36804u); // CharringCataclysm
            sink.RegisterOwnedActionId(36805u); // SusurrantBreathThunder
            sink.RegisterOwnedActionId(36806u); // SusurrantBreathIce
            sink.RegisterOwnedActionId(36807u); // SusurrantBreathFire
            sink.RegisterOwnedActionId(36808u); // SusurrantBreathAOE
            sink.RegisterOwnedActionId(36809u); // SlitheringStrikeThunder
            sink.RegisterOwnedActionId(36810u); // SlitheringStrikeIce
            sink.RegisterOwnedActionId(36811u); // SlitheringStrikeFire
            sink.RegisterOwnedActionId(36812u); // SlitheringStrikeAOE
            sink.RegisterOwnedActionId(36813u); // StranglingCoilThunder
            sink.RegisterOwnedActionId(36814u); // StranglingCoilIce
            sink.RegisterOwnedActionId(36815u); // StranglingCoilFire
            sink.RegisterOwnedActionId(36816u); // StranglingCoilAOE
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidChillingCataclysmSphere)
                return;
            AddCross(actor.PosXZ, 0f, nowSec, nowSec + 5.6f);
            AddCross(actor.PosXZ, MathF.PI * 0.25f, nowSec, nowSec + 5.6f);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.3f;
            switch (cast.ActionId)
            {
                case 36807u: // SusurrantBreathFire
                case 36811u: // SlitheringStrikeFire
                case 36815u: // StranglingCoilFire
                    _phase = ValiPhase.Fire;
                    _charringActive = true;
                    _charringStartSec = nowSec;
                    _charringEndSec = end + 2.2f;
                    break;
                case 36806u: // SusurrantBreathIce
                case 36810u: // SlitheringStrikeIce
                case 36814u: // StranglingCoilIce
                    _phase = ValiPhase.Ice;
                    break;
                case 36805u: // SusurrantBreathThunder
                case 36809u: // SlitheringStrikeThunder
                case 36813u: // StranglingCoilThunder
                    _phase = ValiPhase.Thunder;
                    break;
                case 36808u: // SusurrantBreathAOE
                case 36812u: // SlitheringStrikeAOE
                case 36816u: // StranglingCoilAOE
                    _stanceActive = true;
                    _stanceActionId = cast.ActionId;
                    _stanceOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _stanceFacingRad = cast.RotationRad;
                    _stanceEndSec = end;
                    if (_phase == ValiPhase.Fire)
                    {
                        _charringActive = true;
                        _charringStartSec = nowSec;
                        _charringEndSec = end + 1.4f;
                    }
                    break;
                case 36803u: // ChillingCataclysmAOE
                    AddCross(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.5f);
                    break;
                case 36801u: // CracklingCataclysm
                    if (_puddleCount < MaxPuddles)
                    {
                        _puddles[_puddleCount++] = new PuddleEntry
                        {
                            CasterId = caster.EntityId,
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            StartSec = nowSec,
                            EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.0f,
                            Id = 70500u + (_nextSeq++ & 0x7Fu)
                        };
                    }
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 36808u:
                case 36812u:
                case 36816u:
                    _stanceActive = false;
                    break;
                case 36804u: // CharringCataclysm
                    _charringActive = false;
                    break;
                case 36803u: // ChillingCataclysmAOE
                    _crossCount = 0;
                    break;
                case 36801u: // CracklingCataclysm
                    for (var i = _puddleCount - 1; i >= 0; i--)
                    {
                        if (_puddles[i].CasterId == caster.EntityId)
                            RemovePuddleAt(i);
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_stanceActive && world.NowSec > _stanceEndSec + 0.3f)
                _stanceActive = false;
            if (_charringActive && world.NowSec > _charringEndSec + 0.3f)
                _charringActive = false;
            for (var i = _crossCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _crosses[i].EndSec + 0.5f)
                    RemoveCrossAt(i);
            }
            for (var i = _puddleCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _puddles[i].EndSec + 0.3f)
                    RemovePuddleAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_stanceActive)
            {
                var stanceEnd = MathF.Max(_stanceEndSec, world.NowSec + 0.15f);
                var stanceStart = MathF.Max(world.NowSec, stanceEnd - 0.35f);
                var hazard = _stanceActionId switch
                {
                    36808u => HazardSpec.Cone(_stanceOriginXZ, _stanceFacingRad, 50f, 40f * DegToRad, stanceStart, stanceEnd, id: 70400u, dangerWeight: 4.5f, actionId: 36808u),
                    36812u => HazardSpec.Cone(_stanceOriginXZ, _stanceFacingRad, 24.8f, 90f * DegToRad, stanceStart, stanceEnd, id: 70401u, dangerWeight: 4.5f, actionId: 36812u),
                    _ => HazardSpec.Donut(_stanceOriginXZ, 8f, 30f, stanceStart, stanceEnd, id: 70402u, dangerWeight: 4.5f, actionId: _stanceActionId)
                };
                sink.SubmitHazard(in hazard);
            }

            // Wait until the stance cleave/donut finishes before pulling players toward support stacks.
            if (_charringActive && !_stanceActive)
            {
                var charEnd = MathF.Max(_charringEndSec, world.NowSec + 0.15f);
                var charStart = MathF.Max(world.NowSec, charEnd - 0.35f);
                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;

                Span<ulong> carrierIds = stackalloc ulong[8];
                Span<Vector2> carrierPos = stackalloc Vector2[8];
                Span<PartyPosition> carrierPartyPos = stackalloc PartyPosition[8];
                Span<int> carrierSlots = stackalloc int[8];
                var carrierCount = 0;
                var selfCarrierIdx = -1;

                for (var i = 0; i < world.Party.Length && carrierCount < 8; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.IsDead || m.Role is not (JobRole.Tank or JobRole.Healer))
                        continue;
                    var pSlot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (m.EntityId == selfId)
                        selfCarrierIdx = carrierCount;
                    carrierIds[carrierCount] = m.EntityId;
                    carrierPos[carrierCount] = m.PosXZ;
                    carrierPartyPos[carrierCount] = m.PartyPosition;
                    carrierSlots[carrierCount] = pSlot;
                    carrierCount++;
                }

                if (carrierCount > 0)
                {
                    if (selfCarrierIdx >= 0)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.PersonalDamage,
                            TargetEntityId = selfId,
                            TargetPartyMask = PartyBitMask.All8,
                            ActionOrStatusId = 36804u,
                            TriggerAtSec = charEnd,
                            Severity = 3,
                            HintCode = "stack_soak"
                        });
                        for (var c = 0; c < carrierCount; c++)
                        {
                            if (c == selfCarrierIdx)
                                continue;
                            sink.SubmitHazard(HazardSpec.Circle(
                                carrierPos[c], 4f, charStart, charEnd,
                                HazardCertainty.DeterministicStatic, carrierIds[c], 70410u + (uint)c, dangerWeight: 2.5f, actionId: 36804u));
                        }
                    }
                    else if (carrierCount == 1)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = carrierPos[0],
                            RadiusYalms = 3.2f,
                            TargetEntityId = carrierIds[0],
                            TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = _charringStartSec,
                            EndSec = _charringEndSec,
                            DeadbandYalms = 1.0f,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var slots = default(SlotCandidateBuffer8);
                        var slotAllowed = PartyBitMask.All8;
                        var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                            ? world.Player.PartyPosition.ToMask()
                            : PartyPositionMask.None;
                        var myCarrierIdx = -1;
                        var hasGrouping = false;

                        var pairOpt = Module.ActiveStrategy.GetOption("charring.pairs", "support_melee");
                        var pairPreset = string.Equals(pairOpt, "clock_adjacent", StringComparison.OrdinalIgnoreCase)
                            ? PartnerPairPreset.ClockAdjacent
                            : PartnerPairPreset.SupportMelee;

                        for (var c = 0; c < carrierCount; c++)
                        {
                            if ((uint)carrierSlots[c] < 8u && carrierSlots[c] != selfSlot)
                                slotAllowed = slotAllowed.Without(carrierSlots[c]);

                            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                                PartyGroupingMode.PartnerPairs,
                                carrierPartyPos[..carrierCount],
                                c,
                                out var groupMask,
                                pairPreset);
                            if (resolved)
                            {
                                hasGrouping = true;
                                if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                                    myCarrierIdx = c;
                            }

                            slots[c] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)c,
                                AnchorXZ = carrierPos[c],
                                CoreRadiusYalms = 3.2f,
                                AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                                IsVitalSlot = true,
                                MinSoakers = 1,
                                MaxSoakers = 1
                            };
                        }

                        if (hasGrouping && myCarrierIdx >= 0)
                        {
                            for (var c = 0; c < carrierCount; c++)
                            {
                                if (c == myCarrierIdx)
                                    continue;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    carrierPos[c], 4f, charStart, charEnd,
                                    HazardCertainty.DeterministicStatic, carrierIds[c], 70410u + (uint)c, dangerWeight: 2.5f, actionId: 36804u));
                            }
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = 36804u,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.RoleBalancedPairStack,
                            SlotCount = (byte)carrierCount,
                            Slots = slots,
                            ResolveAtSec = _charringEndSec,
                            AllowedPartyMask = slotAllowed
                        });
                    }
                }
            }

            for (var i = 0; i < _crossCount; i++)
            {
                ref readonly var c = ref _crosses[i];
                var crossEnd = MathF.Max(c.EndSec, world.NowSec + 0.15f);
                var crossStart = MathF.Max(world.NowSec, crossEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Cross(c.OriginXZ, c.FacingRad, 40f, 2.5f, crossStart, crossEnd, id: c.Id, dangerWeight: 2.2f, actionId: 36803u));
            }

            for (var i = 0; i < _puddleCount; i++)
            {
                ref readonly var p = ref _puddles[i];
                var puddleEnd = MathF.Max(p.EndSec, world.NowSec + 0.15f);
                var puddleStart = MathF.Max(world.NowSec, puddleEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(p.OriginXZ, 6f, puddleStart, puddleEnd, id: p.Id, dangerWeight: 2.0f, actionId: 36801u));
            }
        }

        private void AddCross(Vector2 origin, float facingRad, float startSec, float endSec)
        {
            for (var i = 0; i < _crossCount; i++)
            {
                if (Vector2.DistanceSquared(_crosses[i].OriginXZ, origin) < 1f &&
                    MathF.Abs(MechanicsMath.AngleDelta(_crosses[i].FacingRad, facingRad)) < 0.1f)
                {
                    _crosses[i].EndSec = endSec;
                    return;
                }
            }
            if (_crossCount < MaxCrosses)
            {
                _crosses[_crossCount++] = new CrossEntry
                {
                    OriginXZ = origin,
                    FacingRad = facingRad,
                    StartSec = startSec,
                    EndSec = endSec,
                    Id = 70450u + (_nextSeq++ & 0x3Fu)
                };
            }
        }

        private void RemoveCrossAt(int idx)
        {
            var last = --_crossCount;
            if (idx < last)
                _crosses[idx] = _crosses[last];
        }

        private void RemovePuddleAt(int idx)
        {
            var last = --_puddleCount;
            if (idx < last)
                _puddles[idx] = _puddles[last];
        }
    }

    /// <summary>
    /// Handles VolcanicDrop (MapEffect 0x0E/0x0F + puddles) and NorthernCross (MapEffect 0x03 avalanche rect).
    /// NorthernCross yields while ChillingCataclysm crosses are active so safespots remain readable.
    /// </summary>
    private sealed class VolcanicDropAndNorthernCrossComponent : EncounterComponent
    {
        private struct PuddleEntry
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private const int MaxPuddles = 16;

        private readonly StanceAndCataclysmComponent _stanceCataclysm;
        private bool _volcanoActive;
        private bool _volcanoErupting;
        private int _volcanoPulseCount;
        private Vector2 _volcanoOriginXZ;
        private float _volcanoEndSec;
        private float _volcanoClearAtSec;

        private bool _crossActive;
        private uint _crossActionId = 36827u;
        private Vector2 _crossOriginXZ;
        private float _crossFacingRad;
        private float _crossEndSec;

        private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
        private int _puddleCount;
        private float _lastNowSec;
        private uint _nextSeq = 1u;

        public VolcanicDropAndNorthernCrossComponent(EncounterModule module, StanceAndCataclysmComponent stanceCataclysm)
            : base(module)
        {
            _stanceCataclysm = stanceCataclysm;
        }

        public override void Reset()
        {
            _volcanoActive = false;
            _volcanoErupting = false;
            _volcanoPulseCount = 0;
            _crossActive = false;
            _crossActionId = 36827u;
            _puddleCount = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(36827u); // NorthernCrossR
            sink.RegisterOwnedActionId(36828u); // NorthernCrossL
            sink.RegisterOwnedActionId(36836u); // VolcanicDropPuddle
            sink.RegisterOwnedActionId(36837u); // VolcanicDropVisual
            sink.RegisterOwnedActionId(36838u); // VolcanicDropAOE
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            var now = mapEffect.ObservedAtSec > 0f ? mapEffect.ObservedAtSec : _lastNowSec;
            if (mapEffect.Index == 0x0E || mapEffect.Index == 0x0F)
            {
                if (mapEffect.State == 0x00200010u)
                {
                    _volcanoActive = true;
                    _volcanoErupting = false;
                    _volcanoPulseCount = 0;
                    _volcanoOriginXZ = ArenaCenterXZ + new Vector2(mapEffect.Index == 0x0E ? 13f : -13f, 0f);
                    _volcanoEndSec = now + 7.8f;
                    _volcanoClearAtSec = now + 12.2f;
                }
                else if (mapEffect.State == 0x02000100u)
                {
                    _volcanoActive = false;
                    _volcanoErupting = false;
                    _volcanoPulseCount = 0;
                }
            }
            else if (mapEffect.Index == 0x03)
            {
                Vector2 pos;
                if (mapEffect.State == 0x00200010u)
                    pos = new Vector2(131.487f, 107.988f);
                else if (mapEffect.State == 0x00020001u)
                    pos = new Vector2(116.472f, 127.977f);
                else
                    return;

                _crossActive = true;
                _crossActionId = 36827u;
                _crossOriginXZ = pos;
                _crossFacingRad = -126.875f * DegToRad;
                _crossEndSec = now + 9.2f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 36836u)
            {
                if (_puddleCount < MaxPuddles)
                {
                    _puddles[_puddleCount++] = new PuddleEntry
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f,
                        Id = 70600u + (_nextSeq++ & 0x3Fu)
                    };
                }
            }
            else if (cast.ActionId == 36827u || cast.ActionId == 36828u)
            {
                _crossActive = true;
                _crossActionId = cast.ActionId;
                _crossOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _crossFacingRad = cast.RotationRad;
                _crossEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.0f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 36837u: // VolcanicDropVisual (fires ~0.6s before pulse 1)
                    if (_volcanoActive)
                    {
                        _volcanoErupting = true;
                        _volcanoEndSec = MathF.Max(_volcanoEndSec, nowSec + 1.0f);
                    }
                    break;
                case 36838u: // VolcanicDropAOE (5 pulses at ~0.6s cadence)
                    if (_volcanoActive)
                    {
                        _volcanoErupting = true;
                        _volcanoPulseCount++;
                        if (_volcanoPulseCount >= 5)
                        {
                            _volcanoActive = false;
                            _volcanoErupting = false;
                            _volcanoPulseCount = 0;
                        }
                        else
                        {
                            _volcanoEndSec = MathF.Max(_volcanoEndSec, nowSec + 0.9f);
                        }
                    }
                    break;
                case 36827u: // NorthernCrossR
                case 36828u: // NorthernCrossL
                    _crossActive = false;
                    break;
                case 36836u: // VolcanicDropPuddle
                    for (var i = _puddleCount - 1; i >= 0; i--)
                    {
                        if (_puddles[i].CasterId == caster.EntityId)
                            RemovePuddleAt(i);
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            _lastNowSec = world.NowSec;
            if (_volcanoActive && world.NowSec > _volcanoClearAtSec + 1.0f)
            {
                _volcanoActive = false;
                _volcanoErupting = false;
                _volcanoPulseCount = 0;
            }
            if (_crossActive && world.NowSec > _crossEndSec + 0.5f)
                _crossActive = false;
            for (var i = _puddleCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _puddles[i].EndSec + 0.3f)
                    RemovePuddleAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_volcanoActive)
            {
                var volcEnd = _volcanoErupting
                    ? MathF.Max(_volcanoEndSec, world.NowSec + 0.5f)
                    : MathF.Max(_volcanoEndSec, world.NowSec + 0.15f);
                var volcStart = _volcanoErupting
                    ? world.NowSec
                    : MathF.Max(world.NowSec, volcEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    _volcanoOriginXZ, 20f, volcStart, volcEnd, id: 70660u, dangerWeight: 5.0f, actionId: 36838u));
            }
            for (var i = 0; i < _puddleCount; i++)
            {
                ref readonly var p = ref _puddles[i];
                var puddleEnd = MathF.Max(p.EndSec, world.NowSec + 0.15f);
                var puddleStart = MathF.Max(world.NowSec, puddleEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    p.OriginXZ, 2f, puddleStart, puddleEnd, id: p.Id, dangerWeight: 1.8f, actionId: 36836u));
            }
            if (_crossActive && !_stanceCataclysm.HasActiveChillingCataclysm)
            {
                var crossEnd = MathF.Max(_crossEndSec, world.NowSec + 0.15f);
                var crossStart = MathF.Max(world.NowSec, crossEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(
                    _crossOriginXZ, _crossFacingRad, 60f, 12.5f, crossStart, crossEnd,
                    backLengthYalms: 0f, id: 70670u, dangerWeight: 2.5f, actionId: _crossActionId));
            }
        }

        private void RemovePuddleAt(int idx)
        {
            var last = --_puddleCount;
            if (idx < last)
                _puddles[idx] = _puddles[last];
        }
    }

    /// <summary>
    /// Handles MountainFire tank-alternating towers (r=3) and wide follow-up cones (165 deg half-angle).
    /// Non-tanks and the previous tower soaker see the cone as forbidden.
    /// </summary>
    private sealed class MountainFireComponent : EncounterComponent
    {
        private bool _towerActive;
        private bool _coneActive;
        private Vector2 _posXZ;
        private float _facingRad;
        private float _startSec;
        private float _towerEndSec;
        private float _coneEndSec;
        private PartyBitMask _lastSoakers;

        public MountainFireComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _towerActive = false;
            _coneActive = false;
            _lastSoakers = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(36876u); // MountainFire
            sink.RegisterOwnedActionId(36889u); // MountainFireTower
            sink.RegisterOwnedActionId(36890u); // MountainFireConeAOE
            sink.RegisterOwnedActionId(36891u); // UnmitigatedExplosion
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 36876u)
            {
                _lastSoakers = PartyBitMask.Empty;
            }
            else if (cast.ActionId == 36889u)
            {
                _towerActive = true;
                _coneActive = true;
                _posXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _startSec = nowSec;
                _towerEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f;
                _coneEndSec = _towerEndSec + 0.4f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 36889u)
            {
                _towerActive = false;
                if (cast.TargetEntityId != 0UL)
                {
                    _lastSoakers = PartyBitMask.Empty;
                    _lastSoakersPendingId = cast.TargetEntityId;
                }
            }
            else if (cast.ActionId == 36890u)
            {
                _coneActive = false;
            }
        }

        private ulong _lastSoakersPendingId;

        public override void Update(in EncounterWorldView world)
        {
            if (_lastSoakersPendingId != 0UL)
            {
                if (world.TryFindPartySlot(_lastSoakersPendingId, out var slot))
                    _lastSoakers = _lastSoakers.With(slot);
                _lastSoakersPendingId = 0UL;
            }
            if (_towerActive && world.NowSec > _towerEndSec + 0.3f)
            {
                // Fallback: record only the single closest tank inside tower radius so hit 2 never forbids both tanks.
                _lastSoakers = PartyBitMask.Empty;
                var closestSlot = -1;
                var closestDistSq = 9.5f;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (m.IsDead || m.Role != JobRole.Tank || (uint)slot >= 8u)
                        continue;
                    var dSq = Vector2.DistanceSquared(m.PosXZ, _posXZ);
                    if (dSq <= closestDistSq)
                    {
                        closestDistSq = dSq;
                        closestSlot = slot;
                    }
                }
                if (closestSlot >= 0)
                    _lastSoakers = _lastSoakers.With(closestSlot);
                _towerActive = false;
            }
            if (_coneActive && world.NowSec > _coneEndSec + 0.5f)
                _coneActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfSlot = world.PlayerSlot;
            var isTank = world.Player.Role == JobRole.Tank;
            var forbidden = !isTank || (selfSlot >= 0 && _lastSoakers.Has(selfSlot));

            // On hit 1 (_lastSoakers empty), assign first tank per strategy (MT default, or ST when st_first).
            if (!forbidden && _lastSoakers.IsEmpty)
            {
                var stFirst = string.Equals(Module.ActiveStrategy.GetOption("mountain_fire.first_tank", "mt_first"), "st_first", StringComparison.OrdinalIgnoreCase);
                var preferredFirst = stFirst ? PartyPosition.ST : PartyPosition.MT;
                var otherAliveTankSlot = -1;
                var selfIsPreferred = world.Player.PartyPosition == preferredFirst;
                var otherIsPreferred = false;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (m.IsDead || m.Role != JobRole.Tank || m.EntityId == world.Player.EntityId || (uint)slot >= 8u)
                        continue;
                    otherAliveTankSlot = slot;
                    if (m.PartyPosition == preferredFirst)
                        otherIsPreferred = true;
                    break;
                }
                if (otherAliveTankSlot >= 0 && !selfIsPreferred && (otherIsPreferred || (selfSlot >= 0 && otherAliveTankSlot < selfSlot)))
                    forbidden = true;
            }

            if (_towerActive && !forbidden)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _posXZ,
                    RadiusYalms = 3f,
                    TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _towerEndSec,
                    DeadbandYalms = 0.8f,
                    IsMandatory = true
                });
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = 36889u,
                    TriggerAtSec = _towerEndSec,
                    Severity = 4,
                    HintCode = "mountain_fire_tb",
                    TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8
                });
            }
            else if (_towerActive && forbidden)
            {
                var towerEnd = MathF.Max(_towerEndSec, world.NowSec + 0.15f);
                var towerStart = MathF.Max(world.NowSec, towerEnd - 0.5f);
                sink.SubmitHazard(HazardSpec.Circle(
                    _posXZ, 3f, towerStart, towerEnd,
                    HazardCertainty.DeterministicStatic, id: 70705u, dangerWeight: 4.0f, actionId: 36889u));
            }

            // Suppress 330-deg follow-up cone for the currently assigned tank while _towerActive so it does not block walking into the tower.
            if (_coneActive && (forbidden || (!_towerActive && Vector2.DistanceSquared(world.Player.PosXZ, _posXZ) > 9f)))
            {
                var coneEnd = MathF.Max(_coneEndSec, world.NowSec + 0.15f);
                var coneStart = MathF.Max(world.NowSec, coneEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Cone(
                    _posXZ, _facingRad, 40f, 165f * DegToRad, coneStart, coneEnd,
                    id: 70700u, dangerWeight: 2.5f, actionId: 36890u));
            }
        }
    }

    /// <summary>
    /// Dispatches Triscourge icon mechanics (507 Bolt, 508 Inferno, 509 Chill) across Fire, Ice, and Thunder phases.
    /// Separates stack, spread, defamation, freezing-move, and ThunderPlatform levitate requirements.
    /// </summary>
    private sealed class TriscourgeComponent : EncounterComponent
    {
        private enum EntryKind : byte
        {
            None = 0,
            FireStack3Hit = 1,
            FireChillMove = 2,
            IceStack = 3,
            IceDefamation = 4,
            Spread5 = 5,
            ThunderStack = 6,
            ThunderSpread8 = 7
        }

        private struct IconEntry
        {
            public EntryKind Kind;
            public ulong TargetEntityId;
            public int RemainingHits;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private const int MaxEntries = 8;
        private readonly IconEntry[] _entries = new IconEntry[MaxEntries];
        private int _count;
        private readonly PhaseAndRaidwideComponent _phaseState;
        private readonly ThunderPlatformComponent _thunderPlatform;
        private uint _nextSeq = 1u;
        private readonly ulong[] _pendingPlatformIds = new ulong[MaxEntries];
        private readonly bool[] _pendingPlatformLevitate = new bool[MaxEntries];
        private int _pendingPlatformCount;

        public TriscourgeComponent(
            EncounterModule module,
            PhaseAndRaidwideComponent phaseState,
            ThunderPlatformComponent thunderPlatform)
            : base(module)
        {
            _phaseState = phaseState;
            _thunderPlatform = thunderPlatform;
        }

        public override void Reset()
        {
            _count = 0;
            _nextSeq = 1u;
            _pendingPlatformCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconCalamitysBolt);
            sink.RegisterOwnedHeadmarkerId(IconCalamitysInferno);
            sink.RegisterOwnedHeadmarkerId(IconCalamitysChill);
            sink.RegisterOwnedActionId(36840u); // ThunderScourgeOfThunderFail
            sink.RegisterOwnedActionId(36841u); // ThunderScourgeOfThunder
            sink.RegisterOwnedActionId(36842u); // FireIceScourgeOfThunder
            sink.RegisterOwnedActionId(36844u); // IceScourgeOfIce
            sink.RegisterOwnedActionId(36845u); // ThunderScourgeOfFire
            sink.RegisterOwnedActionId(36846u); // IceScourgeOfFire
            sink.RegisterOwnedActionId(36847u); // FireScourgeOfFire
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedTarget = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (resolvedTarget == 0UL)
                return;

            var phase = _phaseState.CurrentPhase;
            switch (iconId)
            {
                case IconCalamitysInferno: // 508
                    if (phase == ValiPhase.Ice)
                        AddEntry(EntryKind.IceStack, resolvedTarget, 1, nowSec, nowSec + 7.1f);
                    else if (phase == ValiPhase.Thunder)
                        AddEntry(EntryKind.ThunderStack, resolvedTarget, 1, nowSec, nowSec + 7.1f);
                    else
                        AddEntry(EntryKind.FireStack3Hit, resolvedTarget, 3, nowSec, nowSec + 7.1f);
                    break;
                case IconCalamitysChill: // 509
                    if (phase == ValiPhase.Ice)
                    {
                        AddEntry(EntryKind.IceDefamation, resolvedTarget, 1, nowSec, nowSec + 7.1f);
                    }
                    else if (phase == ValiPhase.Thunder)
                    {
                        AddEntry(EntryKind.ThunderSpread8, resolvedTarget, 1, nowSec, nowSec + 7.1f);
                        QueuePlatformHint(actor, resolvedTarget, levitate: true);
                    }
                    else
                    {
                        AddEntry(EntryKind.FireChillMove, resolvedTarget, 1, nowSec, nowSec + 7.0f);
                    }
                    break;
                case IconCalamitysBolt: // 507
                    if (phase == ValiPhase.Thunder)
                    {
                        AddEntry(EntryKind.ThunderSpread8, resolvedTarget, 1, nowSec, nowSec + 7.1f);
                        QueuePlatformHint(actor, resolvedTarget, levitate: false);
                    }
                    else
                    {
                        AddEntry(EntryKind.Spread5, resolvedTarget, 1, nowSec, nowSec + 7.1f);
                    }
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 36847u: // FireScourgeOfFire
                    for (var i = _count - 1; i >= 0; i--)
                    {
                        if (_entries[i].Kind == EntryKind.FireStack3Hit &&
                            (cast.TargetEntityId == 0UL || _entries[i].TargetEntityId == cast.TargetEntityId))
                        {
                            _entries[i].RemainingHits--;
                            if (_entries[i].RemainingHits <= 0)
                                RemoveAt(i);
                            else
                                _entries[i].EndSec = nowSec + 3.1f;
                            break;
                        }
                    }
                    break;
                case 36846u: // IceScourgeOfFire
                    RemoveByKindAndTarget(EntryKind.IceStack, cast.TargetEntityId);
                    break;
                case 36844u: // IceScourgeOfIce
                    RemoveByKindAndTarget(EntryKind.IceDefamation, cast.TargetEntityId);
                    break;
                case 36842u: // FireIceScourgeOfThunder
                    RemoveByKindAndTarget(EntryKind.Spread5, cast.TargetEntityId);
                    break;
                case 36845u: // ThunderScourgeOfFire
                    RemoveByKindAndTarget(EntryKind.ThunderStack, cast.TargetEntityId);
                    break;
                case 36840u: // ThunderScourgeOfThunderFail
                case 36841u: // ThunderScourgeOfThunder
                    RemoveByKindAndTarget(EntryKind.ThunderSpread8, cast.TargetEntityId);
                    if (!HasEntryOfKind(EntryKind.ThunderSpread8))
                        _thunderPlatform.ClearRequirements();
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pendingPlatformCount > 0)
            {
                for (var i = 0; i < _pendingPlatformCount; i++)
                {
                    if (world.TryFindPartySlot(_pendingPlatformIds[i], out var slot))
                        _thunderPlatform.SetRequirement(slot, _pendingPlatformLevitate[i]);
                }
                _pendingPlatformCount = 0;
            }

            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                {
                    if (_entries[i].Kind == EntryKind.ThunderSpread8)
                        _thunderPlatform.ClearRequirements();
                    RemoveAt(i);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;

            // Check if local player has a spread/defamation/stack override.
            var selfIsSpreadOrDefam = false;
            var selfIsStackTarget = false;
            var spreadOrDefamMask = PartyBitMask.Empty;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.Kind is EntryKind.IceDefamation or EntryKind.Spread5 or EntryKind.ThunderSpread8)
                {
                    if (e.TargetEntityId == selfId)
                        selfIsSpreadOrDefam = true;
                    if (world.TryFindPartySlot(e.TargetEntityId, out var spSlot) && (uint)spSlot < 8u)
                        spreadOrDefamMask = spreadOrDefamMask.With(spSlot);
                }
                else if (e.Kind is EntryKind.FireStack3Hit or EntryKind.IceStack or EntryKind.ThunderStack)
                {
                    if (e.TargetEntityId == selfId)
                        selfIsStackTarget = true;
                }
            }

            Span<ulong> stackIds = stackalloc ulong[4];
            Span<Vector2> stackPos = stackalloc Vector2[4];
            Span<PartyPosition> stackPartyPos = stackalloc PartyPosition[4];
            Span<int> stackSlots = stackalloc int[4];
            Span<float> stackStart = stackalloc float[4];
            Span<float> stackEnd = stackalloc float[4];
            Span<uint> stackAid = stackalloc uint[4];
            Span<uint> stackHazId = stackalloc uint[4];
            var stackCount = 0;
            var selfStackIdx = -1;
            var selfDefamIdx = -1;
            var otherDefamEntityId = 0UL;
            var otherDefamPos = PartyPosition.None;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (!world.TryFindActor(e.TargetEntityId, out var target) || target.IsDead)
                    continue;

                var endSec = MathF.Max(e.EndSec, world.NowSec + 0.15f);
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);

                switch (e.Kind)
                {
                    case EntryKind.FireChillMove:
                        if (e.TargetEntityId == selfId)
                        {
                            // Trim Freezing lead window to final ~3s so casters can finish GCDs during early countdown.
                            var leadStartSec = MathF.Max(e.StartSec, e.EndSec - 3.0f);
                            if (world.NowSec >= leadStartSec)
                            {
                                sink.SubmitKinematicsOverride(new KinematicsSpec
                                {
                                    Kind = KinematicsKind.Freezing,
                                    OriginXZ = world.Player.PosXZ,
                                    StartSec = leadStartSec,
                                    EndSec = e.EndSec,
                                    TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8
                                });
                            }
                        }
                        break;
                    case EntryKind.IceDefamation:
                        if (e.TargetEntityId == selfId)
                        {
                            selfDefamIdx = i;
                        }
                        else
                        {
                            otherDefamEntityId = e.TargetEntityId;
                            otherDefamPos = target.PartyPosition;
                            sink.SubmitHazard(HazardSpec.Circle(
                                target.PosXZ, 16f, startSec, endSec,
                                HazardCertainty.AllyOwnedDynamic, e.TargetEntityId, e.Id, dangerWeight: 2.5f, actionId: 36844u));
                        }
                        break;
                    case EntryKind.Spread5:
                        if (e.TargetEntityId != selfId)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                target.PosXZ, 5f, startSec, endSec,
                                HazardCertainty.AllyOwnedDynamic, e.TargetEntityId, e.Id, dangerWeight: 2.0f, actionId: 36842u));
                        }
                        break;
                    case EntryKind.ThunderSpread8:
                        if (e.TargetEntityId != selfId)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                target.PosXZ, 8f, startSec, endSec,
                                HazardCertainty.AllyOwnedDynamic, e.TargetEntityId, e.Id, dangerWeight: 2.0f, actionId: 36841u));
                        }
                        break;
                    case EntryKind.FireStack3Hit:
                    case EntryKind.IceStack:
                    case EntryKind.ThunderStack:
                        if (stackCount < 4)
                        {
                            if (e.TargetEntityId == selfId)
                                selfStackIdx = stackCount;
                            stackIds[stackCount] = e.TargetEntityId;
                            stackPos[stackCount] = target.PosXZ;
                            stackPartyPos[stackCount] = target.PartyPosition;
                            stackSlots[stackCount] = world.TryFindPartySlot(e.TargetEntityId, out var cSlot) ? cSlot : -1;
                            stackStart[stackCount] = e.StartSec;
                            stackEnd[stackCount] = e.EndSec;
                            stackAid[stackCount] = e.Kind == EntryKind.FireStack3Hit ? 36847u : (e.Kind == EntryKind.IceStack ? 36846u : 36845u);
                            stackHazId[stackCount] = e.Id;
                            stackCount++;
                        }
                        break;
                }
            }

            if (selfDefamIdx >= 0)
            {
                ref readonly var defam = ref _entries[selfDefamIdx];
                var defamEnd = MathF.Max(defam.EndSec, world.NowSec + 0.15f);
                var defamOpt = Module.ActiveStrategy.GetOption("triscourge.defamation", "south_corners");
                var isSouth = !string.Equals(defamOpt, "north_corners", StringComparison.OrdinalIgnoreCase);
                bool isEast;
                if (otherDefamEntityId != 0UL)
                {
                    var selfRank = Module.ActiveStrategy.GetRoleRank(world.Player.PartyPosition);
                    var otherRank = Module.ActiveStrategy.GetRoleRank(otherDefamPos);
                    isEast = selfRank != otherRank ? selfRank > otherRank : selfId > otherDefamEntityId;
                }
                else
                {
                    isEast = world.Player.PartyPosition switch
                    {
                        PartyPosition.MT or PartyPosition.H1 or PartyPosition.D1 or PartyPosition.D3 => false,
                        PartyPosition.ST or PartyPosition.H2 or PartyPosition.D2 or PartyPosition.D4 => true,
                        _ => world.Player.PosXZ.X >= ArenaCenterXZ.X
                    };
                }

                var cornerAnchor = new Vector2(isEast ? 117f : 83f, isSouth ? 112f : 88f);
                var selfMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = selfId,
                    TargetPartyMask = selfMask,
                    ActionOrStatusId = 36844u,
                    TriggerAtSec = defamEnd,
                    Severity = 3,
                    HintCode = "ice_defamation"
                });
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = cornerAnchor,
                    RadiusYalms = 2.0f,
                    TargetPartyMask = selfMask,
                    Weight = 4.5f,
                    StartSec = defam.StartSec,
                    EndSec = defam.EndSec,
                    DeadbandYalms = 1.0f,
                    IsMandatory = true
                });
            }

            if (stackCount > 0)
            {
                if (selfIsStackTarget || selfIsSpreadOrDefam)
                {
                    if (selfStackIdx >= 0)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.PersonalDamage,
                            TargetEntityId = selfId,
                            TargetPartyMask = PartyBitMask.All8 & ~spreadOrDefamMask,
                            ActionOrStatusId = stackAid[selfStackIdx],
                            TriggerAtSec = stackEnd[selfStackIdx],
                            Severity = 3,
                            HintCode = "stack_soak"
                        });
                    }
                    for (var c = 0; c < stackCount; c++)
                    {
                        if (c == selfStackIdx)
                            continue;
                        var endSec = MathF.Max(stackEnd[c], world.NowSec + 0.15f);
                        var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            stackPos[c], 5f, startSec, endSec,
                            HazardCertainty.DeterministicStatic, stackIds[c], stackHazId[c], dangerWeight: 2.5f, actionId: stackAid[c]));
                    }
                }
                else if (stackCount == 1)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = stackPos[0],
                        RadiusYalms = 4.2f,
                        TargetEntityId = stackIds[0],
                        TargetPartyMask = PartyBitMask.All8 & ~spreadOrDefamMask,
                        Weight = 5f,
                        StartSec = stackStart[0],
                        EndSec = stackEnd[0],
                        DeadbandYalms = 1.0f,
                        IsMandatory = true
                    });
                }
                else
                {
                    var slots = default(SlotCandidateBuffer8);
                    var slotAllowed = PartyBitMask.All8 & ~spreadOrDefamMask;
                    var carrierMask = PartyBitMask.Empty;
                    var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                        ? world.Player.PartyPosition.ToMask()
                        : PartyPositionMask.None;
                    var myCarrierIdx = -1;
                    var nearestCarrierIdx = 0;
                    var nearestDistSq = float.MaxValue;
                    var hasGrouping = false;
                    var earliestEnd = float.PositiveInfinity;

                    for (var c = 0; c < stackCount; c++)
                    {
                        if (stackEnd[c] < earliestEnd)
                            earliestEnd = stackEnd[c];
                        if ((uint)stackSlots[c] < 8u)
                        {
                            carrierMask = carrierMask.With(stackSlots[c]);
                            if (stackSlots[c] != selfSlot)
                                slotAllowed = slotAllowed.Without(stackSlots[c]);
                        }

                        var dSq = Vector2.DistanceSquared(world.Player.PosXZ, stackPos[c]);
                        if (dSq < nearestDistSq)
                        {
                            nearestDistSq = dSq;
                            nearestCarrierIdx = c;
                        }

                        var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                            PartyGroupingMode.LightParty,
                            stackPartyPos[..stackCount],
                            c,
                            out var groupMask);
                        if (resolved)
                        {
                            hasGrouping = true;
                            if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                                myCarrierIdx = c;
                        }

                        slots[c] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)c,
                            AnchorXZ = stackPos[c],
                            CoreRadiusYalms = 4.2f,
                            AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                            ForbiddenPartyMask = spreadOrDefamMask,
                            IsVitalSlot = true,
                            MinSoakers = 3,
                            MaxSoakers = 3
                        };
                    }

                    var aliveNonCarriers = 0;
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        ref readonly var m = ref world.Party[i];
                        var pSlot = m.PartySlot >= 0 ? m.PartySlot : i;
                        if (m.IsDead || (uint)pSlot >= 8u)
                            continue;
                        if (!carrierMask.Has(pSlot) && !spreadOrDefamMask.Has(pSlot))
                            aliveNonCarriers++;
                    }

                    if (aliveNonCarriers <= 1)
                    {
                        var chosen = myCarrierIdx >= 0 ? myCarrierIdx : nearestCarrierIdx;
                        for (var c = 0; c < stackCount; c++)
                        {
                            if (c == chosen)
                                continue;
                            var endSec = MathF.Max(stackEnd[c], world.NowSec + 0.15f);
                            var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                            sink.SubmitHazard(HazardSpec.Circle(
                                stackPos[c], 5f, startSec, endSec,
                                HazardCertainty.DeterministicStatic, stackIds[c], stackHazId[c], dangerWeight: 2.5f, actionId: stackAid[c]));
                        }
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = stackPos[chosen],
                            RadiusYalms = 4.2f,
                            TargetEntityId = stackIds[chosen],
                            TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = stackStart[chosen],
                            EndSec = stackEnd[chosen],
                            DeadbandYalms = 1.0f,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var perSlotMin = (byte)Math.Clamp(aliveNonCarriers / stackCount, 1, 3);
                        for (var c = 0; c < stackCount; c++)
                            slots[c] = slots[c] with { MinSoakers = perSlotMin, MaxSoakers = 3 };

                        if (hasGrouping && myCarrierIdx >= 0)
                        {
                            for (var c = 0; c < stackCount; c++)
                            {
                                if (c == myCarrierIdx)
                                    continue;
                                var endSec = MathF.Max(stackEnd[c], world.NowSec + 0.15f);
                                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                                sink.SubmitHazard(HazardSpec.Circle(
                                    stackPos[c], 5f, startSec, endSec,
                                    HazardCertainty.DeterministicStatic, stackIds[c], stackHazId[c], dangerWeight: 2.5f, actionId: stackAid[c]));
                            }
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = stackAid[0],
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.RoleBalancedPairStack,
                            SlotCount = (byte)stackCount,
                            Slots = slots,
                            ResolveAtSec = earliestEnd,
                            AllowedPartyMask = slotAllowed
                        });
                    }
                }
            }
        }

        private void QueuePlatformHint(in EncounterActor actor, ulong targetEntityId, bool levitate)
        {
            if (actor.EntityId == targetEntityId && actor.PartySlot >= 0)
            {
                _thunderPlatform.SetRequirement(actor.PartySlot, levitate);
            }
            else if (targetEntityId != 0UL)
            {
                for (var i = 0; i < _pendingPlatformCount; i++)
                {
                    if (_pendingPlatformIds[i] == targetEntityId)
                    {
                        _pendingPlatformLevitate[i] = levitate;
                        return;
                    }
                }
                if (_pendingPlatformCount < MaxEntries)
                {
                    _pendingPlatformIds[_pendingPlatformCount] = targetEntityId;
                    _pendingPlatformLevitate[_pendingPlatformCount] = levitate;
                    _pendingPlatformCount++;
                }
            }
        }

        private void AddEntry(EntryKind kind, ulong targetId, int hits, float startSec, float endSec)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetEntityId == targetId && _entries[i].Kind == kind)
                {
                    _entries[i].RemainingHits = hits;
                    _entries[i].StartSec = startSec;
                    _entries[i].EndSec = endSec;
                    return;
                }
            }
            if (_count < MaxEntries)
            {
                _entries[_count++] = new IconEntry
                {
                    Kind = kind,
                    TargetEntityId = targetId,
                    RemainingHits = hits,
                    StartSec = startSec,
                    EndSec = endSec,
                    Id = 70800u + (_nextSeq++ & 0x3Fu)
                };
            }
        }

        private void RemoveByKindAndTarget(EntryKind kind, ulong targetEntityId)
        {
            if (targetEntityId == 0UL)
            {
                RemoveByKind(kind);
                return;
            }
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].Kind == kind && _entries[i].TargetEntityId == targetEntityId)
                    RemoveAt(i);
            }
        }

        private bool HasEntryOfKind(EntryKind kind)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].Kind == kind)
                    return true;
            }
            return false;
        }

        private void RemoveByKind(EntryKind kind)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].Kind == kind)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int idx)
        {
            var last = --_count;
            if (idx < last)
                _entries[idx] = _entries[last];
        }
    }

    /// <summary>
    /// Handles FreezingDust cast (36848) proactive movement warning before SID 3523 is applied.
    /// </summary>
    private sealed class FreezingDustComponent : EncounterComponent
    {
        private bool _active;
        private float _startSec;
        private float _endSec;

        public FreezingDustComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(36848u); // FreezingDust
            sink.RegisterOwnedHeadmarkerId(225u); // FreezingDust keep-moving marker (0xE1)
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 36848u)
                return;
            _active = true;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.8f) + 1.0f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 2.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Freezing,
                OriginXZ = world.Player.PosXZ,
                StartSec = _startSec,
                EndSec = _endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }

    /// <summary>
    /// Handles HailOfFeathers (36893..36898), BlightedBolt (36831/36832/36833 + ground platform),
    /// ThunderousBreath (36834/36835 + levitate platform), and ArcaneLightning (39002 + tether 6).
    /// </summary>
    private sealed class HailFeathersAndThunderComponent : EncounterComponent
    {
        private struct CircleEntry
        {
            public ulong TargetId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private struct LineEntry
        {
            public ulong SourceId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private const int MaxCircles = 8;
        private const int MaxLines = 16;

        private readonly ThunderPlatformComponent _thunderPlatform;
        private readonly CircleEntry[] _feathers = new CircleEntry[MaxCircles];
        private int _featherCount;
        private readonly CircleEntry[] _blighted = new CircleEntry[MaxCircles];
        private int _blightedCount;
        private bool _blightedPlatformActive;
        private float _blightedPlatformEndSec;
        private bool _breathActive;
        private Vector2 _breathOriginXZ;
        private float _breathFacingRad;
        private float _breathEndSec;
        private readonly LineEntry[] _lines = new LineEntry[MaxLines];
        private int _lineCount;
        private uint _nextSeq = 1u;

        public HailFeathersAndThunderComponent(EncounterModule module, ThunderPlatformComponent thunderPlatform)
            : base(module)
        {
            _thunderPlatform = thunderPlatform;
        }

        public override void Reset()
        {
            _featherCount = 0;
            _blightedCount = 0;
            _blightedPlatformActive = false;
            _blightedPlatformEndSec = 0f;
            _breathActive = false;
            _lineCount = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(36829u); // HailOfFeathers
            sink.RegisterOwnedActionId(36831u); // BlightedBolt
            sink.RegisterOwnedActionId(36832u); // BlightedBoltFail
            sink.RegisterOwnedActionId(36833u); // BlightedBoltAOE
            sink.RegisterOwnedActionId(36834u); // ThunderousBreath
            sink.RegisterOwnedActionId(36835u); // ThunderousBreathAOE
            sink.RegisterOwnedActionId(36893u); // HailOfFeathersAOE1
            sink.RegisterOwnedActionId(36894u); // HailOfFeathersAOE2
            sink.RegisterOwnedActionId(36895u); // HailOfFeathersAOE3
            sink.RegisterOwnedActionId(36896u); // HailOfFeathersAOE4
            sink.RegisterOwnedActionId(36897u); // HailOfFeathersAOE5
            sink.RegisterOwnedActionId(36898u); // HailOfFeathersAOE6
            sink.RegisterOwnedActionId(39002u); // ArcaneLightning
            sink.RegisterOwnedTetherId(TetherArcaneLightning);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidArcaneSphere)
                AddLine(actor.EntityId, actor.PosXZ, actor.FacingRad, nowSec, nowSec + 8.6f);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherArcaneLightning)
                AddLine(source.EntityId, source.PosXZ, source.FacingRad, nowSec, nowSec + 8.6f);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 36893u and <= 36898u)
            {
                if (_featherCount < MaxCircles)
                {
                    _feathers[_featherCount++] = new CircleEntry
                    {
                        TargetId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.0f,
                        Id = 70900u + (cast.ActionId - 36893u)
                    };
                }
            }
            else if (cast.ActionId == 36831u) // BlightedBolt
            {
                _blightedPlatformActive = true;
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                _blightedPlatformEndSec = castEnd + 1.5f;
                _thunderPlatform.SetAll(requireLevitating: false);
            }
            else if (cast.ActionId == 36833u) // BlightedBoltAOE
            {
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.8f;
                if (_blightedPlatformActive)
                    _blightedPlatformEndSec = MathF.Max(_blightedPlatformEndSec, castEnd + 0.5f);
                if (_blightedCount < MaxCircles)
                {
                    _blighted[_blightedCount++] = new CircleEntry
                    {
                        TargetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        StartSec = nowSec,
                        EndSec = castEnd,
                        Id = 70920u + (_nextSeq++ & 0x1Fu)
                    };
                }
            }
            else if (cast.ActionId == 36834u) // ThunderousBreath
            {
                _thunderPlatform.SetAll(requireLevitating: true);
            }
            else if (cast.ActionId == 36835u) // ThunderousBreathAOE
            {
                _breathActive = true;
                _breathOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _breathFacingRad = cast.RotationRad;
                _breathEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.9f;
            }
            else if (cast.ActionId == 39002u) // ArcaneLightning
            {
                AddLine(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad,
                    nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 36831u && _blightedPlatformActive)
            {
                _blightedPlatformActive = false;
                _thunderPlatform.ClearRequirements();
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 36893u and <= 36898u)
            {
                for (var i = _featherCount - 1; i >= 0; i--)
                {
                    if (_feathers[i].TargetId == caster.EntityId || _feathers[i].Id == 70900u + (cast.ActionId - 36893u))
                        RemoveCircleAt(_feathers, ref _featherCount, i);
                }
            }
            else if (cast.ActionId == 36831u)
            {
                if (_blightedPlatformActive)
                {
                    _blightedPlatformActive = false;
                    _thunderPlatform.ClearRequirements();
                }
            }
            else if (cast.ActionId == 36833u)
            {
                _blightedCount = 0;
                if (_blightedPlatformActive)
                {
                    _blightedPlatformActive = false;
                    _thunderPlatform.ClearRequirements();
                }
            }
            else if (cast.ActionId == 36835u)
            {
                _breathActive = false;
                _thunderPlatform.ClearRequirements();
            }
            else if (cast.ActionId == 39002u)
            {
                for (var i = _lineCount - 1; i >= 0; i--)
                {
                    if (_lines[i].SourceId == caster.EntityId)
                        RemoveLineAt(i);
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _featherCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _feathers[i].EndSec + 0.5f)
                    RemoveCircleAt(_feathers, ref _featherCount, i);
            }
            for (var i = _blightedCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _blighted[i].EndSec + 0.5f)
                    RemoveCircleAt(_blighted, ref _blightedCount, i);
            }
            if (_blightedPlatformActive && world.NowSec > _blightedPlatformEndSec)
            {
                _blightedPlatformActive = false;
                _thunderPlatform.ClearRequirements();
            }
            if (_breathActive && world.NowSec > _breathEndSec + 0.5f)
            {
                _breathActive = false;
                _thunderPlatform.ClearRequirements();
            }
            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].EndSec + 0.5f)
                    RemoveLineAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            // Emit earliest HailOfFeathers plus up to 1 future wave.
            var emitted = 0;
            for (var i = 0; i < _featherCount && emitted < 2; i++)
            {
                ref readonly var f = ref _feathers[i];
                var featherEnd = MathF.Max(f.EndSec, world.NowSec + 0.15f);
                var featherStart = MathF.Max(world.NowSec, featherEnd - 0.35f);
                var featherActionId = 36893u + (f.Id - 70900u);
                var spec = HazardSpec.Circle(f.OriginXZ, 20f, featherStart, featherEnd, id: f.Id, dangerWeight: 1.5f, actionId: featherActionId);
                if (emitted == 0)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
                emitted++;
            }

            // BlightedBolt: check whether at least one feather is dead to reveal safe zone; else focus add.
            if (_blightedCount > 0)
            {
                var hasDead = false;
                for (var i = 0; i < _blightedCount; i++)
                {
                    if (!world.TryFindActor(_blighted[i].TargetId, out var feather) || feather.IsDead)
                    {
                        hasDead = true;
                        break;
                    }
                }
                for (var i = 0; i < _blightedCount; i++)
                {
                    ref readonly var b = ref _blighted[i];
                    if (world.TryFindActor(b.TargetId, out var feather) && !feather.IsDead)
                    {
                        if (hasDead || _blightedCount < 6)
                        {
                            var bEnd = MathF.Max(b.EndSec, world.NowSec + 0.15f);
                            var bStart = MathF.Max(world.NowSec, bEnd - 0.35f);
                            sink.SubmitHazard(HazardSpec.Circle(
                                feather.PosXZ, 8f, bStart, bEnd, id: b.Id, dangerWeight: 2.2f, actionId: 36833u));
                        }
                        else
                        {
                            sink.SubmitPriorityTarget(new PriorityTargetSpec
                            {
                                EntityId = feather.EntityId,
                                DataId = OidFeatherOfRuin,
                                Kind = PriorityTargetKind.FocusAdd,
                                Priority = 15,
                                ReasonCode = "kill_feather"
                            });
                        }
                    }
                }
            }

            if (_breathActive)
            {
                var brEnd = MathF.Max(_breathEndSec, world.NowSec + 0.15f);
                var brStart = MathF.Max(world.NowSec, brEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Cone(
                    _breathOriginXZ, _breathFacingRad, 50f, 67.5f * DegToRad, brStart, brEnd,
                    id: 70950u, dangerWeight: 2.5f, actionId: 36835u));
            }

            for (var i = 0; i < _lineCount; i++)
            {
                ref readonly var l = ref _lines[i];
                var lEnd = MathF.Max(l.EndSec, world.NowSec + 0.15f);
                var lStart = MathF.Max(world.NowSec, lEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(
                    l.OriginXZ, l.FacingRad, 50f, 2.5f, lStart, lEnd,
                    backLengthYalms: 0f, id: l.Id, dangerWeight: 2.2f, actionId: 39002u));
            }
        }

        private void AddLine(ulong sourceId, Vector2 originXZ, float facingRad, float startSec, float endSec)
        {
            for (var i = 0; i < _lineCount; i++)
            {
                if (_lines[i].SourceId == sourceId)
                {
                    _lines[i].OriginXZ = originXZ;
                    _lines[i].FacingRad = facingRad;
                    _lines[i].EndSec = endSec;
                    return;
                }
            }
            if (_lineCount < MaxLines)
            {
                _lines[_lineCount++] = new LineEntry
                {
                    SourceId = sourceId,
                    OriginXZ = originXZ,
                    FacingRad = facingRad,
                    StartSec = startSec,
                    EndSec = endSec,
                    Id = 70960u + (_nextSeq++ & 0x1Fu)
                };
            }
        }

        private static void RemoveCircleAt(CircleEntry[] buf, ref int count, int idx)
        {
            var last = --count;
            if (idx < last)
                buf[idx] = buf[last];
        }

        private void RemoveLineAt(int idx)
        {
            var last = --_lineCount;
            if (idx < last)
                _lines[idx] = _lines[last];
        }
    }

    /// <summary>
    /// Handles Ruinfall 2-tank tower (36861), 25y directional knockback (36863), and puddles (39130).
    /// </summary>
    private sealed class RuinfallComponent : EncounterComponent
    {
        private struct PuddleEntry
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private const int MaxPuddles = 8;

        private bool _towerActive;
        private Vector2 _towerOriginXZ;
        private float _towerStartSec;
        private float _towerEndSec;

        private bool _kbActive;
        private Vector2 _kbOriginXZ;
        private float _kbFacingRad;
        private float _kbStartSec;
        private float _kbEndSec;

        private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
        private int _puddleCount;
        private uint _nextSeq = 1u;

        public RuinfallComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _towerActive = false;
            _kbActive = false;
            _puddleCount = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(36860u); // Ruinfall
            sink.RegisterOwnedActionId(36861u); // RuinfallTower
            sink.RegisterOwnedActionId(36863u); // RuinfallKnockback
            sink.RegisterOwnedActionId(39130u); // RuinfallAOE
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 36861u)
            {
                _towerActive = true;
                _towerOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _towerStartSec = nowSec;
                _towerEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.6f;
            }
            else if (cast.ActionId == 36863u)
            {
                _kbActive = true;
                _kbOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _kbFacingRad = cast.RotationRad;
                _kbStartSec = nowSec;
                _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.0f;
            }
            else if (cast.ActionId == 39130u && _puddleCount < MaxPuddles)
            {
                _puddles[_puddleCount++] = new PuddleEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 9.5f,
                    Id = 71020u + (_nextSeq++ & 0x1Fu)
                };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 36861u)
                _towerActive = false;
            else if (cast.ActionId == 36863u)
                _kbActive = false;
            else if (cast.ActionId == 39130u)
            {
                for (var i = _puddleCount - 1; i >= 0; i--)
                {
                    if (_puddles[i].CasterId == caster.EntityId)
                    {
                        var last = --_puddleCount;
                        if (i < last)
                            _puddles[i] = _puddles[last];
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_towerActive && world.NowSec > _towerEndSec + 0.3f)
                _towerActive = false;
            if (_kbActive && world.NowSec > _kbEndSec + 0.3f)
                _kbActive = false;
            for (var i = _puddleCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _puddles[i].EndSec + 0.3f)
                {
                    var last = --_puddleCount;
                    if (i < last)
                        _puddles[i] = _puddles[last];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_towerActive)
            {
                if (world.Player.Role == JobRole.Tank)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = _towerOriginXZ,
                        RadiusYalms = 6f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = _towerStartSec,
                        EndSec = _towerEndSec,
                        DeadbandYalms = 1.0f,
                        IsMandatory = true
                    });
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        ActionOrStatusId = 36861u,
                        TriggerAtSec = _towerEndSec,
                        Severity = 4,
                        HintCode = "ruinfall_tb",
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                    });
                }
                else
                {
                    var tEnd = MathF.Max(_towerEndSec, world.NowSec + 0.15f);
                    var tStart = MathF.Max(world.NowSec, tEnd - 0.5f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        _towerOriginXZ, 6f, tStart, tEnd,
                        HazardCertainty.DeterministicStatic, id: 71010u, dangerWeight: 4.5f, actionId: 36861u));
                }
            }

            if (_kbActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _kbOriginXZ,
                    DirectionRad = _kbFacingRad,
                    DistanceYalms = 25f,
                    StartSec = _kbStartSec,
                    EndSec = _kbEndSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }

            for (var i = 0; i < _puddleCount; i++)
            {
                ref readonly var p = ref _puddles[i];
                var pEnd = MathF.Max(p.EndSec, world.NowSec + 0.15f);
                var pStart = MathF.Max(world.NowSec, pEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(p.OriginXZ, 6f, pStart, pEnd, id: p.Id, dangerWeight: 2.0f, actionId: 39130u));
            }
        }
    }

    /// <summary>
    /// Handles Beacons add priority (incl. IceBoulderJail > Beacons/FeatherOfRuin > Boss),
    /// CalamitousCry wild charge (34722/26708 -> 36869), and CalamitousEcho cone (36870).
    /// </summary>
    private sealed class BeaconsAndCalamitousCryComponent : EncounterComponent
    {
        private bool _wildChargeActive;
        private ulong _wildChargeTargetId;
        private float _wildChargeStartSec;
        private float _wildChargeEndSec;

        private bool _echoActive;
        private Vector2 _echoOriginXZ;
        private float _echoFacingRad;
        private float _echoEndSec;
        private int _chargeCount;

        public BeaconsAndCalamitousCryComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _wildChargeActive = false;
            _wildChargeTargetId = 0UL;
            _echoActive = false;
            _chargeCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(26708u); // CalamitousCryTargetRest
            sink.RegisterOwnedActionId(34722u); // CalamitousCryTargetFirst
            sink.RegisterOwnedActionId(36866u); // CalamitousCryFirst
            sink.RegisterOwnedActionId(36867u); // CalamitousCryRest
            sink.RegisterOwnedActionId(36868u); // CalamitousCryEnrage
            sink.RegisterOwnedActionId(36869u); // CalamitousCryAOE
            sink.RegisterOwnedActionId(36870u); // CalamitousEcho
            sink.RegisterOwnedActionId(38245u); // RuinForetoldBeaconsDead1
            sink.RegisterOwnedActionId(38246u); // RuinForetoldBeaconsDead2
            sink.RegisterOwnedActionId(38247u); // RuinForetoldBeaconsDead3
            sink.RegisterOwnedActionId(38323u); // RuinForetoldEnd
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 36870u) // CalamitousEcho
            {
                _echoActive = true;
                _echoOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _echoFacingRad = cast.RotationRad;
                _echoEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
            }
            else if (cast.ActionId == 36866u || cast.ActionId == 36867u)
            {
                _wildChargeStartSec = nowSec;
                _wildChargeEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.0f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 34722u: // CalamitousCryTargetFirst
                    _chargeCount = 0;
                    _wildChargeActive = cast.TargetEntityId != 0UL;
                    _wildChargeTargetId = cast.TargetEntityId;
                    _wildChargeStartSec = nowSec;
                    _wildChargeEndSec = nowSec + 6.0f;
                    break;
                case 26708u: // CalamitousCryTargetRest
                    _wildChargeActive = cast.TargetEntityId != 0UL;
                    _wildChargeTargetId = cast.TargetEntityId;
                    _wildChargeStartSec = nowSec;
                    _wildChargeEndSec = nowSec + 6.0f;
                    break;
                case 36869u: // CalamitousCryAOE
                    _chargeCount++;
                    _wildChargeActive = false;
                    _wildChargeTargetId = 0UL;
                    break;
                case 36868u: // CalamitousCryEnrage
                case 38323u: // RuinForetoldEnd
                    _chargeCount = 0;
                    _wildChargeActive = false;
                    _wildChargeTargetId = 0UL;
                    break;
                case 36870u: // CalamitousEcho
                    _echoActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_wildChargeActive && world.NowSec > _wildChargeEndSec + 0.5f)
            {
                _wildChargeActive = false;
                _wildChargeTargetId = 0UL;
            }
            if (_echoActive && world.NowSec > _echoEndSec + 0.5f)
                _echoActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            // Target priority matching BMR CalculateModuleAIHints: IceBoulderJail(20) > Beacons/Feather(10) > Boss(1).
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.IsDead || !a.IsTargetable || !a.IsHostile)
                    continue;

                if (a.DataId == OidIceBoulderJail)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 20,
                        ReasonCode = "break_jail"
                    });
                }
                else if (a.DataId is OidThunderousBeacon or OidFlameKissedBeacon or OidGlacialBeacon)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 12,
                        ReasonCode = "focus_beacon"
                    });
                }
                else if (a.DataId == OidFeatherOfRuin)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "focus_feather"
                    });
                }
                else if (a.DataId == OidBoss)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 1,
                        ReasonCode = "boss"
                    });
                }
            }

            if (_wildChargeActive && _wildChargeTargetId != 0UL && world.TryFindActor(_wildChargeTargetId, out var target) && !target.IsDead)
            {
                var selfId = world.Player.EntityId;
                if (_wildChargeTargetId == selfId)
                {
                    // Do not retreat infinitely behind self when self is the wild charge target.
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.PersonalDamage,
                        TargetEntityId = selfId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        ActionOrStatusId = 36869u,
                        TriggerAtSec = _wildChargeEndSec,
                        Severity = 3,
                        HintCode = "wild_charge_target"
                    });
                }
                else
                {
                    var srcPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
                    var dir = MechanicsMath.NormalizeOrDefault(target.PosXZ - srcPos, new Vector2(0f, 1f));
                    var dist = Vector2.Distance(srcPos, target.PosXZ);
                    var isTank = world.Player.Role == JobRole.Tank;
                    Vector2 goalPos;
                    if (isTank)
                    {
                        // Alternate lead tank (closest to boss) between MT and ST across successive wild charges per strategy.
                        var stFirst = string.Equals(Module.ActiveStrategy.GetOption("calamitous_cry.first_tank", "mt_first"), "st_first", StringComparison.OrdinalIgnoreCase);
                        var isStLead = ((_chargeCount & 1) != 0) ^ stFirst;
                        var isLeadTank = isStLead
                            ? world.Player.PartyPosition == PartyPosition.ST
                            : world.Player.PartyPosition != PartyPosition.ST;
                        var tankRatio = isLeadTank ? 0.35f : 0.60f;
                        goalPos = srcPos + dir * MathF.Max(2f, dist * tankRatio);
                    }
                    else
                    {
                        goalPos = target.PosXZ;
                    }

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = goalPos,
                        RadiusYalms = 2.5f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = _wildChargeStartSec,
                        EndSec = _wildChargeEndSec,
                        DeadbandYalms = 1.0f,
                        IsMandatory = true
                    });
                }
            }

            if (_echoActive)
            {
                var echoEnd = MathF.Max(_echoEndSec, world.NowSec + 0.15f);
                var echoStart = MathF.Max(world.NowSec, echoEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Cone(
                    _echoOriginXZ, _echoFacingRad, 40f, 10f * DegToRad, echoStart, echoEnd,
                    id: 71100u, dangerWeight: 2.0f, actionId: 36870u));
            }
        }
    }
}
