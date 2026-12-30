using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O10nmidgardsormr;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 588 for duty 'o10nmidgardsormr' (Territory 799).
/// </summary>
public sealed class O10nmidgardsormrEncounterScript : EcsEncounterModule
{
    public const string Key = "o10nmidgardsormr";
    public const uint MapTerritoryId = 799u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O10nmidgardsormrEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Raid/O10NMidgardsormr/O10NMidgardsormr.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x2448u, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 13865u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 12741u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 13295u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 12757u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent migrations verified against CN Lumina and FFLogs v2 (diff=100).
        // 13867 (Crimson Breath): cast=2.0s, ct=4, er=80 (+1y hitbox), xa=4 (hw=2), ta=false -> SourceActor.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 13867u, HazardShape.Rect, 81f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
        // 12865 (Cauterize): cast=4.5s, ct=4, er=40 (+10y outside edge/hitbox), xa=20 (hw=10), ta=false -> SourceActor.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 12865u, HazardShape.Rect, 50f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.5f));
        // 12755 (Horrid Roar): cast=3.5s, ct=2, er=6, ta=true -> CastLocation.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 12755u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
        // 13755 (orb AoE): cast=2.0s, ct=2, er=9, ta=false -> SourceActor.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 13755u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
        // 13756 (orb AoE): cast=2.0s, ct=2, er=12, ta=false -> SourceActor.
        ActivatePersistentComponent(new SimpleAoeComponent(this, 13756u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
        ActivatePersistentComponent(new CleaveComponent(this, 13294u, HazardShape.Cone, 20f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x244Cu], originAtTarget: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 13874u, iconId: 67u, tetherId: 0u, isTankBuster: false, centerAtTarget: true));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 12754u, 5f, suppressHeadmarkerId: 160u));
        ActivatePersistentComponent(new StackWithCastComponent(this, 12742u, 6f, repeatActionId: 12795u, repeatCount: 4, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 62u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.262f, actionId: 12753u, iconId: 40u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new ExaflareComponent(this, 13871u, 13869u, 6f, 8f, 1.5f, 5));
        ActivatePersistentComponent(new AkhRhaiComponent(this));
        ActivatePersistentComponent(new FlipSpinTelegraphComponent(this));
        ActivatePersistentComponent(new ProtostarRaidwideComponent(this));
    }

    /// <summary>Tracks Akh Rhai (13858 -> 13872 + 10x pulsing 13860 r=4 puddles every ~0.55s).</summary>
    private sealed class AkhRhaiComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint AidVisual = 13858u;
        private const uint AidSpawn = 13872u;
        private const uint AidPulse = 13860u;
        private const float PuddleRadiusYalms = 4f;
        private const float PulseIntervalSec = 0.58f;
        private const int TotalPulses = 10;
        private const int MaxPuddles = 8;

        private struct PuddleEntry
        {
            public ulong SourceId;
            public Vector2 PosXZ;
            public float EndSec;
            public int PulsesLeft;
        }

        private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_puddles, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidVisual);
            sink.RegisterOwnedActionId(AidSpawn);
            sink.RegisterOwnedActionId(AidPulse);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSpawn && cast.ActionId != AidPulse)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var matchIdx = FindPuddle(caster.EntityId, pos);

            if (cast.ActionId == AidSpawn)
            {
                if (matchIdx >= 0 || _count >= MaxPuddles)
                    return;

                _puddles[_count++] = new PuddleEntry
                {
                    SourceId = caster.EntityId,
                    PosXZ = pos,
                    EndSec = nowSec + (TotalPulses * PulseIntervalSec),
                    PulsesLeft = TotalPulses
                };
                return;
            }

            // AidPulse (13860): first pulse may arrive before same-frame AidSpawn (13872).
            if (matchIdx >= 0)
            {
                _puddles[matchIdx].PulsesLeft--;
                if (_puddles[matchIdx].PulsesLeft <= 0)
                {
                    RemoveAt(matchIdx);
                }
                else
                {
                    _puddles[matchIdx].EndSec = nowSec + (_puddles[matchIdx].PulsesLeft * PulseIntervalSec) + 0.1f;
                }
                return;
            }

            if (_count >= MaxPuddles)
                return;

            _puddles[_count++] = new PuddleEntry
            {
                SourceId = caster.EntityId,
                PosXZ = pos,
                EndSec = nowSec + ((TotalPulses - 1) * PulseIntervalSec) + 0.1f,
                PulsesLeft = TotalPulses - 1
            };
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _puddles[i].EndSec + 0.4f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var p = ref _puddles[i];
                var h = HazardSpec.Circle(
                    p.PosXZ, PuddleRadiusYalms, world.NowSec, p.EndSec,
                    id: AidPulse ^ (uint)(i * 31 + 1), dangerWeight: 3.5f, actionId: AidPulse);
                sink.SubmitHazard(in h);
            }
        }

        private int FindPuddle(ulong sourceId, Vector2 pos)
        {
            for (var i = 0; i < _count; i++)
            {
                if ((_puddles[i].SourceId != 0UL && _puddles[i].SourceId == sourceId)
                    || Vector2.DistanceSquared(_puddles[i].PosXZ, pos) <= 2.25f)
                {
                    return i;
                }
            }
            return -1;
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_puddles, index + 1, _puddles, index, rem);
            _puddles[--_count] = default;
        }
    }

    /// <summary>Predicts Midgardsormr flip/spin resolves (12743/12744/12745/12747 -> 12749 Circle / 12751 Donut / 12752 Cross) and resyncs on cast.</summary>
    private sealed class FlipSpinTelegraphComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint AidFirstSpin = 12743u;
        private const uint AidFirstFlip = 12744u;
        private const uint AidSecondSpin = 12745u;
        private const uint AidSecondFlip = 12747u;
        private const uint AidAzureWingsOut = 12749u;
        private const uint AidStygianMawIn = 12751u;
        private const uint AidCrimsonBreathCross = 12752u;
        private const float SnapshotWindowSec = 0.35f;

        private enum ResolveKind : byte
        {
            None = 0,
            CircleOut = 1,
            DonutIn = 2,
            Cross = 3
        }

        private bool _hasFirst;
        private bool _firstIsFlip;
        private float _firstSec;

        private ResolveKind _activeKind;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _endSec;
        private bool _castStarted;

        public override void Reset()
        {
            _hasFirst = false;
            _firstIsFlip = false;
            _firstSec = 0f;
            _activeKind = ResolveKind.None;
            _originXZ = default;
            _facingRad = 0f;
            _endSec = 0f;
            _castStarted = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFirstSpin);
            sink.RegisterOwnedActionId(AidFirstFlip);
            sink.RegisterOwnedActionId(AidSecondSpin);
            sink.RegisterOwnedActionId(AidSecondFlip);
            sink.RegisterOwnedActionId(AidAzureWingsOut);
            sink.RegisterOwnedActionId(AidStygianMawIn);
            sink.RegisterOwnedActionId(AidCrimsonBreathCross);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFirstSpin:
                    _hasFirst = true;
                    _firstIsFlip = false;
                    _firstSec = nowSec;
                    break;
                case AidFirstFlip:
                    _hasFirst = true;
                    _firstIsFlip = true;
                    _firstSec = nowSec;
                    break;
                case AidSecondSpin:
                case AidSecondFlip:
                    if (_hasFirst)
                    {
                        var flips = (_firstIsFlip ? 1 : 0) + (cast.ActionId == AidSecondFlip ? 1 : 0);
                        _activeKind = flips switch
                        {
                            0 => ResolveKind.CircleOut,
                            1 => ResolveKind.DonutIn,
                            _ => ResolveKind.Cross
                        };
                        _originXZ = caster.PosXZ;
                        _facingRad = caster.FacingRad;
                        _endSec = nowSec + (flips == 2 ? 3.95f : 3.50f);
                        _castStarted = false;
                        _hasFirst = false;
                    }
                    break;
                case AidAzureWingsOut:
                case AidStygianMawIn:
                case AidCrimsonBreathCross:
                    ClearActive();
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            ResolveKind kind;
            if (cast.ActionId == AidAzureWingsOut)
                kind = ResolveKind.CircleOut;
            else if (cast.ActionId == AidStygianMawIn)
                kind = ResolveKind.DonutIn;
            else if (cast.ActionId == AidCrimsonBreathCross)
                kind = ResolveKind.Cross;
            else
                return;

            _activeKind = kind;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facingRad = cast.RotationRad;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (kind == ResolveKind.Cross ? 1.95f : 0.95f);
            _castStarted = true;
            _hasFirst = false;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidAzureWingsOut or AidStygianMawIn or AidCrimsonBreathCross)
                ClearActive();
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidAzureWingsOut or AidStygianMawIn or AidCrimsonBreathCross)
                ClearActive();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_hasFirst && world.NowSec > _firstSec + 10f)
                _hasFirst = false;

            if (_activeKind != ResolveKind.None && world.NowSec > _endSec + (_castStarted ? 0.6f : 1.5f))
                ClearActive();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_activeKind == ResolveKind.None)
                return;

            var startSec = MathF.Max(world.NowSec, _endSec - SnapshotWindowSec);
            HazardSpec h = _activeKind switch
            {
                ResolveKind.CircleOut => HazardSpec.Circle(_originXZ, 14f, startSec, _endSec, id: AidAzureWingsOut, dangerWeight: 3.5f, actionId: AidAzureWingsOut),
                ResolveKind.DonutIn => HazardSpec.Donut(_originXZ, 10f, 40f, startSec, _endSec, id: AidStygianMawIn, dangerWeight: 3.5f, actionId: AidStygianMawIn),
                _ => HazardSpec.Cross(_originXZ, _facingRad, 30f, 9f, startSec, _endSec, id: AidCrimsonBreathCross, dangerWeight: 3.5f, actionId: AidCrimsonBreathCross)
            };
            sink.SubmitHazard(in h);
        }

        private void ClearActive()
        {
            _activeKind = ResolveKind.None;
            _castStarted = false;
        }
    }

    /// <summary>Emits Raidwide hint for Protostar (12739 -> 3x uncast 12757) so KnownRaidwideActionIds covers all ticks.</summary>
    private sealed class ProtostarRaidwideComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint AidProtostarVisual = 12739u;
        private const uint AidProtostarHit = 12757u;
        private bool _active;
        private ulong _sourceId;
        private float _endSec;

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidProtostarVisual);
            sink.RegisterOwnedActionId(AidProtostarHit);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidProtostarVisual)
            {
                _active = true;
                _sourceId = caster.EntityId;
                _endSec = nowSec + 14.5f;
            }
            else if (cast.ActionId == AidProtostarHit)
            {
                _active = true;
                _sourceId = caster.EntityId;
                _endSec = MathF.Max(_endSec, nowSec + 2.5f);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                SourceEntityId = _sourceId,
                ActionOrStatusId = AidProtostarHit,
                TriggerAtSec = _endSec,
                Severity = 3,
                HintCode = "raidwide"
            });
        }
    }
}
