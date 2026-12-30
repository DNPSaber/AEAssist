using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D11antitower;

/// <summary>
/// Generated from BossModReborn CFC 141 for duty 'd11antitower' (Territory 1111).
/// Custom BMR mechanics implemented with zero-allocation components.
/// </summary>
public sealed class D11antitowerEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d11antitower";
    public const uint MapTerritoryId = 1111u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D11antitowerEncounterScript()
    {
        RegisterBoss(new D111ZuroRoggoModule(), [0x14FCu]);
        RegisterBoss(new D112ZiggyModule(), [0x3D82u]);
        RegisterBoss(new D113CalcabrinaModule(), [0x1503u]);
    }

    private sealed class D111ZuroRoggoModule : EncounterModule
    {
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(-365f, -230f), 20f, 2.01f),
            ArenaCutout.Rect(new Vector2(-365f, -270f), 20f, 1.75f),
        ];

        private static ArenaBoundsSpec BuildBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(new Vector2(-365f, -250f), 19.5f * MathF.Cos(MathF.PI / 32f), 0f, DoorwayCutouts);

        public D111ZuroRoggoModule()
            : base(BuildBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D11Antitower/D111ZuroRoggo.cs
            // Prioritize PoroggoChoirtoad (0x14FD) matching CalculateModuleAIHints.
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x14FDu], priority: 1, PriorityTargetKind.FocusAdd, "d111_poroggo_choirtoad"));
            ActivatePersistentComponent(new FrogSongComponent(this));
            ActivatePersistentComponent(new DiscordantHarmonyComponent(this));
            ActivatePersistentComponent(new OdiousCroakComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5538u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5979u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5977u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 3513u, Severity = 4, HintCode = "cleanse" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 5539u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Alerts players to kill PoroggoChoirtoad adds while any party member has Toad (SID 439).</summary>
        private sealed class FrogSongComponent : EncounterComponent
        {
            private const uint SidToad = 439u;
            private const uint AidFrogSong = 5541u;
            private const uint OidPoroggoChoirtoad = 0x14FDu;

            public FrogSongComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var hasToad = false;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    if (world.HasStatus(world.Party[i].EntityId, SidToad))
                    {
                        hasToad = true;
                        break;
                    }
                }

                if (!hasToad)
                    return;

                var pos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : world.Player.PosXZ;
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = AidFrogSong,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = pos,
                    Label = "KILL ADDS: FROG SONG"
                });

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile || actor.DataId != OidPoroggoChoirtoad)
                        continue;

                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "d111_stop_frog_song"
                    });
                }
            }
        }

        /// <summary>Tracks spawned Chirp (0x14FE) R6 circles exploding via DiscordantHarmony (5543) after 8.7s.</summary>
        private sealed class DiscordantHarmonyComponent : EncounterComponent
        {
            private const uint OidChirp = 0x14FEu;
            private const uint AidDiscordantHarmony = 5543u;
            private const float RadiusYalms = 6f;
            private const float DelaySec = 8.7f;
            private const int MaxChirps = 16;

            private struct ChirpEntry
            {
                public ulong EntityId;
                public uint HazardId;
                public Vector2 PosXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly ChirpEntry[] _chirps = new ChirpEntry[MaxChirps];
            private int _count;

            public DiscordantHarmonyComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_chirps, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidDiscordantHarmony);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidChirp)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_chirps[i].EntityId == actor.EntityId)
                    {
                        _chirps[i].PosXZ = actor.PosXZ;
                        return;
                    }
                }

                if (_count < MaxChirps)
                {
                    var endSec = nowSec + DelaySec;
                    _chirps[_count++] = new ChirpEntry
                    {
                        EntityId = actor.EntityId,
                        HazardId = AidDiscordantHarmony ^ unchecked((uint)actor.EntityId),
                        PosXZ = actor.PosXZ,
                        StartSec = MathF.Max(nowSec, endSec - 0.35f),
                        EndSec = endSec
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDiscordantHarmony && _count > 0)
                {
                    Array.Clear(_chirps, 0, _count);
                    _count = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _chirps[i].EndSec + 3f)
                    {
                        RemoveAt(i);
                        continue;
                    }

                    if (world.TryFindActor(_chirps[i].EntityId, out var chirp))
                        _chirps[i].PosXZ = chirp.PosXZ;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _chirps[i];
                    sink.SubmitHazard(HazardSpec.Circle(c.PosXZ, RadiusYalms, c.StartSec, c.EndSec, ownerEntityId: c.EntityId, id: c.HazardId, actionId: AidDiscordantHarmony));
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_chirps, index + 1, _chirps, index, rem);
                _chirps[--_count] = default;
            }
        }

        /// <summary>OdiousCroak (5540) persistent R14 120-deg cone across 12 repeated event casts.</summary>
        private sealed class OdiousCroakComponent : EncounterComponent
        {
            private const uint AidOdiousCroak = 5540u;
            private const float RangeYalms = 14f;
            private const float HalfAngleRad = 60f * (MathF.PI / 180f);
            private const int TotalCasts = 12;

            private bool _active;
            private int _numCasts;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _startSec;
            private float _endSec;

            public OdiousCroakComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidOdiousCroak);

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidOdiousCroak)
                    return;

                if (!_active)
                {
                    _active = true;
                    _originXZ = caster.PosXZ;
                    _facingRad = cast.RotationRad;
                    _startSec = nowSec;
                    _endSec = nowSec + 12f;
                }

                if (++_numCasts >= TotalCasts)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitHazard(HazardSpec.Cone(
                    _originXZ, _facingRad, RangeYalms, HalfAngleRad,
                    _startSec, _endSec, id: AidOdiousCroak, actionId: AidOdiousCroak));
            }
        }
    }

    private sealed class D112ZiggyModule : EncounterModule
    {
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(166f, 138f), 1.1f, 20f),
            ArenaCutout.Rect(new Vector2(207f, 137f), 2.6f, 20f),
        ];

        private static ArenaBoundsSpec BuildBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(new Vector2(185.8f, 137.5f), 20.06f * MathF.Cos(MathF.PI / 36f), 0f, DoorwayCutouts);

        public D112ZiggyModule()
            : base(BuildBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D11Antitower/D112Ziggy.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1111/C141 The Antitower).
            ActivatePersistentComponent(new JitteringJounceComponent(this));
            // 31832 (3.0s cone) / 31839 (4.0s circle) / 31838 (6.0s circle): all ta=false, r=0 -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31832u, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31839u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31838u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 31837u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 31835u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>JitteringJounce (Tether 2 -> AID 31840) charge rect bait plus Stardust (0x3D83) LoS shelter for the target.</summary>
        private sealed class JitteringJounceComponent : EncounterComponent
        {
            private const uint TetherJounce = 2u;
            private const uint AidJounce = 31840u;
            private const uint OidStardust = 0x3D83u;
            private const float ChargeHalfWidthYalms = 3f;
            private const float MaxRangeYalms = 40f;
            private const float DefaultDurationSec = 6.5f;

            private bool _active;
            private ulong _sourceId;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public JitteringJounceComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidJounce);
                sink.RegisterOwnedTetherId(TetherJounce);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherJounce || tether.TargetEntityId == 0UL)
                    return;

                if (!_active || _targetId == 0UL)
                {
                    _active = true;
                    _sourceId = source.EntityId;
                    _targetId = tether.TargetEntityId;
                    _startSec = nowSec;
                    _endSec = nowSec + DefaultDurationSec;
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != TetherJounce)
                    return;
                if (_active && (source.EntityId == _sourceId || (tether.TargetEntityId != 0UL && tether.TargetEntityId == _targetId) || source.EntityId == _targetId))
                    _endSec = MathF.Min(_endSec, nowSec + 0.5f);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_active && cast.ActionId == AidJounce)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.5f)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL)
                    return;

                if (!world.TryFindActor(_targetId, out var target) || target.IsDead || target.DataId == OidStardust)
                    return;

                EncounterActor boss;
                if (_sourceId != 0UL && world.TryFindActor(_sourceId, out var src))
                    boss = src;
                else if (world.HasPrimaryBoss)
                    boss = world.PrimaryBoss;
                else
                    return;

                if (world.Player.EntityId == _targetId)
                {
                    var blockers = default(LineOfSightBlockerBuffer16);
                    byte blockerCount = 0;
                    for (var i = 0; i < world.Actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
                    {
                        ref readonly var actor = ref world.Actors[i];
                        if (actor.DataId != OidStardust || actor.IsDead)
                            continue;
                        var radius = actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 2.0f;
                        blockers[blockerCount++] = new LineOfSightBlocker(actor.PosXZ, radius);
                    }

                    if (blockerCount > 0)
                    {
                        var spec = new LineOfSightShelterSpec
                        {
                            Id = AidJounce,
                            Mode = LineOfSightMode.Radial,
                            OriginXZ = boss.PosXZ,
                            MaxRangeYalms = MaxRangeYalms,
                            StartSec = _startSec,
                            EndSec = _endSec,
                            SafeInsideHitbox = false,
                            BlockersImpassable = true,
                            DangerWeight = 5f,
                            OwnerEntityId = boss.EntityId,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Blockers = blockers,
                            BlockerCount = blockerCount
                        };
                        sink.SubmitLineOfSightShelter(in spec);
                    }

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = AidJounce,
                        Kind = RadarMarkerKind.TextHint,
                        PosXZ = target.PosXZ,
                        Label = "HIDE BEHIND METEOR",
                        ExpiresAtSec = _endSec
                    });
                }
                else
                {
                    var delta = target.PosXZ - boss.PosXZ;
                    var dist = delta.Length();
                    if (dist <= 0.1f)
                        return;

                    var facing = MechanicsMath.FacingFromDirection(delta);
                    sink.SubmitHazard(HazardSpec.Rect(
                        boss.PosXZ, facing, dist + ChargeHalfWidthYalms, ChargeHalfWidthYalms,
                        _startSec, _endSec, certainty: HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: boss.EntityId, id: AidJounce, actionId: AidJounce, dangerWeight: 2f));
                }
            }
        }
    }

    private sealed class D113CalcabrinaModule : EncounterModule
    {
        private static ArenaBoundsSpec BuildBounds() =>
            ArenaBoundsSpec.CustomDiff(
                new Vector2(232f, -182f), 19.5f * MathF.Cos(MathF.PI / 36f), 0f,
                new Vector2(252f, -182f), 1.15f, 20f);

        public D113CalcabrinaModule()
            : base(BuildBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D11Antitower/D113Calcabrina.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1111/C141 The Antitower).
            // Prioritize player dolls matching CalculateModuleAIHints.
            ActivatePersistentComponent(new AddsPriorityComponent(
                this, [0x15E3u, 0x15E1u, 0x15E2u, 0x15E0u],
                priority: 1, PriorityTargetKind.FocusAdd, "d113_player_doll"));
            ActivatePersistentComponent(new SlapstickComponent(this));
            ActivatePersistentComponent(new BraceParryComponent(this));
            ActivatePersistentComponent(new TerrifyingGlanceComponent(this));
            // 5551 (3.0s cone) / 5552 (3.0s donut): both ta=false, r=0 -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5551u, HazardShape.Cone, 19.9f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5552u, HazardShape.Donut, 10f, 5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 5556u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Alerts players to kill player dolls when any party member is fettered (SID 1055).</summary>
        private sealed class SlapstickComponent : EncounterComponent
        {
            private const uint SidFetters = 1055u;
            private const uint AidSlapstick = 5560u;
            private const uint OidBrinaPlayer1 = 0x15E3u;
            private const uint OidBrinaPlayer2 = 0x15E1u;
            private const uint OidCalcaPlayer1 = 0x15E2u;
            private const uint OidCalcaPlayer2 = 0x15E0u;

            public SlapstickComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var hasFetters = false;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    if (world.HasStatus(world.Party[i].EntityId, SidFetters))
                    {
                        hasFetters = true;
                        break;
                    }
                }

                if (!hasFetters)
                    return;

                var pos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : world.Player.PosXZ;
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = AidSlapstick,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = pos,
                    Label = "KILL DOLLS: FREE PLAYERS"
                });

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                        continue;
                    if (actor.DataId is not (OidBrinaPlayer1 or OidBrinaPlayer2 or OidCalcaPlayer1 or OidCalcaPlayer2))
                        continue;

                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "d113_free_player_doll"
                    });
                }
            }
        }

        /// <summary>Brace (5557) directional parry warning covering Back, Left, and Right (Front 90 deg safe).</summary>
        private sealed class BraceParryComponent : EncounterComponent
        {
            private const uint AidBrace = 5557u;
            private const float ParryHalfAngleRad = MathF.PI * 0.75f;

            private bool _active;
            private ulong _casterId;
            private float _triggerAtSec;
            private float _expiresAtSec;

            public BraceParryComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidBrace);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBrace)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _triggerAtSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
                _expiresAtSec = _triggerAtSec + 6f;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _expiresAtSec)
                {
                    _active = false;
                    _casterId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _casterId == 0UL || !world.TryFindActor(_casterId, out var boss) || boss.IsDead)
                    return;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.DirectionalParry,
                    SourceEntityId = boss.EntityId,
                    ActionOrStatusId = AidBrace,
                    TriggerAtSec = _triggerAtSec,
                    DirectionRad = MechanicsMath.NormalizeSignedAngle(boss.FacingRad + MathF.PI),
                    ArcHalfAngleRad = ParryHalfAngleRad,
                    Severity = 3,
                    HintCode = "directional_parry"
                });
            }
        }

        /// <summary>TerrifyingGlance (Icon 73 -> AID 5559) cone bait plus conditional gaze for players inside the 61-deg cone.</summary>
        private sealed class TerrifyingGlanceComponent : EncounterComponent
        {
            private const uint IconGaze = 73u;
            private const uint AidTerrifyingGlance = 5559u;
            private const uint OidCalcabrina = 0x1502u;
            private const float ConeRangeYalms = 42.25f;
            private const float ConeHalfAngleRad = 61f * (MathF.PI / 180f);
            private const float DurationSec = 3.1f;

            private static readonly float CosHalfAngle = MathF.Cos(ConeHalfAngleRad);

            private bool _active;
            private ulong _calcabrinaId;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public TerrifyingGlanceComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _calcabrinaId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconGaze);
                sink.RegisterOwnedActionId(AidTerrifyingGlance);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconGaze || targetEntityId == 0UL)
                    return;
                _active = true;
                _targetId = targetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + DurationSec;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_active && cast.ActionId == AidTerrifyingGlance)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_calcabrinaId == 0UL)
                {
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        if (world.Actors[i].DataId == OidCalcabrina)
                        {
                            _calcabrinaId = world.Actors[i].EntityId;
                            break;
                        }
                    }
                }

                if (_active && world.NowSec > _endSec + 0.25f)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL)
                    return;

                EncounterActor boss;
                if (_calcabrinaId != 0UL && world.TryFindActor(_calcabrinaId, out var foundBoss))
                    boss = foundBoss;
                else if (world.HasPrimaryBoss)
                    boss = world.PrimaryBoss;
                else
                    return;

                if (boss.IsDead || !world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;

                var toTarget = target.PosXZ - boss.PosXZ;
                var facing = MechanicsMath.FacingFromDirection(toTarget);

                if (world.Player.EntityId != _targetId)
                {
                    sink.SubmitHazard(HazardSpec.Cone(
                        boss.PosXZ, facing, ConeRangeYalms, ConeHalfAngleRad,
                        _startSec, _endSec, HazardCertainty.AllyOwnedDynamic, _targetId, AidTerrifyingGlance, dangerWeight: 2f, actionId: AidTerrifyingGlance));
                }

                var inCone = world.Player.EntityId == _targetId;
                if (!inCone)
                {
                    var toPlayer = world.Player.PosXZ - boss.PosXZ;
                    var distSq = toPlayer.LengthSquared();
                    if (distSq > 1e-4f)
                    {
                        var coneDir = MechanicsMath.NormalizeOrDefault(toTarget, new Vector2(0f, 1f));
                        var playerDir = toPlayer / MathF.Sqrt(distSq);
                        inCone = Vector2.Dot(coneDir, playerDir) >= CosHalfAngle;
                    }
                }

                if (inCone)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Gaze,
                        OriginXZ = boss.PosXZ,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        ExtraParam = 0,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                    });
                }
            }
        }
    }
}
